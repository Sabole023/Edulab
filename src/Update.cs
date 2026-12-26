using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Edulab
{
    public class AppRel { public string ver, blob, sha, date, note; public long size; }
    public class MFile { public string blob, sha; public long size; }
    public class MLook { public string ch, blob; public string[] name; }
    public class MuseumInfo { public int rev; public string thumbs, cover; public List<MFile> files = new List<MFile>(); public List<MLook> looks = new List<MLook>(); }

    // Ba việc chạy nền: tải bản app mới, tự đăng bản AI mới, và dữ liệu của bảo tàng.
    public partial class Engine
    {
        public const string AppVer = "0.8.2";

        // ---------- App tự cập nhật ----------
        public AppRel AppNew;            // bản mới đã tải xong, chờ thay
        public string AppBlocked;        // bản không thay được trên máy này (thư mục không cho ghi)
        AppRel rel; string tag6;
        string UpdateDir { get { return Path.Combine(dir, "update"); } }
        public string AppFile { get { return AppNew == null ? null : Path.Combine(UpdateDir, AppNew.blob + ".exe"); } }
        void CheckApp(Vault v, string b)
        {
            if (!S.autoApp) { lock (Gate) if (AppNew != null) { AppNew = null; Rev++; } return; }
            bool same; if (rel == null) tag6 = null; byte[] d = Get(b + "app.bin", ref tag6, out same);
            if (!same) rel = d == null ? null : js.Deserialize<AppRel>(v.Open("app", d));
            if (rel == null || !Regex.IsMatch(rel.blob ?? "", "^[0-9a-f]{24}$") || Ver.Parse(rel.ver) == null || Ver.Parse(rel.ver).CompareTo(Ver.Parse(AppVer)) <= 0) return;
            if (AppNew != null && AppNew.blob == rel.blob) return;
            string f = Path.Combine(UpdateDir, rel.blob + ".exe"); Directory.CreateDirectory(UpdateDir);
            if (!File.Exists(f) || Txt.ShaFile(f) != rel.sha)
            {
                string t = null; bool x; byte[] raw = Get(b + "a/" + rel.blob + ".bin", ref t, out x); if (raw == null) { rel = null; return; }
                byte[] e = v.OpenBytes(rel.blob, raw); if (Txt.Sha(e) != rel.sha || e.Length < 2 || e[0] != 'M' || e[1] != 'Z') throw new UserError("File tải về không khớp mã kiểm tra, app sẽ tải lại.");
                foreach (string o in Directory.GetFiles(UpdateDir)) try { File.Delete(o); } catch (IOException) { }
                File.WriteAllBytes(f + ".tmp", e); File.Move(f + ".tmp", f);
            }
            lock (Gate) { AppNew = rel; Rev++; }
        }

        // Windows cho đổi tên exe đang chạy nhưng không cho ghi đè: đổi tên bản cũ, đặt bản mới vào đúng chỗ.
        public bool SwapApp(string exe)
        {
            string f = AppFile, old = exe + ".old"; if (f == null) return false;
            try
            {
                if (Txt.ShaFile(f) != AppNew.sha) { File.Delete(f); lock (Gate) { AppNew = null; rel = null; } return false; }
                if (File.Exists(old)) File.Delete(old);
                File.Move(exe, old);
                try { File.Copy(f, exe); } catch (Exception) { if (File.Exists(exe)) File.Delete(exe); File.Move(old, exe); throw; }
                lock (Gate) { S.appNote = AppNew.note ?? ""; Log(false, "Edulab: đã cập nhật lên {0}", AppNew.ver); Save(); } return true;
            }
            catch (Exception x)
            {
                lock (Gate) { AppBlocked = AppNew.ver; Log(true, "Chưa cập nhật được Edulab: {0}", x.Message); Save(); } return false;
            }
        }
        // Lần chạy đầu của bản mới: báo cho người dùng biết app vừa tự cập nhật.
        public void Welcome() { lock (Gate) { if (S.appSeen == AppVer) return; if (S.setup) Tell("app", "", M("Edulab đã lên {0}", AppVer), S.appNote == "" ? M("App đã tự cập nhật xong.") : M("{0}", S.appNote)); S.appSeen = AppVer; S.appNote = ""; Save(); } }
        public static void DropOld(string exe) { try { if (File.Exists(exe + ".old")) File.Delete(exe + ".old"); } catch (Exception) { } }

        // ---------- Tự đăng lên GitHub ----------
        readonly Dictionary<string, DateTime> tried = new Dictionary<string, DateTime>();
        // Chỉ tự đăng các AI đã có trên GitHub. AI mới hoàn toàn do admin bấm đăng lần đầu, để file riêng trong thư mục không bị đưa lên nhầm.
        public void AutoPublish()
        {
            List<string[]> l;
            lock (Gate)
            {
                if (!S.setup || !S.autoPub || !CanPublish || RemoteBad || cached == null || Job != null) return;
                l = S.ais.Where(a => a.ver != null && !a.edited && a.problem == null && a.pending == null && a.lastRemote != null && Ver.Parse(a.ver).CompareTo(Ver.Parse(a.lastRemote)) > 0).Select(a => new[] { a.key, a.title, a.ver }).ToList();
            }
            foreach (string[] a in l)
            {
                DateTime t; string k = a[0] + "|" + a[2]; if (tried.TryGetValue(k, out t) && DateTime.UtcNow < t) continue; tried[k] = DateTime.UtcNow.AddMinutes(10);
                try { PublishAI(a[0]); lock (Gate) { Tell("ai", a[0], M("{0} v{1} đã lên GitHub", a[1], a[2]), M("Mọi người sẽ tự nhận được bản này.")); Save(); } }
                catch (UserError x) { lock (Gate) { Log(true, "{0}: chưa tự đăng được lên GitHub. {1}", a[1], L10n.T(S.lang, M(x.Message, x.A))); Save(); } }
            }
        }

        // ---------- Bảo tàng ----------
        public MuseumInfo Mu; string tag5; readonly object muGate = new object();
        string MuDir { get { return Path.Combine(dir, "museum"); } }
        string MuFile { get { return Path.Combine(MuDir, "index.json"); } }
        public void LoadMuseum() { try { if (File.Exists(MuFile)) Mu = js.Deserialize<MuseumInfo>(Txt.Read(MuFile)); } catch (Exception) { Mu = null; } }
        void CheckMuseum(Vault v, string b)
        {
            bool same; if (Mu == null) tag5 = null; byte[] d = Get(b + "museum.bin", ref tag5, out same); if (same) return;
            if (d == null) { if (Mu != null) lock (Gate) { Mu = null; Rev++; } return; }
            string t = v.Open("museum", d); MuseumInfo n = js.Deserialize<MuseumInfo>(t);
            lock (muGate)
            {
                if (Mu != null && Mu.rev == n.rev && File.Exists(MuFile)) return;
                Directory.CreateDirectory(MuDir); var keep = new HashSet<string>(n.files.Select(x => x.blob));
                foreach (string f in Directory.GetFiles(MuDir, "*.bin")) if (!keep.Contains(Path.GetFileNameWithoutExtension(f))) try { File.Delete(f); } catch (IOException) { }
                Txt.Write(MuFile, t);
            }
            lock (Gate) { Mu = n; Rev++; }
        }
        // Chỉ tải khi có người xem; tải một lần rồi giữ trên máy.
        public byte[] MuseumData(string id)
        {
            MuseumInfo m = Mu; if (m == null) throw new UserError("Bảo tàng chưa tải xong. Hãy kiểm tra mạng rồi thử lại.");
            if (id == "index") return File.ReadAllBytes(MuFile);
            MFile f = m.files.FirstOrDefault(x => x.blob == id); if (f == null || !Regex.IsMatch(id, "^[0-9a-f]{24}$")) throw new UserError("Không thấy hình này.");
            string p = Path.Combine(MuDir, id + ".bin"); try { if (File.Exists(p)) { byte[] c = File.ReadAllBytes(p); if (c.Length == f.size && Txt.Sha(c) == f.sha) return c; } } catch (IOException) { }
            Vault v = Vault.Parse(S.source); if (v == null) throw new UserError("Chưa có link GitHub. Mở Cài đặt để dán link.");
            string t = null; bool s; byte[] raw = Get(RawBase + "/" + v.Owner + "/" + v.Repo + "/HEAD/data/m/" + id + ".bin", ref t, out s); if (raw == null) throw new UserError("Bản mới chưa sẵn sàng, app sẽ thử lại.");
            byte[] d = v.OpenBytes(id, raw); if (Txt.Sha(d) != f.sha) throw new UserError("File tải về không khớp mã kiểm tra, app sẽ tải lại.");
            lock (muGate) { string q = p + "." + Txt.NewId(); File.WriteAllBytes(q, d); try { if (File.Exists(p)) File.Delete(p); File.Move(q, p); } catch (IOException) { try { File.Delete(q); } catch (IOException) { } } }
            return d;
        }
    }
}
