// Đăng lên GitHub bằng khóa của người đăng, và mục Template (một thư mục dùng chung cho mọi người).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Edulab
{
    public class TFile { public string path, sha, blob; public long size; }
    public class TVer { public string v, date, note; public int added, changed, removed; }
    public class Template { public int format = 1; public string ver; public List<TVer> versions = new List<TVer>(); public List<TFile> files = new List<TFile>(); public List<string> dirs = new List<string>(); }
    public class JobInfo { public string text; public int done, total; }

    public partial class Engine
    {
        public string ApiBase = "https://api.github.com";
        public JobInfo Job;
        const long MaxFile = 40L * 1024 * 1024;
        const string Stage = ".edulab-new";
        string tag2; Template tcache;
        readonly object pubGate = new object();
        string TokenFile { get { return Path.Combine(dir, "publisher.bin"); } }
        public bool CanPublish { get { return File.Exists(TokenFile); } }
        public string RepoUrl { get { Vault v = Vault.Parse(S.source); return v == null ? "" : "https://github.com/" + v.Owner + "/" + v.Repo; } }
        public string TokenUrl { get { Vault v = Vault.Parse(S.source); return "https://github.com/settings/personal-access-tokens/new?name=Edulab" + (v == null ? "" : "&target_name=" + v.Owner) + "&contents=write"; } }
        static readonly byte[] Salt = Encoding.UTF8.GetBytes("Edulab.publisher");
        static bool Inside(string parent, string child)
        {
            string p = Path.GetFullPath(parent).TrimEnd('\\', '/') + Path.DirectorySeparatorChar, c = Path.GetFullPath(child).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            return c.StartsWith(p, StringComparison.OrdinalIgnoreCase);
        }
        Vault Need() { Vault v = Vault.Parse(S.source); if (v == null) throw new UserError("Chưa có link GitHub. Mở Cài đặt để dán link."); return v; }

        // ---------- GitHub API ----------
        string Token() { if (!CanPublish) throw new UserError("Máy này chưa có khóa đăng."); return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(TokenFile), Salt, DataProtectionScope.CurrentUser)); }
        byte[] Call(string method, string path, object body, string token, bool raw)
        {
            var q = (HttpWebRequest)WebRequest.Create(ApiBase + path); q.Method = method; q.UserAgent = "Edulab"; q.Timeout = 180000; q.ReadWriteTimeout = 180000;
            q.Accept = raw ? "application/vnd.github.raw+json" : "application/vnd.github+json"; q.Headers["Authorization"] = "Bearer " + token; q.Headers["X-GitHub-Api-Version"] = "2022-11-28";
            try
            {
                if (body != null) { byte[] b = Encoding.UTF8.GetBytes(js.Serialize(body)); q.ContentType = "application/json"; q.ContentLength = b.Length; using (Stream s = q.GetRequestStream()) s.Write(b, 0, b.Length); }
                using (var r = q.GetResponse()) using (var s = r.GetResponseStream()) using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
            }
            catch (WebException e)
            {
                var r = e.Response as HttpWebResponse; int c = r == null ? 0 : (int)r.StatusCode;
                if (c == 304 || (c == 404 && raw)) return null;
                if (c == 401) throw new UserError("Khóa đăng sai hoặc đã hết hạn. Hãy tạo khóa mới trong Cài đặt.");
                if (c == 403 || c == 404) throw new UserError("Khóa đăng chưa có quyền ghi vào kho này. Khi tạo khóa, chọn đúng kho và cho Contents quyền Read and write.");
                if (c == 409 || c == 422) throw new InvalidOperationException("moved");
                if (c == 0) throw new UserError("Không kết nối được GitHub. Hãy kiểm tra mạng rồi thử lại."); throw new UserError("GitHub báo lỗi {0}. Hãy thử lại sau.", c);
            }
        }
        Dictionary<string, object> J(string method, string path, object body, string token) { return js.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(Call(method, path, body, token, false))); }
        static Dictionary<string, object> Sub(Dictionary<string, object> d, string k) { return (Dictionary<string, object>)d[k]; }

        // Một lần đăng là một commit trọn vẹn: người khác không bao giờ thấy bản tải lên dở dang.
        // make nhận hàm đọc file trong kho ở đúng thời điểm đó và trả về các file cần ghi (null là xóa).
        void Publish(string what, Func<Func<string, byte[]>, Dictionary<string, Func<byte[]>>> make) { NeedAdmin(); Vault v = Need(); Publish(what, "/repos/" + v.Owner + "/" + v.Repo, Token(), make); }
        void Publish(string what, string R, string t, Func<Func<string, byte[]>, Dictionary<string, Func<byte[]>>> make)
        {
            lock (pubGate)
            {
                var sent = new Dictionary<string, string>();
                try
                {
                    for (int attempt = 0; ; attempt++)
                    {
                        string br = (string)J("GET", R, null, t)["default_branch"], head = (string)Sub(J("GET", R + "/git/ref/heads/" + br, null, t), "object")["sha"];
                        string tree = (string)Sub(J("GET", R + "/git/commits/" + head, null, t), "tree")["sha"];
                        var files = make(delegate(string p) { return Call("GET", R + "/contents/" + p + "?ref=" + head, null, t, true); }); if (files.Count == 0) return;
                        var items = new List<object>(); int i = 0;
                        foreach (var f in files)
                        {
                            lock (Gate) { Job = new JobInfo { text = what, done = i++, total = files.Count }; Rev++; }
                            if (f.Value == null) { items.Add(new Dictionary<string, object> { { "path", f.Key }, { "mode", "100644" }, { "type", "blob" }, { "sha", null } }); continue; }
                            string sha; if (!sent.TryGetValue(f.Key, out sha) || Regex.IsMatch(f.Key, "^data/[a-z]+\\.bin$")) { sha = (string)J("POST", R + "/git/blobs", new { content = Convert.ToBase64String(f.Value()), encoding = "base64" }, t)["sha"]; sent[f.Key] = sha; }
                            items.Add(new { path = f.Key, mode = "100644", type = "blob", sha = sha });
                        }
                        string nt = (string)J("POST", R + "/git/trees", new { base_tree = tree, tree = items }, t)["sha"], nc = (string)J("POST", R + "/git/commits", new { message = "Cập nhật dữ liệu", tree = nt, parents = new[] { head } }, t)["sha"];
                        try { J("PATCH", R + "/git/refs/heads/" + br, new { sha = nc, force = false }, t); return; }
                        catch (InvalidOperationException) { if (attempt >= 2) throw new UserError("Có người khác đang đăng cùng lúc. Hãy thử lại sau ít phút."); }
                    }
                }
                finally { lock (Gate) { Job = null; Rev++; } }
            }
        }

        // Đăng bản đang dùng của một AI (hoặc tất cả khi key rỗng).
        public int PublishAI(string key)
        {
            Vault v = Need(); int n = 0; RemoteIndex idx = null; List<AI> list; lock (Gate) list = string.IsNullOrEmpty(key) ? S.ais.Where(a => a.ver != null).ToList() : new List<AI> { Find(key) };
            var made = new Dictionary<string, RemoteVer>(); string stop = null; object[] stopA = new object[0];
            Publish("Đang đăng AI", delegate(Func<string, byte[]> read)
            {
                byte[] d = read("data/index.bin"); idx = d == null ? new RemoteIndex { format = 1 } : js.Deserialize<RemoteIndex>(v.Open("index", d)); made.Clear(); stop = null;
                var o = new Dictionary<string, Func<byte[]>>();
                lock (Gate) foreach (AI a in list)
                {
                    string t = TextOf(a, a.ver); RemoteAI r = idx.ais.FirstOrDefault(x => x.key == a.fam); RemoteVer last = r == null ? null : r.versions.LastOrDefault();
                    if (last != null && Ver.Parse(last.v).CompareTo(Ver.Parse(a.ver)) >= 0) { if (last.sha != Txt.Sha(t)) { stop = "{0}: GitHub đang có v{1}, mới hơn hoặc trùng số với bản trên máy."; stopA = new object[] { a.title, last.v }; } continue; }
                    Hist h = a.history.FirstOrDefault(x => x.ver == a.ver) ?? new Hist(); string id = Txt.NewId();
                    if (r == null) { NameInfo m = Names.Loose(a.file); r = new RemoteAI { num = m.Num, key = a.fam }; idx.ais.Add(r); }
                    var rv = new RemoteVer { v = a.ver, file = Names.Parse(a.file) != null ? a.file : Names.Build(a.prefix, Ver.Parse(a.ver), "", Names.Loose(a.file).Ext), blob = id, sha = Txt.Sha(t), note = h.note ?? "", date = Now(), kind = h.kind ?? "lon", add = h.add, rem = h.rem, words = Diff.Count(t) };
                    r.versions.Add(rv); r.title = a.title; made[a.key] = rv; byte[] c = v.Seal(id, Encoding.UTF8.GetBytes(t)); o["data/" + id + ".bin"] = delegate { return c; };
                }
                if (o.Count > 0) { byte[] x = v.Seal("index", Encoding.UTF8.GetBytes(js.Serialize(idx))); o["data/index.bin"] = delegate { return x; }; }
                return o;
            });
            lock (Gate)
            {
                foreach (var m in made) { AI a = Find(m.Key); a.lastRemote = m.Value.v; a.pubSha = m.Value.sha; n++; }
                if (n > 0) { cached = idx; etag = null; if (n == 1) Log(false, "{0}: đã đăng v{1} lên GitHub", list.First(a => made.ContainsKey(a.key)).title, made.Values.First().v); else Log(false, "Đã đăng {0} AI lên GitHub", n); }
                Save();
            }
            if (n == 0) throw new UserError(stop ?? "GitHub đã có đúng bản này.", stopA);
            return n;
        }

        // ---------- Template ----------
        static bool SafePath(string p)
        {
            return !string.IsNullOrEmpty(p) && p.Length < 220 && !Regex.IsMatch(p, "[\\\\:*?\"<>|\\x00-\\x1f]") && p.Split('/').All(x => x.Length > 0 && x.Trim() != ".." && x != "." && !x.EndsWith(" ") && !x.EndsWith(".")) && !p.StartsWith(Old + "/", StringComparison.OrdinalIgnoreCase) && !p.StartsWith(Stage);
        }
        static string Local(string d, string p) { return Path.Combine(d, p.Replace('/', Path.DirectorySeparatorChar)); }
        public string TemplatePath(string p) { if (string.IsNullOrEmpty(p)) return S.tdir; if (!SafePath(p)) throw new UserError("Đường dẫn không hợp lệ."); return Local(S.tdir, p); }

        // Thư mục trống cũng là một phần của template, nên được ghi lại cùng các file.
        static List<string> Walk(string root, List<string> dirs)
        {
            var o = new List<string>(); var st = new Stack<string>(); st.Push(root);
            while (st.Count > 0)
            {
                string d = st.Pop();
                foreach (string x in Directory.GetDirectories(d)) { string n = Path.GetFileName(x); if (n == ".git" || n == Stage || (d == root && n.Equals(Old, StringComparison.OrdinalIgnoreCase)) || (File.GetAttributes(x) & FileAttributes.ReparsePoint) != 0) continue; st.Push(x); dirs.Add(x); }
                foreach (string f in Directory.GetFiles(d)) { string n = Path.GetFileName(f); if (n.StartsWith("~$") || n.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase) || n.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) || n == ".DS_Store") continue; o.Add(f); }
                if (o.Count + dirs.Count > 5000) throw new UserError("Thư mục có hơn 5000 file. Hãy chọn đúng thư mục template.");
            }
            return o;
        }
        static List<TFile> ReadFolder(string d, out List<string> dirs)
        {
            d = Path.GetFullPath(d).TrimEnd('\\', '/'); var o = new List<TFile>(); var ds = new List<string>(); int cut = d.Length + 1;
            foreach (string f in Walk(d, ds))
            {
                string p = f.Substring(d.Length + 1).Replace('\\', '/').Normalize(NormalizationForm.FormC); long n = new FileInfo(f).Length;
                if (n > MaxFile) throw new UserError("{0} nặng {1} MB. Mỗi file tối đa 40 MB.", p, n / 1048576);
                if (!SafePath(p)) throw new UserError("Tên file không dùng được: {0}", p);
                string sha; try { sha = Txt.ShaFile(f); } catch (IOException) { throw new UserError("Không đọc được {0}. Hãy đóng file đó rồi thử lại.", p); }
                o.Add(new TFile { path = p, size = n, sha = sha });
            }
            dirs = ds.Select(x => x.Substring(cut).Replace('\\', '/').Normalize(NormalizationForm.FormC)).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            foreach (string x in dirs) if (!SafePath(x)) throw new UserError("Tên file không dùng được: {0}", x);
            return o.OrderBy(x => x.path, StringComparer.OrdinalIgnoreCase).ToList();
        }
        class Delta { public List<string> A, C, R; public bool Small, None; }
        static Delta Compare(Template before, List<TFile> now, List<string> dirs)
        {
            List<TFile> old = before == null ? new List<TFile>() : before.files; List<string> od = before == null ? new List<string>() : before.dirs ?? new List<string>();
            var m = old.ToDictionary(x => x.path); var s = new HashSet<string>(now.Select(x => x.path));
            var d = new Delta { A = now.Where(x => !m.ContainsKey(x.path)).Select(x => x.path).ToList(), C = now.Where(x => m.ContainsKey(x.path) && m[x.path].sha != x.sha).Select(x => x.path).ToList(), R = old.Where(x => !s.Contains(x.path)).Select(x => x.path).ToList() };
            d.A.AddRange(dirs.Except(od).Select(x => x + "/")); d.R.AddRange(od.Except(dirs).Select(x => x + "/"));
            int n = d.A.Count + d.C.Count + d.R.Count; d.None = n == 0; d.Small = n <= 3 && n * 10 <= Math.Max(old.Count + od.Count, 1); return d;
        }
        static string NextVer(Template t, Delta d) { return t == null || t.ver == null ? "1.0" : Ver.Parse(t.ver).Next(d.Small).ToString(); }

        public object TemplateScan(string d)
        {
            Need(); if (string.IsNullOrEmpty(d)) d = S.tdir; d = d.Trim().Trim('"');
            if (!Directory.Exists(d)) return new { dir = d, missing = true };
            List<string> ds; List<TFile> f = ReadFolder(d, out ds); Template t; lock (Gate) t = S.template;
            Delta x = Compare(t, f, ds);
            return new { dir = d, count = f.Count + ds.Count, size = f.Sum(y => y.size), added = x.A, changed = x.C, removed = x.R, from = t == null ? null : t.ver, ver = NextVer(t, x) };
        }

        public void TemplatePublish(string d, string note)
        {
            NeedAdmin(); Vault v = Need(); d = (d ?? "").Trim().Trim('"'); if (!Directory.Exists(d)) throw new UserError("Không thấy thư mục này.");
            List<string> ds; List<TFile> f = ReadFolder(d, out ds); if (f.Count + ds.Count == 0) throw new UserError("Thư mục này chưa có file nào."); Template nt = null; Delta x = null; var ids = new Dictionary<string, string>();
            Publish("Đang tải template lên", delegate(Func<string, byte[]> read)
            {
                byte[] raw = read("data/template.bin"); Template old = raw == null ? null : js.Deserialize<Template>(v.Open("template", raw));
                x = Compare(old, f, ds); if (x.None) throw new UserError("Thư mục này giống hệt template đang có trên GitHub.");
                var o = new Dictionary<string, Func<byte[]>>(); var have = new Dictionary<string, string>(); if (old != null) foreach (TFile y in old.files) have[y.sha] = y.blob;
                foreach (TFile y in f)
                {
                    string id; if (have.TryGetValue(y.sha, out id)) { y.blob = id; continue; }
                    if (!ids.TryGetValue(y.sha, out id)) ids[y.sha] = id = Txt.NewId();
                    y.blob = id; TFile z = y; string name = id;
                    o["data/t/" + id + ".bin"] = delegate { byte[] b = File.ReadAllBytes(Local(d, z.path)); if (Txt.Sha(b) != z.sha) throw new UserError("{0} vừa thay đổi trong lúc đăng. Hãy thử lại.", z.path); return v.Seal(name, b); };
                }
                if (old != null) { var used = new HashSet<string>(f.Select(y => y.blob)); foreach (string b in old.files.Select(y => y.blob).Distinct().Where(b => !used.Contains(b))) o["data/t/" + b + ".bin"] = null; }
                nt = new Template { ver = NextVer(old, x), files = f, dirs = ds, versions = old == null ? new List<TVer>() : old.versions };
                nt.versions.Add(new TVer { v = nt.ver, date = Now(), note = (note ?? "").Trim(), added = x.A.Count, changed = x.C.Count, removed = x.R.Count });
                byte[] ix = v.Seal("template", Encoding.UTF8.GetBytes(js.Serialize(nt))); o["data/template.bin"] = delegate { return ix; }; return o;
            });
            ApplyTemplate(nt, delegate(TFile y) { return File.ReadAllBytes(Local(d, y.path)); });
            lock (Gate) { tcache = nt; tag2 = null; Log(false, "Template: đã đăng v{0} lên GitHub", nt.ver); Save(); }
        }

        void CheckTemplate(Vault v, string b)
        {
            bool same, x; if (tcache == null) tag2 = null; Template cur; lock (Gate) cur = S.template;
            byte[] d = Get(b + "template.bin", ref tag2, out same); if (!same && d == null) return;
            if (!same) tcache = js.Deserialize<Template>(v.Open("template", d));
            Template t = tcache; if (t == null || t.ver == null || (cur != null && Ver.Parse(t.ver).CompareTo(Ver.Parse(cur.ver)) <= 0)) return;
            t.dirs = t.dirs ?? new List<string>(); if (t.dirs.Any(x1 => !SafePath(x1)) || t.files.Any(f => !SafePath(f.path) || !Regex.IsMatch(f.blob ?? "", "^[0-9a-f]{24}$"))) throw new UserError("Template trên GitHub không hợp lệ.");
            ApplyTemplate(t, delegate(TFile f) { string nt = null; byte[] r = Get(b + "t/" + f.blob + ".bin", ref nt, out x); if (r == null) throw new UserError("GitHub chưa đồng bộ xong template, app sẽ thử lại."); return v.OpenBytes(f.blob, r); });
            lock (Gate) { TVer l = t.versions.LastOrDefault(); Log(false, "Template: cập nhật v{0}", t.ver); Tell("template", "", M("Template đã lên v{0}", t.ver), M("{0}", l == null ? "" : l.note)); Save(); }
        }

        // Tải đủ và kiểm tra mọi file trước, rồi mới thay. File cũ hoặc file bạn đã tự sửa được chuyển vào Old.
        void ApplyTemplate(Template t, Func<TFile, byte[]> source)
        {
            string root = S.tdir, st = Path.Combine(root, Stage); Directory.CreateDirectory(root); Template cur = S.template;
            var todo = t.files.Where(f => { string p = Local(root, f.path); return !File.Exists(p) || Txt.ShaFile(p) != f.sha; }).ToList();
            try
            {
                if (Directory.Exists(st)) Directory.Delete(st, true); int i = 0;
                foreach (TFile f in todo)
                {
                    lock (Gate) { Job = new JobInfo { text = "Đang cập nhật template", done = i++, total = todo.Count }; Rev++; }
                    byte[] b = source(f); if (Txt.Sha(b) != f.sha) throw new UserError("File template tải về không khớp mã kiểm tra: {0}", f.path);
                    string s = Local(st, f.path); Directory.CreateDirectory(Path.GetDirectoryName(s)); File.WriteAllBytes(s, b);
                }
                lock (Gate)
                {
                    string old = Path.Combine(Path.Combine(root, Old), "v" + (cur == null ? "0" : cur.ver));
                    var keep = new HashSet<string>(t.files.Select(f => f.path), StringComparer.OrdinalIgnoreCase);
                    foreach (string p in todo.Select(f => f.path).Concat(cur == null ? new string[0] : cur.files.Select(f => f.path).Where(p => !keep.Contains(p))))
                    {
                        string a = Local(root, p), to = Local(old, p); if (!File.Exists(a)) continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(to)); for (int k = 2; File.Exists(to); k++) to = Local(old, p) + "." + k; File.Move(a, to);
                    }
                    foreach (TFile f in todo) { string a = Local(root, f.path); Directory.CreateDirectory(Path.GetDirectoryName(a)); File.Move(Local(st, f.path), a); }
                    foreach (string x in t.dirs) Directory.CreateDirectory(Local(root, x));
                    // Thư mục đã bỏ khỏi template chỉ bị xóa khi đang trống.
                    if (cur != null && cur.dirs != null) foreach (string x in cur.dirs.Where(x => !t.dirs.Contains(x)).OrderByDescending(x => x.Length)) { string p = Local(root, x); if (Directory.Exists(p) && Directory.GetFileSystemEntries(p).Length == 0) Directory.Delete(p); }
                    S.template = t; Save();
                }
            }
            catch (IOException e) { throw new UserError("Chưa cập nhật được template, có thể một file đang mở. {0}", e.Message); }
            finally { try { if (Directory.Exists(st)) Directory.Delete(st, true); } catch (IOException) { } lock (Gate) { Job = null; Rev++; } }
        }

        // Tạo một dự án mới từ template: chép cả bộ khung thư mục, điền mã kịch bản vào các file mẫu.
        public void ProjectCreate(string name, string dest)
        {
            name = (name ?? "").Trim(); dest = (dest ?? "").Trim().Trim('"'); Template t; lock (Gate) t = S.template;
            if (t == null) throw new UserError("Chưa có template"); if (name.Length == 0) throw new UserError("Hãy đặt tên cho dự án.");
            if (!SafePath(name) || name.Contains("/")) throw new UserError("Tên file không dùng được: {0}", name); if (!Path.IsPathRooted(dest) || !Directory.Exists(dest)) throw new UserError("Không thấy thư mục này.");
            string to = Path.Combine(dest, name); if (Directory.Exists(to) || File.Exists(to)) throw new UserError("Đã có {0} ở nơi này. Hãy chọn tên khác.", name); if (Inside(S.tdir, to)) throw new UserError("Hãy lưu dự án bên ngoài thư mục Template.");
            Match m = Regex.Match(name, @"^#?(EE\d+)", RegexOptions.IgnoreCase); string code = m.Success ? m.Groups[1].Value.ToUpperInvariant() : null;
            Directory.CreateDirectory(to); foreach (string x in t.dirs ?? new List<string>()) Directory.CreateDirectory(Local(to, x));
            foreach (TFile f in t.files)
            {
                string a = Local(S.tdir, f.path), b = Local(to, f.path); if (!File.Exists(a)) throw new UserError("Thư mục Template trên máy thiếu file {0}.", f.path); Directory.CreateDirectory(Path.GetDirectoryName(b));
                if (code != null && f.size < 200000 && f.path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) { string s = Txt.Read(a), n = Regex.Replace(s, @"(Kịch bản mới #)EE(?=\s|$)", "$1" + code); if (n != s) { Txt.Write(b, n); continue; } }
                File.Copy(a, b);
            }
            lock (Gate) { S.pdir = dest; Log(false, "Đã tạo dự án {0}", name); Save(); }
        }
    }
}
