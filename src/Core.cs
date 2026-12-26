// Lõi: số phiên bản, tên file, so sánh chỉnh sửa. Viết theo C# 5 để build được bằng trình biên dịch có sẵn của Windows.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Edulab
{
    // Quy tắc: x.9 lên (x+1).0. Sửa ít thì thêm một chấm phía sau (3.0 -> 3.0.1).
    // Số cũ vượt quy tắc được nhớ sang hàng trên: 3.15 -> 4.5.
    public class Ver : IComparable<Ver>
    {
        public int A, B, C;
        public Ver(int a, int b, int c)
        {
            b += c / 10; c %= 10;
            a += b / 10; b %= 10;
            A = a; B = b; C = c;
        }
        public static Ver Parse(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            Match m = Regex.Match(s.Trim().Replace('_', '.'), @"^[vV]?(\d{1,4})(?:\.(\d{1,4}))?(?:\.(\d{1,4}))?$");
            if (!m.Success) return null;
            return new Ver(int.Parse(m.Groups[1].Value),
                m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0,
                m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0);
        }
        public Ver Next(bool small) { return small ? new Ver(A, B, C + 1) : new Ver(A, B + 1, 0); }
        public int CompareTo(Ver o)
        {
            if (o == null) return 1;
            if (A != o.A) return A.CompareTo(o.A);
            if (B != o.B) return B.CompareTo(o.B);
            return C.CompareTo(o.C);
        }
        public override string ToString() { return A + "." + B + (C > 0 ? "." + C : ""); }
    }

    public class NameInfo
    {
        public string Prefix, Num, Key, Raw, Desc, Ext;   // Prefix: phần tên trước số phiên bản. Key: Prefix đã bỏ số thứ tự. Raw: số ghi trong tên file.
        public Ver V;
    }

    public static class Names
    {
        static readonly Regex Rx = new Regex(@"^(.+?)[-_ ]+v(\d+(?:[._]\d+){0,2})(?:[-_ ]+(.*?))?(?:\s*\(\d+\))?\.(txt|md)$", RegexOptions.IgnoreCase);

        public static NameInfo Parse(string file)
        {
            string f = Path.GetFileName(file).Normalize(NormalizationForm.FormC);
            Match m = Rx.Match(f);
            if (!m.Success) return null;
            Ver v = Ver.Parse(m.Groups[2].Value);
            return v == null ? null : Make(m.Groups[1].Value, m.Groups[2].Value.Replace('_', '.'), v, m.Groups[3].Value, m.Groups[4].Value);
        }
        // File chưa ghi số phiên bản thì coi là 1.0.
        public static NameInfo Loose(string file)
        {
            string f = Path.GetFileName(file).Normalize(NormalizationForm.FormC);
            return Parse(f) ?? Make(Regex.Replace(Path.GetFileNameWithoutExtension(f), @"\s*\(\d+\)$", ""), "", new Ver(1, 0, 0), "", Path.GetExtension(f).TrimStart('.'));
        }
        static NameInfo Make(string prefix, string raw, Ver v, string desc, string ext)
        {
            Match m = Regex.Match(prefix, @"^(\d{1,3})[-_ ]+(.+)$");
            return new NameInfo { Prefix = prefix.Trim('-', '_', ' '), Num = m.Success ? m.Groups[1].Value : "", Key = Slug(m.Success ? m.Groups[2].Value : prefix), Raw = raw, V = v, Desc = (desc ?? "").Trim('-', '_', ' '), Ext = ext.ToLowerInvariant() };
        }
        public static string Slug(string s)
        {
            s = Regex.Replace(s.Normalize(NormalizationForm.FormC).ToLowerInvariant(), @"[^\p{L}\p{Nd}]+", "-");
            return s.Trim('-');
        }
        public static string Title(string num, string key)
        {
            var w = key.Split('-').Select(x => x == "ai" ? "AI" : x.Length > 0 ? char.ToUpper(x[0], CultureInfo.InvariantCulture) + x.Substring(1) : x);
            return (num + " " + string.Join(" ", w.ToArray())).Trim();
        }
        public static string Build(string prefix, Ver v, string desc, string ext)
        {
            string d = Regex.Replace(desc ?? "", "[\\\\/:*?\"<>|\\x00-\\x1f]+", "-").Trim('-', '_', ' ', '.');
            if (d.Length > 110) d = d.Substring(0, 110).Trim('-', '_', ' ');
            return prefix + "-v" + v + (d.Length > 0 ? "-" + d : "") + "." + (string.IsNullOrEmpty(ext) ? "txt" : ext);
        }
        public static string Note(string desc)
        {
            string s = (desc ?? "").Replace('-', ' ').Replace('_', ' ').Trim();
            return s.Length == 0 ? "" : char.ToUpper(s[0]) + s.Substring(1);
        }

        // Đổi số phiên bản ghi bên trong file ("version 3.15", "v3.15", "phiên bản 3.15") cho khớp số mới.
        public static string Stamp(string text, string oldRaw, Ver now)
        {
            if (string.IsNullOrEmpty(oldRaw) || !oldRaw.Contains(".") || oldRaw == now.ToString()) return text;
            string pat = @"(\b(?:version|phiên bản|bản|v)\s*)" + Regex.Escape(oldRaw) + @"(?!\.?\d)";
            return Regex.Replace(text, pat, delegate(Match m) { return m.Groups[1].Value + now; }, RegexOptions.IgnoreCase);
        }
        public static string InnerVersion(string text)
        {
            Match m = Regex.Match(text, @"instructions are version (\d+(?:\.\d+){1,2})", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : null;
        }
    }

    public class Hunk { public List<string> Del = new List<string>(); public List<string> Add = new List<string>(); public int Line; }

    public class Edit
    {
        public int Added, Removed, Total;     // tính theo từ
        public List<Hunk> Hunks = new List<Hunk>();
        public bool Same { get { return Added + Removed == 0; } }
        // Sửa ít: tối đa 10 từ, hoặc không quá 120 từ và 3% nội dung. tools/publish.py dùng cùng ngưỡng.
        public bool Small { get { int c = Added + Removed; return c <= 10 || (c <= 120 && c * 100.0 <= 3.0 * Math.Max(Total, 1)); } }
    }

    public static class Diff
    {
        static string[] Lines(string s) { return s.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'); }
        static string[] Words(string s) { return s.Split(new[] { ' ', '\t', '\n', '\u00a0' }, StringSplitOptions.RemoveEmptyEntries); }

        public static int Count(string s) { return Words(s).Length; }
        public static Edit Compare(string a, string b)
        {
            string[] x = Lines(a), y = Lines(b);
            var e = new Edit { Total = Math.Max(Words(a).Length, 1) };
            foreach (var r in Regions(x, y))
            {
                var h = new Hunk { Line = r[2] + 1 };
                for (int i = r[0]; i < r[1]; i++) h.Del.Add(x[i]);
                for (int i = r[2]; i < r[3]; i++) h.Add.Add(y[i]);
                string[] dw = Words(string.Join("\n", h.Del.ToArray())), aw = Words(string.Join("\n", h.Add.ToArray()));
                int same = dw.Length - Regions(dw, aw).Sum(q => q[1] - q[0]);
                e.Removed += dw.Length - same; e.Added += aw.Length - same;
                e.Hunks.Add(h);
            }
            return e;
        }

        // Trả về các đoạn khác nhau [a0,a1,b0,b1).
        static List<int[]> Regions(string[] a, string[] b)
        {
            var res = new List<int[]>();
            int p = 0, n = a.Length, m = b.Length;
            while (p < n && p < m && a[p] == b[p]) p++;
            while (n > p && m > p && a[n - 1] == b[m - 1]) { n--; m--; }
            int N = n - p, M = m - p;
            if (N == 0 && M == 0) return res;
            if (N == 0 || M == 0 || (long)N * M > 24000000L) { res.Add(new[] { p, n, p, m }); return res; }
            var L = new int[N + 1, M + 1];
            for (int i = N - 1; i >= 0; i--)
                for (int j = M - 1; j >= 0; j--)
                    L[i, j] = a[p + i] == b[p + j] ? L[i + 1, j + 1] + 1 : Math.Max(L[i + 1, j], L[i, j + 1]);
            int u = 0, v = 0, su = -1, sv = -1;
            while (u < N || v < M)
            {
                if (u < N && v < M && a[p + u] == b[p + v])
                {
                    if (su >= 0) { res.Add(new[] { p + su, p + u, p + sv, p + v }); su = -1; }
                    u++; v++; continue;
                }
                if (su < 0) { su = u; sv = v; }
                if (v >= M || (u < N && L[u + 1, v] >= L[u, v + 1])) u++; else v++;
            }
            if (su >= 0) res.Add(new[] { p + su, p + N, p + sv, p + M });
            return res;
        }
    }

    public static class Txt
    {
        static readonly UTF8Encoding U8 = new UTF8Encoding(false);
        public static string Read(string path)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var r = new StreamReader(f, U8, true)) return r.ReadToEnd();
        }
        public static void Write(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text, U8);
            if (Read(tmp) != text) { File.Delete(tmp); throw new IOException("Ghi file không trọn vẹn: " + Path.GetFileName(path)); }
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }
        public static string Sha(string s) { return Sha(U8.GetBytes(s)); }
        public static string Sha(byte[] b) { using (var h = SHA256.Create()) return Hex(h.ComputeHash(b)); }
        public static string ShaFile(string p) { using (var h = SHA256.Create()) using (var f = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) return Hex(h.ComputeHash(f)); }
        static string Hex(byte[] b) { return string.Concat(b.Select(x => x.ToString("x2")).ToArray()); }
        public static string NewId() { var b = new byte[12]; using (var g = RandomNumberGenerator.Create()) g.GetBytes(b); return Hex(b); }
    }

    // Đường link dạng https://github.com/chu/repo#khoa . Khóa nằm sau dấu # nên không bao giờ được gửi lên GitHub.
    public class Vault
    {
        public string Owner, Repo; byte[] enc, mac;

        public static Vault Parse(string link)
        {
            Match m = Regex.Match((link ?? "").Trim(), @"^https://github\.com/([A-Za-z0-9-]+)/([A-Za-z0-9._-]+?)(?:\.git)?/?#([A-Za-z0-9_-]{43})$");
            if (!m.Success) return null;
            byte[] k = Convert.FromBase64String(m.Groups[3].Value.Replace('-', '+').Replace('_', '/') + "=");
            return new Vault { Owner = m.Groups[1].Value, Repo = m.Groups[2].Value, enc = H(k, "edulab-enc"), mac = H(k, "edulab-mac") };
        }
        static byte[] H(byte[] k, string s) { using (var h = new HMACSHA256(k)) return h.ComputeHash(Encoding.UTF8.GetBytes(s)); }

        // Khối dữ liệu: 1 byte định dạng, 16 byte IV, AES-256-CBC, 32 byte HMAC (tính cả tên khối).
        public string Open(string name, byte[] d) { return new UTF8Encoding(false).GetString(OpenBytes(name, d)); }
        public byte[] Seal(string name, byte[] p)
        {
            var iv = new byte[16]; using (var g = RandomNumberGenerator.Create()) g.GetBytes(iv);
            byte[] c; using (var a = Aes.Create()) { a.KeySize = 256; a.Mode = CipherMode.CBC; a.Padding = PaddingMode.PKCS7; a.Key = enc; a.IV = iv; using (var e = a.CreateEncryptor()) c = e.TransformFinalBlock(p, 0, p.Length); }
            var d = new byte[17 + c.Length + 32]; d[0] = 1; Buffer.BlockCopy(iv, 0, d, 1, 16); Buffer.BlockCopy(c, 0, d, 17, c.Length);
            Buffer.BlockCopy(Tag(name, d, 17 + c.Length), 0, d, 17 + c.Length, 32); return d;
        }
        byte[] Tag(string name, byte[] d, int n)
        {
            byte[] nm = Encoding.UTF8.GetBytes(name + "\n");
            using (var h = new HMACSHA256(mac)) { h.TransformBlock(nm, 0, nm.Length, null, 0); h.TransformFinalBlock(d, 0, n); return h.Hash; }
        }
        public byte[] OpenBytes(string name, byte[] d)
        {
            if (d.Length < 65 || d[0] != 1) throw new InvalidDataException("Dữ liệu trên GitHub không đúng định dạng.");
            int n = d.Length - 32;
            byte[] t = Tag(name, d, n);
            int diff = 0; for (int i = 0; i < 32; i++) diff |= t[i] ^ d[n + i];
            if (diff != 0) throw new InvalidDataException("Khóa trong đường link không khớp với dữ liệu trên GitHub. Hãy dán lại đúng link.");
            using (var a = Aes.Create())
            {
                a.KeySize = 256; a.Mode = CipherMode.CBC; a.Padding = PaddingMode.PKCS7; a.Key = enc; a.IV = d.Skip(1).Take(16).ToArray();
                using (var c = a.CreateDecryptor()) return c.TransformFinalBlock(d, 17, n - 17);
            }
        }
    }
}
