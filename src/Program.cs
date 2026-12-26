using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Edulab")]
[assembly: AssemblyProduct("Edulab")]
[assembly: AssemblyVersion("0.8.2.0")]

namespace Edulab
{
    public interface IShell { string Pick(string title, string start); void Copy(string text); void Open(string url); void Reveal(string path); bool Startup { get; set; } }

    // Máy chủ nhỏ chỉ nghe trên 127.0.0.1; mọi lệnh phải kèm mã ngẫu nhiên của phiên này.
    public class Server
    {
        readonly TcpListener l; readonly string token, view = Txt.NewId() + Txt.NewId(); readonly Engine e; readonly IShell sh; readonly Action check;
        readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        public int Port;
        public string Key { get { return token; } }
        public string Url { get { return "http://127.0.0.1:" + Port + "/?k=" + token; } }

        [DllImport("kernel32.dll")] static extern bool SetHandleInformation(IntPtr h, int mask, int flags);
        public Server(Engine engine, IShell shell, Action checkNow, int port, string tok)
        {
            e = engine; sh = shell; check = checkNow; token = tok;
            l = new TcpListener(IPAddress.Loopback, port); l.Start();
            // không để Edge hay bản app mới giữ hộ cổng này, nếu không bản mới không dùng lại được
            try { SetHandleInformation(l.Server.Handle, 1, 0); } catch (Exception) { }
            Port = ((IPEndPoint)l.LocalEndpoint).Port;
            var t = new Thread(Loop); t.IsBackground = true; t.Start();
        }
        void Loop() { while (true) { TcpClient c; try { c = l.AcceptTcpClient(); } catch (Exception) { return; } ThreadPool.QueueUserWorkItem(delegate { try { using (c) Serve(c); } catch (Exception) { } }); } }

        void Serve(TcpClient c)
        {
            c.ReceiveTimeout = 15000; c.SendTimeout = 15000; Stream s = c.GetStream();
            var head = new MemoryStream(); int m = 0, b;
            while (m < 4) { b = s.ReadByte(); if (b < 0 || head.Length > 32768) return; head.WriteByte((byte)b); m = b == (m % 2 == 0 ? 13 : 10) ? m + 1 : b == 13 ? 1 : 0; }
            string[] ln = Encoding.ASCII.GetString(head.ToArray()).Split(new[] { "\r\n" }, StringSplitOptions.None); string[] rq = ln[0].Split(' ');
            var h = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string x in ln.Skip(1)) { int i = x.IndexOf(':'); if (i > 0) h[x.Substring(0, i).Trim()] = x.Substring(i + 1).Trim(); }
            string v; int len = h.TryGetValue("Content-Length", out v) ? int.Parse(v) : 0;
            if (rq.Length < 2 || len < 0 || len > 42000000) return;
            var body = new byte[len]; for (int got = 0; got < len; ) { int n = s.Read(body, got, len - got); if (n <= 0) return; got += n; }
            string host = h.TryGetValue("Host", out v) ? v : "", key = h.TryGetValue("X-Key", out v) ? v : "";
            // Bảo tàng chạy ở tên miền localhost, khác 127.0.0.1 của app, nên trình duyệt tách nó sang tiến trình riêng. Mã "view" chỉ xem được bảo tàng.
            if ((host == "localhost:" + Port || host == "127.0.0.1:" + Port) && (rq[1].StartsWith("/museum?") || rq[1].StartsWith("/m/"))) { Museum(s, rq[1], key); return; }
            if (host != "127.0.0.1:" + Port) { Send(s, 403, "text/plain", new byte[0]); return; }
            string[] pq = rq[1].Split(new[] { '?' }, 2);
            if (pq[0] == "/")
            {
                if (pq.Length < 2 || pq[1] != "k=" + token) { Send(s, 403, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Hãy mở Edulab từ biểu tượng của app.")); return; }
                string pg = Encoding.UTF8.GetString(Res("ui.html")).Replace("/*I18N*/{}", js.Serialize(L10n.Table)); Send(s, 200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(pg)); return;
            }
            if (pq[0] == "/icon.png") { Send(s, 200, "image/png", Res("icon.png")); return; }
            if (key != token || !pq[0].StartsWith("/api/")) { Send(s, 403, "text/plain", new byte[0]); return; }
            if (pq[0] == "/api/file")
            {
                try
                {
                    string[] a = pq[1].Split('/'); string nm; byte[] d = e.AttData(a[0], int.Parse(a[1]), out nm); string x = Path.GetExtension(nm).ToLowerInvariant();
                    Send(s, 200, Types.TryGetValue(x, out v) ? v : "application/octet-stream", d);
                }
                catch (Exception x) { Send(s, 404, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(x.Message)); }
                return;
            }
            object r; int code = 200;
            try
            {
                if (pq[0] == "/api/attach") { r = e.Attach(Uri.UnescapeDataString(pq.Length > 1 ? pq[1] : ""), body); Send(s, 200, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(js.Serialize(r))); return; }
                var q = len > 0 ? js.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(body)) : new Dictionary<string, object>();
                r = Api(pq[0].Substring(5), q) ?? new { ok = true };
            }
            catch (UserError x) { code = 400; r = new { error = x.Message, args = x.A }; }
            catch (Exception x) { code = 500; r = new { error = "Có lỗi: {0}", args = new object[] { x.Message } }; }
            Send(s, code, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(r is Raw ? ((Raw)r).s : js.Serialize(r)));
        }
        class Raw { public string s; }   // đã ghi thành chữ khi còn giữ khóa, nên dữ liệu không đổi giữa chừng
        void Museum(Stream s, string url, string key)
        {
            if (url.StartsWith("/museum?"))
            {
                if (!url.Contains("k=" + view)) { Send(s, 403, "text/plain", new byte[0]); return; }
                string pg = Encoding.UTF8.GetString(Res("museum.html")).Replace("/*STAGE*/", Encoding.UTF8.GetString(Res("stage.js"))).Replace("/*I18N*/{}", js.Serialize(L10n.Table));
                Send(s, 200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(pg), "Content-Security-Policy: default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src blob: data:; connect-src 'self'; frame-ancestors http://127.0.0.1:" + Port); return;
            }
            if (key != view && key != token) { Send(s, 403, "text/plain", new byte[0]); return; }
            try { Send(s, 200, url == "/m/index" ? "application/json; charset=utf-8" : "application/octet-stream", e.MuseumData(url.Substring(3))); }
            catch (UserError x) { Send(s, 404, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(js.Serialize(new { error = x.Message, args = x.A }))); }
        }
        static void Send(Stream s, int code, string type, byte[] d) { Send(s, code, type, d, "X-Frame-Options: DENY"); }
        static void Send(Stream s, int code, string type, byte[] d, string extra)
        {
            byte[] h = Encoding.ASCII.GetBytes("HTTP/1.1 " + code + " X\r\nContent-Type: " + type + "\r\nContent-Length: " + d.Length + "\r\nCache-Control: no-store\r\n" + extra + "\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n");
            s.Write(h, 0, h.Length); s.Write(d, 0, d.Length); s.Flush();
        }
        static byte[] Res(string n) { using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(n)) using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); } }

        static readonly Dictionary<string, string> Types = new Dictionary<string, string> { { ".png", "image/png" }, { ".jpg", "image/jpeg" }, { ".jpeg", "image/jpeg" }, { ".webp", "image/webp" }, { ".gif", "image/gif" }, { ".mp4", "video/mp4" }, { ".webm", "video/webm" }, { ".mov", "video/quicktime" }, { ".txt", "text/plain; charset=utf-8" }, { ".md", "text/plain; charset=utf-8" } };
        static List<string> Ls(Dictionary<string, object> q, string k) { object o; return q.TryGetValue(k, out o) && o is System.Collections.IEnumerable && !(o is string) ? ((System.Collections.IEnumerable)o).Cast<object>().Select(x => x.ToString()).ToList() : new List<string>(); }
        static string G(Dictionary<string, object> q, string k) { object o; return q.TryGetValue(k, out o) && o != null ? o.ToString() : ""; }
        static bool B(Dictionary<string, object> q, string k) { object o; return q.TryGetValue(k, out o) && o is bool && (bool)o; }

        static List<Att> Atts(Dictionary<string, object> q)
        {
            object o; var r = new List<Att>(); if (!q.TryGetValue("files", out o) || !(o is System.Collections.IEnumerable)) return r;
            foreach (object x in (System.Collections.IEnumerable)o) { var d = x as Dictionary<string, object>; if (d != null) r.Add(new Att { blob = G(d, "id"), name = G(d, "name") }); } return r;
        }
        bool Entered;
        object Api(string op, Dictionary<string, object> q)
        {
            string key = G(q, "key"), id = G(q, "id");
            switch (op)
            {
                case "state":
                    lock (e.Gate)
                    {
                        if (G(q, "rev") == e.Rev.ToString()) return new { rev = e.Rev, same = true };
                        return new Raw { s = js.Serialize(new { rev = e.Rev, setup = e.S.setup, root = e.S.root, downloads = e.S.downloads, linked = e.S.source != "", link = Program.Link() == "" ? e.S.source : null, auto = e.S.auto, watch = e.S.watch, startup = sh.Startup,
                            ais = e.S.ais, log = e.S.log, notes = e.S.notes, pages = e.Pages, tdir = e.S.tdir, pdir = e.S.pdir, template = e.S.template, admin = e.IsAdmin, publisher = e.CanPublish, askRole = e.S.askRole && !Entered, lang = e.S.lang, theme = e.S.theme, nick = e.S.nick, gemini = e.S.gemini, askNext = e.S.askRole, job = e.Job, repo = e.IsAdmin ? e.RepoUrl : "", inboxBad = e.InboxBad, board = e.B, requests = e.Visible, inbox = e.InboxReady, inboxName = e.CanPublish ? e.InboxName : "", adminCode = e.HasAdminCode, remote = e.RemoteState, remoteArgs = e.RemoteArgs, remoteBad = e.RemoteBad, checking = e.Checking, lastCheck = e.LastCheck, app = Engine.AppVer, autoApp = e.S.autoApp, autoPub = e.IsAdmin && e.S.autoPub, appNew = e.AppNew != null && e.AppBlocked != e.AppNew.ver ? e.AppNew.ver : null, museum = e.Mu == null ? null : new { k = view, cover = e.Mu.cover, looks = e.Mu.looks.Count, names = e.Mu.looks.Select(x => x.ch).Distinct() }, defaults = new { root = Program.DefaultRoot(), downloads = Program.Downloads() } }) };
                    }
                case "scan": return new { ais = e.Preview(G(q, "root").Trim().Trim('"')), exists = Directory.Exists(G(q, "root").Trim().Trim('"')) };
                case "pick": return new { path = sh.Pick(G(q, "title"), G(q, "start")) };
                case "settings": e.Setup(G(q, "root"), q.ContainsKey("downloads") ? G(q, "downloads") : e.S.downloads != "" ? e.S.downloads : Program.Downloads(), q.ContainsKey("source") ? G(q, "source") : e.S.source, G(q, "tdir"), B(q, "auto"), q.ContainsKey("watch") ? B(q, "watch") : e.S.watch); sh.Startup = B(q, "startup"); check(); return null;
                case "check": check(); return null;
                case "import": return e.Import(key, G(q, "name"), G(q, "text"), B(q, "dry"), G(q, "size"));
                case "save-edit": e.SaveEdit(key, G(q, "size")); return null;
                case "install": e.InstallPending(key); return null;
                case "enter": lock (e.Gate) { Entered = true; e.S.askRole = !B(q, "hide"); e.Save(); } return null;
                case "prefs": lock (e.Gate) { if (G(q, "lang") != "") e.S.lang = G(q, "lang"); if (G(q, "theme") != "") e.S.theme = G(q, "theme"); if (q.ContainsKey("askRole")) e.S.askRole = B(q, "askRole"); if (q.ContainsKey("autoApp")) e.S.autoApp = B(q, "autoApp"); if (q.ContainsKey("autoPub") && e.IsAdmin) e.S.autoPub = B(q, "autoPub"); e.Save(); } return null;
                case "app-update": if (e.AppNew == null) throw new UserError("Chưa có bản mới của Edulab."); Program.Restart(true); return null;
                case "admin": e.BecomeAdmin(G(q, "code")); check(); return null;
                case "admin-leave": e.LeaveAdmin(); return null;
                case "admin-code": return new { code = e.NewAdminCode() };
                case "inbox": e.SetInbox(G(q, "repo"), G(q, "token")); check(); return null;
                case "detach": e.Detach(id); return null;
                case "post": return new { sent = e.Post(G(q, "title"), G(q, "text"), G(q, "by"), Ls(q, "ais"), Ls(q, "tags"), Atts(q)) };
                case "request-status": e.RequestStatus(id, G(q, "status")); return null;
                case "read": e.ReadNotes(id); return null;
                case "request-save": sh.Reveal(e.AttSave(id)); return null;
                case "publish-ai": return new { n = e.PublishAI(key) };
                case "template-scan": return e.TemplateScan(G(q, "dir"));
                case "template-publish": e.TemplatePublish(G(q, "dir"), G(q, "note")); return null;
                case "page": return e.PageGet(id);
                case "page-new": return new { id = e.PageNew(G(q, "title"), G(q, "text"), G(q, "type"), G(q, "file"), G(q, "ai")) };
                case "page-save": return new { updated = e.PageSave(id, q) };
                case "page-version": return e.PageVersion(id, B(q, "dry"), G(q, "size"), G(q, "note"));
                case "page-changes": return e.PageChanges(id, G(q, "ver"));
                case "page-restore": e.PageRestore(id, G(q, "ver")); return null;
                case "page-trash": e.PageTrash(id, B(q, "on")); return null;
                case "page-delete": e.PageDelete(id); return null;
                case "page-copy": return new { id = e.PageCopy(id, G(q, "suffix")) };
                case "page-export": sh.Reveal(e.PageExport(id, G(q, "ext"))); return null;
                case "page-link": e.PageLink(id, G(q, "url")); return null;
                case "page-clip": { string t = e.PageText(id); if (t.Length == 0) throw new UserError("Trang này chưa có nội dung."); sh.Copy(t); return null; }
                case "page-open": { string t = e.PageText(id); if (t.Length > 0) sh.Copy(t); sh.Open(e.Pages.First(x => x.id == id).url); return null; }
                case "project-create": e.ProjectCreate(G(q, "name"), G(q, "dest")); sh.Reveal(Path.Combine(G(q, "dest").Trim().Trim('"'), G(q, "name").Trim())); return null;
                case "template-open": sh.Reveal(e.TemplatePath(G(q, "path"))); return null;
                case "open-repo": sh.Open(e.RepoUrl); return null;
                case "open-token": if (!e.IsAdmin && e.HasAdminCode) throw new UserError("Chỉ admin mới làm được việc này."); sh.Open(G(q, "to") == "repo" ? "https://github.com/new?name=" + Uri.EscapeDataString(e.RepoUrl.Split('/').Last() + "-gop-y") + "&visibility=private" : e.TokenUrl); return null;
                case "rollback": e.Rollback(key, G(q, "ver")); return null;
                case "restore": e.Restore(key); return null;
                case "changes": return e.Changes(key, G(q, "ver"));
                case "copy": sh.Copy(e.Copied(key)); return null;
                case "export": sh.Reveal(e.Export(key, G(q, "ext"))); return null;
                case "folder": sh.Reveal(e.CurrentPath(key)); return null;
                case "gemini-save": e.GeminiSave(G(q, "url")); return null;
                case "gemini-open": if (e.S.gemini == "") throw new UserError("Chưa có đường dẫn Gemini Skills."); sh.Open(e.S.gemini); return null;
            }
            throw new UserError("Lệnh không tồn tại.");
        }
    }

    // Bảng dịch: mỗi dòng trong i18n.txt là "tiếng Việt<TAB>English<TAB>中文".
    public static class L10n
    {
        public static readonly Dictionary<string, string[]> Table = Load();
        static Dictionary<string, string[]> Load()
        {
            var d = new Dictionary<string, string[]>();
            using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("i18n.txt"), Encoding.UTF8)) { string l; while ((l = r.ReadLine()) != null) { string[] p = l.Split('\t'); if (p.Length == 3) d[p[0]] = new[] { p[1], p[2] }; } }
            return d;
        }
        static string One(string lang, string s) { string[] x; return lang != "vi" && s != null && Table.TryGetValue(s, out x) ? x[lang == "zh" ? 1 : 0] : s ?? ""; }
        public static string T(string lang, Msg m) { return System.Text.RegularExpressions.Regex.Replace(One(lang, m.t), @"\{(\d)\}", delegate(System.Text.RegularExpressions.Match g) { int i = int.Parse(g.Groups[1].Value); return m.a != null && i < m.a.Length && m.a[i] != null ? One(lang, m.a[i].ToString()) : ""; }); }
    }

    class Desktop : IShell
    {
        readonly Form ui; const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public Desktop(Form f) { ui = f; }
        public string Pick(string title, string start)
        {
            return (string)ui.Invoke((Func<string>)delegate
            {
                using (var top = new Form { TopMost = true, ShowInTaskbar = false, Opacity = 0, FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.CenterScreen, Size = new Size(1, 1) })
                using (var d = new FolderBrowserDialog { Description = title, SelectedPath = Directory.Exists(start) ? start : "" })
                { top.Show(); top.Activate(); return d.ShowDialog(top) == DialogResult.OK ? d.SelectedPath : ""; }
            });
        }
        public void Copy(string t) { ui.Invoke((Action)delegate { try { Clipboard.SetDataObject(t, true, 8, 120); } catch (ExternalException) { throw new UserError("Windows đang khóa bộ nhớ tạm. Hãy thử lại."); } }); }
        public void Open(string url) { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        public void Reveal(string p) { if (File.Exists(p)) Process.Start("explorer.exe", "/select,\"" + p + "\""); else { Directory.CreateDirectory(p); Process.Start("explorer.exe", "\"" + p + "\""); } }
        public bool Startup
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(Run)) return k != null && k.GetValue("Edulab") != null; }
            set { using (var k = Registry.CurrentUser.CreateSubKey(Run)) { if (value) k.SetValue("Edulab", "\"" + Application.ExecutablePath + "\" --tray"); else k.DeleteValue("Edulab", false); } }
        }
    }

    // Dùng cho kiểm thử tự động: ghi lại hành động thay vì mở cửa sổ thật.
    class Recorder : IShell
    {
        readonly string f; public Recorder(string file) { f = file; }
        void W(string s) { lock (this) File.AppendAllText(f, s + "\n"); }
        public string Pick(string t, string s) { W("pick"); return s; }
        public void Copy(string t) { W("copy " + Txt.Sha(t)); }
        public void Open(string u) { W("open " + u); }
        public void Reveal(string p) { W("reveal " + p); }
        public bool Startup { get; set; }
    }

    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int n);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        delegate bool EnumProc(IntPtr h, IntPtr l);
        static Server srv; static Engine eng; static string data; static readonly AutoResetEvent kick = new AutoResetEvent(false);

        public static string Downloads()
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders")) { object v = k == null ? null : k.GetValue("{374DE290-123F-4565-9164-39C4925E467B}"); if (v != null) return Environment.ExpandEnvironmentVariables(v.ToString()); } } catch (Exception) { }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }
        public static string DefaultRoot() { string d = Path.Combine(Downloads(), "AI TRAINED", "AI Trained"); return Directory.Exists(d) ? d : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Edulab", "AI"); }
        // Bản phát hành mang sẵn link ở cuối file exe (tools/publish.py ghi vào), nên người nhận chỉ cần file exe và không phải dán gì.
        static string link;
        public static string Link()
        {
            if (link != null) return link; string s = "";
            try
            {
                byte[] b; using (var f = new FileStream(Application.ExecutablePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { b = new byte[Math.Min(600, f.Length)]; f.Seek(-b.Length, SeekOrigin.End); int n = 0, k; while (n < b.Length && (k = f.Read(b, n, b.Length - n)) > 0) n += k; }
                int e = b.Length - 10; if (e > 0 && Encoding.ASCII.GetString(b, e + 2, 8) == "EDULINK1") { int n = b[e] + b[e + 1] * 256; if (n <= e) s = Encoding.ASCII.GetString(b, e - n, n); }
                string p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "edulab.link"); if (s == "" && File.Exists(p)) s = File.ReadAllText(p).Trim();
            }
            catch (Exception) { }
            return link = Vault.Parse(s) == null ? "" : s;
        }
        // Gọi trước khi đọc phần còn lại, lúc file exe chưa bị thay.
        static void UseLink() { if (Link() != "" && eng.S.source == "") eng.S.source = Link(); }
        // Mở thẳng trong file nén: Windows, WinRAR và 7-Zip chép app ra thư mục tạm rồi xóa đi.
        public static bool InZip(string p) { string t = Path.GetTempPath().TrimEnd('\\', '/'), d = Path.GetDirectoryName(p); return d.StartsWith(t, StringComparison.OrdinalIgnoreCase) && System.Text.RegularExpressions.Regex.IsMatch(d.Substring(t.Length), @"[\\/](Temp\d*_[^\\/]*|Rar\$[^\\/]*|7z[OE][^\\/]*|[^\\/]*\.(zip|rar|7z)[^\\/]*)([\\/]|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase); }
        static string Seed() { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "edulab.board.json"); }
        static string Arg(string[] a, string n) { int i = Array.IndexOf(a, n); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }

        [STAThread]
        static int Main(string[] args)
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
            data = Arg(args, "--data") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Edulab");
            args0 = args; string wait = Arg(args, "--wait"); if (wait != null) try { Process.GetProcessById(int.Parse(wait)).WaitForExit(20000); } catch (Exception) { }
            if (args.Contains("--headless"))
            {
                head = true; exe = Arg(args, "--exe") ?? exe;
                Directory.CreateDirectory(data); eng = new Engine(data); if (Arg(args, "--raw") != null) { eng.RawBase = Arg(args, "--raw"); eng.ApiBase = eng.RawBase + "/api"; }
                eng.Notify = delegate(Msg t, Msg b) { File.AppendAllText(Path.Combine(data, "shell.log"), "notify " + L10n.T(eng.S.lang, t) + " | " + L10n.T(eng.S.lang, b) + "\n"); }; UseLink(); eng.MoveLinks(); eng.LoadBoard(Seed()); eng.LoadPages(); eng.LoadMuseum();
                srv = new Server(eng, new Recorder(Path.Combine(data, "shell.log")), delegate { kick.Set(); }, int.Parse(Arg(args, "--port") ?? "0"), Arg(args, "--token") ?? Token()); eng.Welcome();
                Console.WriteLine(srv.Url); Worker(); return 0;
            }
            bool first; using (var mx = new Mutex(true, "Edulab.One", out first))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, "Edulab.Show"))
            {
                if (!first) { show.Set(); return 0; }
                Application.EnableVisualStyles();
                if (InZip(Application.ExecutablePath)) { MessageBox.Show(L10n.T(System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ? "zh" : System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "vi" ? "vi" : "en", Engine.M("Bạn đang mở Edulab ngay trong file nén. Hãy giải nén ra một thư mục trước, rồi mở Edulab.exe ở đó.")), "Edulab", MessageBoxButtons.OK, MessageBoxIcon.Information); return 0; }
                try { Desk(args.Contains("--tray"), show); }
                catch (Exception e) { MessageBox.Show("Edulab không khởi động được.\n\n" + e.Message, "Edulab", MessageBoxButtons.OK, MessageBoxIcon.Error); return 1; }
                GC.KeepAlive(mx);
            }
            return 0;
        }

        static void Desk(bool hidden, EventWaitHandle show)
        {
            var ui = new Form { ShowInTaskbar = false }; IntPtr force = ui.Handle;
            eng = new Engine(data); if (Arg(args0, "--raw") != null) { eng.RawBase = Arg(args0, "--raw"); eng.ApiBase = eng.RawBase + "/api"; } UseLink(); eng.MoveLinks(); eng.LoadBoard(Seed()); eng.LoadPages(); eng.LoadMuseum(); bye = delegate { ui.BeginInvoke((Action)Application.Exit); };
            // Vừa tự cập nhật lúc cửa sổ đang mở: dùng lại đúng cổng và mã phiên cũ để cửa sổ đó nối tiếp, người dùng không phải mở lại gì.
            bool keep = false; string port = Arg(args0, "--port"), tok = Arg(args0, "--token");
            for (int i = 0; port != null && tok != null && !keep && i < 20; i++) try { srv = new Server(eng, new Desktop(ui), delegate { kick.Set(); }, int.Parse(port), tok); keep = true; } catch (SocketException) { Thread.Sleep(250); }
            if (!keep) srv = new Server(eng, new Desktop(ui), delegate { kick.Set(); }, 0, Token());
            Icon ic; try { ic = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { ic = SystemIcons.Application; }
            var tray = new NotifyIcon { Icon = ic, Text = "Edulab", Visible = true };
            var menu = new ContextMenuStrip();
            menu.Items.Add("Mở Edulab", null, delegate { OpenWindow(); });
            menu.Items.Add("Kiểm tra ngay", null, delegate { kick.Set(); });
            menu.Items.Add("Thoát", null, delegate { tray.Visible = false; Application.Exit(); });
            tray.ContextMenuStrip = menu;
            tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) OpenWindow(); };
            tray.BalloonTipClicked += delegate { OpenWindow(); };
            eng.Notify = delegate(Msg t, Msg b) { string x = L10n.T(eng.S.lang, t), y = L10n.T(eng.S.lang, b); ui.BeginInvoke((Action)delegate { tray.ShowBalloonTip(8000, x, y.Trim().Length == 0 ? " " : y, ToolTipIcon.Info); }); };
            menu.Opening += delegate { menu.Items[0].Text = L10n.T(eng.S.lang, Engine.M("Mở Edulab")); menu.Items[1].Text = L10n.T(eng.S.lang, Engine.M("Kiểm tra cập nhật")); menu.Items[2].Text = L10n.T(eng.S.lang, Engine.M("Thoát")); };
            if (keep) hidden = true; eng.Welcome();   // không dò lại cửa sổ ở đây: nó đang tự nạp lại trang nên tên cửa sổ đổi trong chốc lát
            if (!hidden || !eng.S.setup) opening = DateTime.UtcNow;
            var w = new Thread(Worker); w.IsBackground = true; w.Start();
            var a = new Thread((ThreadStart)delegate { while (show.WaitOne()) ui.BeginInvoke((Action)OpenWindow); }); a.IsBackground = true; a.Start();
            // Chỉ có một Edulab chạy, nên cửa sổ còn lại từ lần trước là cửa sổ đã mất kết nối.
            for (int i = 0; !keep && i < 25 && Window() != IntPtr.Zero; i++) { if (i % 8 == 4) PostMessage(Window(), 0x10, IntPtr.Zero, IntPtr.Zero); Thread.Sleep(150); }
            if (!hidden || !eng.S.setup) OpenWindow();
            Application.Run(); tray.Dispose();
        }

        // Thay bản mới rồi mở lại. Không có cửa sổ nào đang mở thì tự thay; đang mở thì chờ người dùng bấm.
        static volatile bool ask; static bool swept, head; static readonly DateTime born = DateTime.UtcNow; static string exe = Application.ExecutablePath;
        public static void Restart(bool now) { ask = true; kick.Set(); }
        static void Reborn(bool open)
        {
            string a = (open ? "" : "--tray ") + "--wait " + Process.GetCurrentProcess().Id;
            if (head) { File.AppendAllText(Path.Combine(data, "shell.log"), "restart " + a.Split(' ')[0] + "\n"); Environment.Exit(0); }
            if (Window() != IntPtr.Zero) a += " --port " + srv.Port + " --token " + srv.Key;
            for (int i = 1; i < args0.Length; i++) if (args0[i - 1] == "--data" || args0[i - 1] == "--raw") a += " " + args0[i - 1] + " \"" + args0[i] + "\"";
            Process.Start(new ProcessStartInfo(exe, a) { UseShellExecute = false }); bye();
        }
        static string[] args0 = new string[0]; static Action bye = delegate { Environment.Exit(0); };
        static DateTime opening = DateTime.MinValue;   // cửa sổ vừa được gọi mở, Edge cần vài giây mới hiện
        static bool WindowOpen() { return head ? File.Exists(Path.Combine(data, "window.open")) : DateTime.UtcNow < opening.AddSeconds(30) || Window() != IntPtr.Zero; }

        static void Worker()
        {
            DateTime next = DateTime.MinValue;
            while (true)
            {
                try { eng.CheckLocal(); if (DateTime.UtcNow >= next) { eng.CheckRemote(); next = DateTime.UtcNow.AddMinutes(3); } eng.AutoPublish(); if (ask || (eng.AppNew != null && eng.AppBlocked != eng.AppNew.ver && eng.Job == null && !WindowOpen())) { bool o = ask; ask = false; if (eng.SwapApp(exe)) { Reborn(o); return; } } if (!swept && DateTime.UtcNow > born.AddMinutes(1)) { swept = true; Engine.DropOld(exe); } }
                catch (Exception e) { lock (eng.Gate) { eng.Log(true, "Lỗi khi kiểm tra: {0}", e.Message); eng.Rev++; } }
                if (kick.WaitOne(4000)) next = DateTime.MinValue;
            }
        }
        static string Token() { var b = new byte[24]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b); return string.Concat(b.Select(x => x.ToString("x2")).ToArray()); }

        static IntPtr Window()
        {
            IntPtr hit = IntPtr.Zero;
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                var t = new StringBuilder(200); var c = new StringBuilder(80); GetWindowText(h, t, 200); GetClassName(h, c, 80);
                if (IsWindowVisible(h) && t.ToString() == "Edulab" && c.ToString().StartsWith("Chrome_WidgetWin")) { hit = h; return false; }
                return true;
            }, IntPtr.Zero);
            return hit;
        }
        static void OpenWindow()
        {
            opening = DateTime.UtcNow;
            IntPtr hit = Window();
            if (hit != IntPtr.Zero) { if (IsIconic(hit)) ShowWindow(hit, 9); SetForegroundWindow(hit); return; }
            string br = Browser("msedge.exe") ?? Browser("chrome.exe");
            if (br == null) { Process.Start(new ProcessStartInfo(srv.Url) { UseShellExecute = true }); return; }
            Process.Start(new ProcessStartInfo(br, "--app=\"" + srv.Url + "\" --user-data-dir=\"" + Path.Combine(data, "window") + "\" --window-size=1120,800 --no-first-run --no-default-browser-check --disable-features=Translate,msEdgeTranslate") { UseShellExecute = false });
        }
        static string Browser(string exe)
        {
            foreach (RegistryKey root in new[] { Registry.CurrentUser, Registry.LocalMachine })
                using (var k = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + exe)) { string p = k == null ? null : k.GetValue("") as string; if (p != null && File.Exists(p.Trim('"'))) return p.Trim('"'); }
            return null;
        }
    }
}
