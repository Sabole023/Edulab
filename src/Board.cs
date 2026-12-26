// Vai trò, giới thiệu AI, mục Sắp tới và Góp ý.
// Kho chính (công khai, mã hóa): admin ghi. Kho góp ý (riêng tư): mọi người dùng ghi bằng một khóa chỉ có tác dụng ở kho đó.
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
    // Một bài đã duyệt ở mục Sắp tới. state: "done" là đã thêm vào bản AI, còn lại là đã duyệt. req: mã bài gốc người dùng đăng.
    public class Plan { public string id, title, text, state, date, req, by; public List<string> ais = new List<string>(), tags = new List<string>(); public List<Att> files = new List<Att>(); }
    public class ReqStatus { public string s, date; }
    public class Board { public int rev; public List<Plan> upcoming = new List<Plan>(); public Dictionary<string, ReqStatus> status = new Dictionary<string, ReqStatus>(); public Dictionary<string, object> guides = new Dictionary<string, object>(); }
    public class Att { public string name, sha, blob; public long size; }
    public class Request { public string id, kind, title, text, by, date; public List<string> tags = new List<string>(), ais = new List<string>(); public List<Att> files = new List<Att>(); public bool mine, wait; }
    public class InboxConf { public string owner, repo, token; }
    public class Config { public InboxConf inbox; public string admin, adminId, role; }

    public partial class Engine
    {
        public Board B = new Board();
        public List<Request> Requests = new List<Request>();
        Config conf; string tag3, tag4; string inboxTree;
        const long MaxReq = 200L * 1024 * 1024;

        // Admin là người giữ khóa ghi GitHub, hoặc người nhập đúng mã admin. Khi app không có link thì chỉ chạy trên máy này nên không giới hạn.
        // Mã admin mở quyền trong app; việc ghi lên GitHub luôn cần khóa ghi, nên sửa app cũng không đăng lên được.
        string code;
        public bool IsAdmin { get { return CanPublish || code != null || string.IsNullOrEmpty(S.source); } }
        void NeedAdmin() { if (!IsAdmin) throw new UserError("Chỉ admin mới làm được việc này."); }
        public bool InboxReady { get { return conf != null && conf.inbox != null; } }
        public string InboxName { get { return InboxReady ? conf.inbox.owner + "/" + conf.inbox.repo : ""; } }
        public bool HasAdminCode { get { return conf != null && (conf.role != null || conf.admin != null); } }
        public bool InboxBad;

        string BoardFile { get { return Path.Combine(dir, "board.json"); } }
        string ReqFile { get { return Path.Combine(dir, "requests.json"); } }
        string ConfFile { get { return Path.Combine(dir, "config.bin"); } }
        public string CacheDir { get { return Path.Combine(dir, "cache"); } }
        public string TmpDir { get { return Path.Combine(dir, "upload"); } }

        public void LoadBoard(string seed)
        {
            foreach (string f in new[] { BoardFile, seed }) { if (string.IsNullOrEmpty(f) || !File.Exists(f)) continue; try { B = Fix(js.Deserialize<Board>(Txt.Read(f))); break; } catch (Exception) { } }
            try { if (File.Exists(ReqFile)) Requests = js.Deserialize<List<Request>>(Txt.Read(ReqFile)) ?? Requests; } catch (Exception) { }
            Vault v = Vault.Parse(S.source); try { if (v != null && File.Exists(ConfFile)) conf = js.Deserialize<Config>(v.Open("config", File.ReadAllBytes(ConfFile))); } catch (Exception) { }
            try { if (File.Exists(CodeFile)) code = Encoding.ASCII.GetString(ProtectedData.Unprotect(File.ReadAllBytes(CodeFile), Salt, DataProtectionScope.CurrentUser)); } catch (Exception) { } CheckCode();
            try { if (Directory.Exists(TmpDir)) Directory.Delete(TmpDir, true); } catch (IOException) { }
        }
        static Board Fix(Board b) { b = b ?? new Board(); b.upcoming = b.upcoming ?? new List<Plan>(); b.status = b.status ?? new Dictionary<string, ReqStatus>(); b.guides = b.guides ?? new Dictionary<string, object>(); return b; }
        void SaveBoard() { Txt.Write(BoardFile, js.Serialize(B)); Txt.Write(ReqFile, js.Serialize(Requests)); Rev++; }
        void SourceChanged() { conf = null; tag3 = tag4 = inboxTree = null; Requests.RemoveAll(x => !x.wait); SetCode(null); B.rev = 0; if (File.Exists(ConfFile)) File.Delete(ConfFile); if (File.Exists(TokenFile)) File.Delete(TokenFile); }

        // ---------- Quyền admin ----------
        static readonly char[] Abc = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789".ToCharArray();
        static byte[] CodeKey(string code) { using (var h = new HMACSHA256(Encoding.UTF8.GetBytes("edulab-admin"))) return h.ComputeHash(Encoding.ASCII.GetBytes(code)); }
        static Vault CodeVault(string code) { return Vault.Parse("https://github.com/a/b#" + Convert.ToBase64String(CodeKey(code)).Replace('+', '-').Replace('/', '_').TrimEnd('=')); }

        string CodeFile { get { return Path.Combine(dir, "admin.bin"); } }
        void SetCode(string c) { code = c; if (c != null) File.WriteAllBytes(CodeFile, ProtectedData.Protect(Encoding.ASCII.GetBytes(c), Salt, DataProtectionScope.CurrentUser)); else if (File.Exists(CodeFile)) File.Delete(CodeFile); }
        void SetToken(string t) { File.WriteAllBytes(TokenFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(t), Salt, DataProtectionScope.CurrentUser)); }
        static string Unbox(string c, string name, string box) { if (c == null || box == null) return null; try { return CodeVault(c).Open(name, Convert.FromBase64String(box)); } catch (Exception) { return null; } }
        // Admin chính đổi mã thì các máy giữ mã cũ mất quyền.
        void CheckCode() { if (code != null && conf != null && Unbox(code, "role", conf.role) == null && Unbox(code, "admin", conf.admin) == null) { SetCode(null); if (File.Exists(TokenFile)) File.Delete(TokenFile); } }
        // Admin chính nối GitHub một lần, các máy đã nhập mã tự nhận khóa ghi.
        void TakeToken(Vault v) { string t = CanPublish || conf == null ? null : Unbox(code, "admin", conf.admin); if (t == null) return; try { CheckPush("/repos/" + v.Owner + "/" + v.Repo, t); SetToken(t); lock (Gate) Rev++; } catch (UserError) { } }
        // Cất khóa đăng dưới mã admin để máy khác nhập mã là đăng được. fresh: vừa dán khóa mới thì luôn thay khóa cũ.
        void ShareToken(bool fresh)
        {
            if (code == null || !CanPublish || (!fresh && conf != null && Unbox(code, "admin", conf.admin) != null)) return; string t = Token(), c = code;
            try { SaveConfig(delegate(Config x) { x.admin = Convert.ToBase64String(CodeVault(c).Seal("admin", Encoding.UTF8.GetBytes(t))); }); }
            catch (UserError) { if (fresh && File.Exists(TokenFile)) File.Delete(TokenFile); lock (Gate) Rev++; if (fresh) throw; }
        }
        public void BecomeAdmin(string key)
        {
            key = (key ?? "").Trim(); Vault v = Need(); if (key.Length == 0) throw new UserError("Hãy nhập mã admin.");
            if (!Regex.IsMatch(key, "^(github_pat_|ghp_)") )
            {
                string c = Regex.Replace(key.ToUpperInvariant(), "[^A-Z0-9]", ""); if (c.StartsWith("EDU") && c.Length == 23) c = c.Substring(3);
                Func<bool> hit = delegate { return conf != null && (Unbox(c, "role", conf.role) ?? Unbox(c, "admin", conf.admin)) != null; };
                tag4 = null; try { FetchConfig(v, RawBase + "/" + v.Owner + "/" + v.Repo + "/HEAD/data/"); } catch (UserError) { if (!hit()) throw; }
                if (!HasAdminCode) throw new UserError("Kho này chưa có mã admin nào."); if (!hit()) throw new UserError("Mã admin không đúng.");
                SetCode(c); TakeToken(v); lock (Gate) { S.auto = true; Rev++; } ShareToken(false); return;
            }
            CheckPush("/repos/" + v.Owner + "/" + v.Repo, key); SetToken(key); lock (Gate) { S.auto = true; Rev++; } ShareToken(true);
        }
        // Thử ghi thật một mẩu dữ liệu rời (không hiện ở đâu trong kho). Hỏi GitHub "có quyền không" là chưa đủ: nó trả lời theo tài khoản, không theo khóa.
        void CheckPush(string R, string token)
        {
            J("GET", R, null, token);
            try { J("POST", R + "/git/blobs", new { content = "ZWR1bGFi", encoding = "base64" }, token); }
            catch (InvalidOperationException) { throw new UserError("Kho này còn trống. Trên GitHub, thêm một file README cho kho rồi thử lại."); }
        }
        public void LeaveAdmin() { if (File.Exists(TokenFile)) File.Delete(TokenFile); SetCode(null); lock (Gate) Rev++; }

        void SaveConfig(Action<Config> change)
        {
            Vault v = Need(); Config n = null;
            Publish("Đang lưu", delegate(Func<string, byte[]> read)
            {
                byte[] d = read("data/config.bin"); n = d == null ? new Config() : js.Deserialize<Config>(v.Open("config", d)); change(n);
                byte[] x = v.Seal("config", Encoding.UTF8.GetBytes(js.Serialize(n))); return new Dictionary<string, Func<byte[]>> { { "data/config.bin", delegate { return x; } } };
            });
            lock (Gate) { conf = n; File.WriteAllBytes(ConfFile, v.Seal("config", Encoding.UTF8.GetBytes(js.Serialize(n)))); inboxTree = null; Rev++; }
        }
        public string NewAdminCode()
        {
            var b = new byte[20]; using (var g = RandomNumberGenerator.Create()) g.GetBytes(b); string c = new string(b.Select(x => Abc[x % 32]).ToArray());
            byte[] box = CodeVault(c).Seal("admin", Encoding.UTF8.GetBytes(Token())); SaveConfig(delegate(Config x) { x.admin = Convert.ToBase64String(box); x.role = Convert.ToBase64String(CodeVault(c).Seal("role", new byte[] { 49 })); }); if (code != null) SetCode(c);
            return "EDU-" + string.Join("-", Enumerable.Range(0, 4).Select(i => c.Substring(i * 5, 5)).ToArray());
        }
        public void SetInbox(string repo, string token)
        {
            NeedAdmin(); Vault v = Need(); token = (token ?? "").Trim(); Match m = Regex.Match((repo ?? "").Trim(), @"^(?:https://github\.com/)?([A-Za-z0-9-]+)/([A-Za-z0-9._-]+?)(?:\.git)?/?$");
            if (!m.Success) throw new UserError("Tên kho góp ý cần có dạng tên/kho.");
            if (m.Groups[1].Value.Equals(v.Owner, StringComparison.OrdinalIgnoreCase) && m.Groups[2].Value.Equals(v.Repo, StringComparison.OrdinalIgnoreCase)) throw new UserError("Kho góp ý phải khác kho chính, vì mọi người dùng đều ghi được vào đó.");
            CheckPush("/repos/" + m.Groups[1].Value + "/" + m.Groups[2].Value, token);
            // Khóa này được phát cho mọi người dùng, nên tuyệt đối không được mở được kho chính.
            bool wide = false; try { CheckPush("/repos/" + v.Owner + "/" + v.Repo, token); wide = true; } catch (UserError) { }
            if (wide) throw new UserError("Khóa này ghi được cả vào kho chính. Hãy tạo khóa khác chỉ chọn kho góp ý.");
            SaveConfig(delegate(Config x) { x.inbox = new InboxConf { owner = m.Groups[1].Value, repo = m.Groups[2].Value, token = token }; });
            InboxBad = false; CheckInbox();
        }

        void FetchConfig(Vault v, string b)
        {
            bool same; if (conf == null) tag4 = null; byte[] d = Get(b + "config.bin", ref tag4, out same); if (same || d == null) return;
            Config c = js.Deserialize<Config>(v.Open("config", d)); lock (Gate) { conf = c; File.WriteAllBytes(ConfFile, d); CheckCode(); Rev++; }
        }
        void CheckBoard(Vault v, string b)
        {
            FetchConfig(v, b); TakeToken(v); bool same; byte[] d = Get(b + "board.bin", ref tag3, out same); if (same || d == null) return;
            Board n = Fix(js.Deserialize<Board>(v.Open("board", d))); lock (Gate) if (n.rev > B.rev) { News(B, n); B = n; Save(); SaveBoard(); }
        }

        void News(Board o, Board n)
        {
            if (o.rev == 0 || IsAdmin) return;
            foreach (Request q in Requests.Where(x => x.mine))
            {
                ReqStatus a, b; o.status.TryGetValue(q.id, out a); n.status.TryGetValue(q.id, out b); if (b == null || (a != null && a.s == b.s) || b.s == "hidden") continue;
                Tell("request", q.id, M(b.s == "added" ? "Bài của bạn đã được thêm" : "Bài của bạn đã được duyệt"), M("{0}", Head(q.title, q.text)));
            }
            var had = new HashSet<string>(o.upcoming.Select(x => x.id).Concat(Requests.Where(x => x.mine).Select(x => x.id))); foreach (Plan p in n.upcoming.Where(x => !had.Contains(x.id) && !had.Contains(x.req ?? "") && x.state != "done").Take(5)) Tell("plan", p.req ?? p.id, M("Có bài mới ở Sắp tới"), M("{0}", p.title));
        }

        // ---------- Sắp tới và trạng thái góp ý (admin) ----------
        void EditBoard(Action<Board> change)
        {
            NeedAdmin(); if (string.IsNullOrEmpty(S.source)) { lock (Gate) { change(B); SaveBoard(); } return; }
            Vault v = Need(); Board n = null;
            Publish("Đang lưu", delegate(Func<string, byte[]> read)
            {
                byte[] d = read("data/board.bin"); lock (Gate) n = Fix(js.Deserialize<Board>(d == null ? js.Serialize(B) : v.Open("board", d))); change(n); n.rev++;
                byte[] x = v.Seal("board", Encoding.UTF8.GetBytes(js.Serialize(n))); return new Dictionary<string, Func<byte[]>> { { "data/board.bin", delegate { return x; } } };
            });
            lock (Gate) { B = n; SaveBoard(); }
        }
        static List<string> CleanTags(IEnumerable<string> t) { return t.Where(x => Regex.IsMatch(x, "^[a-z]{2,16}$")).Take(4).ToList(); }
        static string Head(string title, string text) { string h = (string.IsNullOrEmpty(title) ? (text ?? "").Trim().Split('\n')[0] : title).Trim(); return h.Length > 120 ? h.Substring(0, 118).Trim() + "…" : h; }
        // Đăng bài. Bài của người dùng vào hàng chờ duyệt; bài của admin lên thẳng Sắp tới. Bài đăng chỉ là ý kiến, không bao giờ đụng tới file AI.
        public bool Post(string title, string text, string by, List<string> ais, List<string> tags, List<Att> files)
        {
            if (!IsAdmin) return SendRequest(title, text, by, ais, tags, files).wait == false;
            title = Head(title, text); if (title.Length == 0) throw new UserError("Hãy viết tiêu đề."); if ((text ?? "").Length > 20000) throw new UserError("Nội dung quá dài. Hãy gửi phần dài dưới dạng file.");
            if (files.Count > 0)
            {
                if (!InboxReady) throw new UserError("Muốn đính kèm file, hãy mở hộp nhận góp ý trước."); Request q = SendRequest(title, text, by, ais, tags, files); if (q.wait) return false;
                RequestStatus(q.id, "approved"); return true;
            }
            var p = new Plan { id = Txt.NewId(), title = title, text = (text ?? "").Trim(), by = (by ?? "").Trim(), state = "plan", ais = ais, tags = CleanTags(tags), date = Now() };
            EditBoard(delegate(Board b) { b.upcoming.RemoveAll(x => x.id == p.id); b.upcoming.Add(p); }); lock (Gate) { S.nick = p.by; Save(); } return true;
        }
        // Admin duyệt (approved), đánh dấu đã thêm (added), không duyệt (hidden) hoặc trả về chờ duyệt. id là mã bài gốc, hoặc mã bài do admin đăng.
        public void RequestStatus(string id, string st)
        {
            NeedAdmin(); if (st != "approved" && st != "added" && st != "hidden") st = ""; Request r; Plan had; lock (Gate) { r = Requests.FirstOrDefault(x => x.id == id); had = B.upcoming.FirstOrDefault(x => x.req == id || x.id == id); }
            if (r == null && had == null) throw new UserError("Không tìm thấy bài này."); string fresh = Txt.NewId();
            EditBoard(delegate(Board b)
            {
                Plan p = b.upcoming.FirstOrDefault(x => x.req == id || x.id == id); string req = r != null ? r.id : had.req;
                if (req != null) { if (st == "") b.status.Remove(req); else b.status[req] = new ReqStatus { s = st, date = Now() }; }
                if (st == "" || st == "hidden") { b.upcoming.RemoveAll(x => x.req == id || x.id == id); return; }
                if (p == null) { p = r == null ? had : new Plan { id = fresh, req = r.id, title = Head(r.title, r.text), text = r.text, by = r.by, date = r.date, ais = r.ais, tags = r.tags, files = r.files }; b.upcoming.Add(p); }
                p.state = st == "added" ? "done" : "plan";
            });
        }
        // Người dùng thường chỉ thấy bài của mình và bài đã duyệt.
        public List<Request> Visible { get { return IsAdmin ? Requests : Requests.Where(x => x.mine).ToList(); } }
        // Bài đã duyệt mang theo danh sách file của nó, nên mở được cả khi máy này chưa kịp nhận bài gốc.
        Request Seen(string id)
        {
            lock (Gate) { Request r = Requests.FirstOrDefault(x => x.id == id); if (r != null && CanSee(r)) return r; Plan p = B.upcoming.FirstOrDefault(x => x.req == id); return p == null || p.files.Any(f => !SafePath(f.name) || !Regex.IsMatch(f.blob ?? "", "^[0-9a-f]{24}$")) ? null : new Request { id = id, files = p.files }; }
        }
        bool CanSee(Request r) { ReqStatus s; return IsAdmin || r.mine || (B.status.TryGetValue(r.id, out s) && (s.s == "approved" || s.s == "added")); }

        // ---------- Góp ý ----------
        InboxConf Box() { if (!InboxReady) throw new UserError("Admin chưa mở mục góp ý."); return conf.inbox; }
        static string BoxPath(InboxConf c) { return "/repos/" + c.owner + "/" + c.repo; }
        public object Attach(string name, byte[] data)
        {
            name = (name ?? "").Replace('\\', '/').Normalize(NormalizationForm.FormC).Trim('/'); if (name.Length > 200) name = name.Substring(name.Length - 200).TrimStart('/');
            name = Regex.Replace(name, "[\\\\:*?\"<>|\\x00-\\x1f]+", "_"); if (!SafePath(name)) throw new UserError("Tên file không dùng được: {0}", name);
            if (data.LongLength > MaxFile) throw new UserError("{0} nặng {1} MB. Mỗi file tối đa 40 MB.", name, data.LongLength / 1048576);
            Directory.CreateDirectory(TmpDir); string id = Txt.NewId(); File.WriteAllBytes(Path.Combine(TmpDir, id), data); return new { id = id, name = name, size = data.LongLength };
        }
        public void Detach(string id) { if (Regex.IsMatch(id ?? "", "^[0-9a-f]{24}$") && File.Exists(Path.Combine(TmpDir, id))) File.Delete(Path.Combine(TmpDir, id)); }

        // Góp ý được lưu trên máy trước rồi mới gửi, nên mất mạng hay admin chưa mở hộp nhận cũng không mất nội dung.
        readonly object outGate = new object();
        public bool FlushOutbox()
        {
            lock (outGate)
            {
                Vault v = Vault.Parse(S.source); InboxConf c; List<Request> l; lock (Gate) { l = Requests.Where(x => x.wait).OrderBy(x => x.id).ToList(); c = conf == null ? null : conf.inbox; }
                if (l.Count == 0) return true; if (v == null || c == null) return false;
                foreach (Request q in l)
                {
                    var o = new Dictionary<string, Func<byte[]>>(); q.files.RemoveAll(f => !File.Exists(Path.Combine(CacheDir, f.blob)));
                    foreach (Att f in q.files) { string id = f.blob; o["files/" + id + ".bin"] = delegate { return v.Seal(id, File.ReadAllBytes(Path.Combine(CacheDir, id))); }; }
                    byte[] item = v.Seal(q.id, Encoding.UTF8.GetBytes(js.Serialize(new Request { id = q.id, kind = q.kind, title = q.title, text = q.text, by = q.by, date = q.date, tags = q.tags, ais = q.ais, files = q.files }))); o["items/" + q.id + ".bin"] = delegate { return item; };
                    Publish("Đang đăng bài", BoxPath(c), c.token, delegate { return o; }); lock (Gate) { q.wait = false; SaveBoard(); }
                }
                return true;
            }
        }
        public Request SendRequest(string title, string text, string by, List<string> ais, List<string> tags, List<Att> files)
        {
            Need(); text = (text ?? "").Trim(); by = (by ?? "").Trim();
            title = Head(title, text); if (title.Length == 0) throw new UserError("Hãy viết tiêu đề."); if (text.Length > 20000) throw new UserError("Nội dung quá dài. Hãy gửi phần dài dưới dạng file.");
            if (by.Length > 60) by = by.Substring(0, 60);
            if (files.Count > 300) throw new UserError("Mỗi bài tối đa 300 file.");
            var q = new Request { id = DateTime.UtcNow.ToString("yyyyMMddHHmmss") + Txt.NewId().Substring(0, 10), kind = "change", title = title, text = text, by = by, date = Now(), ais = ais, tags = CleanTags(tags) }; long total = 0;
            foreach (Att f in files)
            {
                if (!Regex.IsMatch(f.blob ?? "", "^[0-9a-f]{24}$") || !SafePath(f.name)) throw new UserError("Tên file không dùng được: {0}", f.name); string p = Path.Combine(TmpDir, f.blob), id = f.blob; if (!File.Exists(p)) throw new UserError("File {0} chưa tải xong. Hãy chọn lại.", f.name);
                byte[] b = File.ReadAllBytes(p); total += b.LongLength; if (total > MaxReq) throw new UserError("Tổng dung lượng tối đa 200 MB cho mỗi bài.");
                q.files.Add(new Att { name = f.name, blob = id, size = b.LongLength, sha = Txt.Sha(b) });
            }
            Directory.CreateDirectory(CacheDir); foreach (Att f in q.files) { string to = Path.Combine(CacheDir, f.blob); if (!File.Exists(to)) File.Move(Path.Combine(TmpDir, f.blob), to); }
            lock (Gate) { S.nick = by; q.mine = q.wait = true; Requests.Insert(0, q); Save(); SaveBoard(); }
            try { FlushOutbox(); } catch (UserError) { } return q;
        }

        public void CheckInbox()
        {
            Vault v = Vault.Parse(S.source); if (v == null || !InboxReady) return; InboxConf c = conf.inbox; Dictionary<string, object> t;
            try { t = J("GET", BoxPath(c) + "/git/trees/HEAD?recursive=1", null, c.token); } catch (InvalidOperationException) { return; }
            string sha = (string)t["sha"]; if (sha == inboxTree) return; var ids = new List<string>();
            foreach (object o in (System.Collections.IEnumerable)t["tree"]) { Match m = Regex.Match((string)((Dictionary<string, object>)o)["path"], "^items/([0-9a-z]{24})\\.bin$"); if (m.Success) ids.Add(m.Groups[1].Value); }
            List<Request> now; lock (Gate) now = Requests.Where(r => r.wait || ids.Contains(r.id)).ToList(); int before = now.Count;
            foreach (string id in ids.Where(i => now.All(r => r.id != i)).OrderByDescending(x => x).Take(400))
            {
                byte[] d = Call("GET", BoxPath(c) + "/contents/items/" + id + ".bin", null, c.token, true); if (d == null) continue;
                try { Request r = js.Deserialize<Request>(v.Open(id, d)); if (r.id != id || r.files.Any(f => !SafePath(f.name) || !Regex.IsMatch(f.blob ?? "", "^[0-9a-f]{24}$"))) continue; r.mine = r.wait = false; now.Add(r); } catch (Exception) { }
            }
            lock (Gate)
            {
                var had = new HashSet<string>(Requests.Select(x => x.id)); bool first = inboxTree == null && Requests.Count == 0; int fresh = now.Count - before; inboxTree = sha; Requests = now.OrderByDescending(r => r.id).ToList(); SaveBoard();
                if (fresh > 0 && !first && IsAdmin) { foreach (Request q in Requests.Where(x => !had.Contains(x.id)).Take(5).Reverse()) Tell("request", q.id, M("Có bài chờ duyệt"), M("{0}", Head(q.title, q.text))); Save(); }
            }
        }

        public byte[] AttData(string req, int i, out string name)
        {
            Request r = Seen(req); if (r == null || i < 0 || i >= r.files.Count) throw new UserError("Không tìm thấy file này.");
            Att f = r.files[i]; name = f.name; string p = Path.Combine(CacheDir, f.blob); if (File.Exists(p)) { byte[] h = File.ReadAllBytes(p); if (Txt.Sha(h) == f.sha) return h; }
            if (r.wait) throw new UserError("Không tìm thấy file này."); Vault v = Need(); InboxConf c = Box(); byte[] d = Call("GET", BoxPath(c) + "/contents/files/" + f.blob + ".bin", null, c.token, true); if (d == null) throw new UserError("Không tìm thấy file này.");
            d = v.OpenBytes(f.blob, d); if (Txt.Sha(d) != f.sha) throw new UserError("File tải về không khớp mã kiểm tra, app sẽ tải lại."); Directory.CreateDirectory(CacheDir); File.WriteAllBytes(p, d); return d;
        }
        // Lưu các file đính kèm ra thư mục tải về để xem. App không tự mở file do người khác gửi.
        public string AttSave(string req)
        {
            Request r = Seen(req); if (r == null || r.files.Count == 0) throw new UserError("Không tìm thấy file này.");
            string root = Path.Combine(string.IsNullOrEmpty(S.downloads) ? dir : S.downloads, "Edulab"), d = Path.Combine(root, r.id);
            for (int i = 0; i < r.files.Count; i++) { string n; byte[] b = AttData(req, i, out n); string p = Local(d, n); Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllBytes(p, b); }
            return r.files.Count == 1 ? Local(d, r.files[0].name) : d;
        }
    }
}
