// Trạng thái, thư mục AI, hai nguồn cập nhật (GitHub mã hóa, thư mục Downloads) và liên kết Gemini.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Edulab
{
    public class LinkBox { public string id, name, url, ver; public bool opened; }
    public class Hist { public string ver, file, note, date, src, kind; public int add, rem, words; public bool local; }
    public class Pending { public string ver, blob, file, note, date, kind; public int add, rem; }
    public class AI
    {
        public string key, title, folder, prefix, fam, ver, file, sha, lastRemote, problem; public string pubSha, gver;   // fam: họ tên file mà AI này đang dùng. gver: bản đã chép sang Gemini gần nhất
        public List<LinkBox> links = new List<LinkBox>();
        public List<Hist> history = new List<Hist>();   // cũ trước, mới sau
        public Pending pending;
        public bool edited; public string editVer, editKind; public int editAdd, editRem;
    }
    public class LogItem { public string t, text; public string[] a; public bool bad; }
    public class Note { public string id, t, kind, link, title, body; public string[] ta, ba; public bool read; }
    public class State
    {
        public int format = 1;
        public string root = "", downloads = "", source = "", tdir = "", pdir = "";
        public Template template;
        public bool setup, auto = true, watch = true, askRole = true, autoApp = true, autoPub = true;
        public string lang = "vi", theme = "system", nick = "", appSeen = "", appNote = "", baseRoot = "", gemini = "";
        public List<AI> ais = new List<AI>();
        public List<string> seen = new List<string>();
        public List<LogItem> log = new List<LogItem>();
        public List<Note> notes = new List<Note>();
    }
    public class RemoteVer { public string v, file, blob, sha, note, date, kind; public int add, rem, words; }
    public class RemoteAI { public string num, key, title; public List<RemoteVer> versions = new List<RemoteVer>(); }
    public class RemoteIndex { public int format; public List<RemoteAI> ais = new List<RemoteAI>(); }
    // Mọi câu app nói ra là một mẫu tiếng Việt kèm tham số, để giao diện dịch được sang ngôn ngữ đang chọn.
    public class Msg { public string t; public object[] a; }
    public class UserError : Exception { public object[] A; public UserError(string m, params object[] a) : base(m) { A = a; } }

    public partial class Engine
    {
        public const string Old = "Old";
        public readonly object Gate = new object();
        public State S = new State();
        public int Rev = 1;
        public string RemoteState = "", LastCheck = ""; public object[] RemoteArgs;
        public bool RemoteBad, Checking;
        public Action<Msg, Msg> Notify = delegate { };
        public static Msg M(string t, params object[] a) { return new Msg { t = t ?? "", a = a }; }
        public string RawBase = "https://raw.githubusercontent.com";
        readonly string dir; string etag; RemoteIndex cached;
        readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public Engine(string dataDir) { dir = dataDir; Directory.CreateDirectory(Path.Combine(dir, "base")); Load(); }

        string StateFile { get { return Path.Combine(dir, "state.json"); } }
        string BaseFile(AI a) { return Path.Combine(dir, "base", a.key + ".txt"); }
        static string Now() { return DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"); }

        void Load()
        {
            foreach (string f in new[] { StateFile, StateFile + ".bak" })
            {
                if (!File.Exists(f)) continue;
                try { S = js.Deserialize<State>(Txt.Read(f)) ?? new State(); return; } catch (Exception) { }
            }
        }
        public void Save()
        {
            string t = js.Serialize(S);
            if (File.Exists(StateFile)) File.Copy(StateFile, StateFile + ".bak", true);
            Txt.Write(StateFile, t); Rev++;
        }
        public void Log(bool bad, string text, params object[] a)
        {
            string[] x = a.Select(y => y == null ? "" : y.ToString()).ToArray();
            if (S.log.Count > 0 && S.log[0].text == text && S.log[0].a != null && S.log[0].a.SequenceEqual(x)) { S.log[0].t = Now(); return; }
            S.log.Insert(0, new LogItem { t = Now(), text = text, a = x, bad = bad });
            if (S.log.Count > 80) S.log.RemoveRange(80, S.log.Count - 80);
        }

        // Thông báo: hiện ở khay Windows và nằm trong chuông cho tới khi được xem. Gọi khi đang giữ Gate.
        void Tell(string kind, string link, Msg title, Msg body)
        {
            Func<Msg, string[]> A = m => (m.a ?? new object[0]).Select(x => x == null ? "" : x.ToString()).ToArray();
            S.notes.Insert(0, new Note { id = Txt.NewId(), t = Now(), kind = kind, link = link, title = title.t, ta = A(title), body = body.t, ba = A(body) });
            if (S.notes.Count > 60) S.notes.RemoveRange(60, S.notes.Count - 60); Rev++; Notify(title, body);
        }
        public void ReadNotes(string id) { lock (Gate) { foreach (Note n in S.notes) if (string.IsNullOrEmpty(id) || n.id == id) n.read = true; Save(); } }

        // ---------- Thư mục ----------
        static IEnumerable<string> Files(string d)
        {
            try { return Directory.GetFiles(d).Where(f => Names.Parse(f) != null).ToList(); } catch (Exception) { return new List<string>(); }
        }
        class Group { public string Key, Title, Folder, Main; public List<string> Older = new List<string>(); }
        static bool Family(string f, string fam) { NameInfo n = Names.Parse(f); return n != null && n.Key == fam; }

        // Mỗi thư mục con là một AI. File đang dùng: họ tên có file mới nhất, lấy số phiên bản cao nhất trong họ đó.
        // Các họ tên khác trong cùng thư mục (nhánh riêng, file đời đầu) được để yên.
        static List<Group> Scan(string root)
        {
            var all = new List<Group>();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return all;
            foreach (string d in Directory.GetDirectories(root).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                string nm = Path.GetFileName(d); if (nm.Equals(Old, StringComparison.OrdinalIgnoreCase) || nm.StartsWith(".")) continue;
                List<string> fs = Files(d).ToList(); var g = new Group { Key = Names.Slug(nm), Title = nm, Folder = d };
                if (fs.Count > 0) Pick(g, fs);
                else
                {
                    try { g.Main = Directory.GetFiles(d).Where(f => Regex.IsMatch(f, @"\.(txt|md)$", RegexOptions.IgnoreCase)).OrderByDescending(f => File.GetLastWriteTimeUtc(f)).FirstOrDefault(); } catch (Exception) { }
                }
                if (g.Main != null) all.Add(g);
            }
            foreach (var fam in Files(root).GroupBy(f => Names.Parse(f).Key))
            {
                NameInfo n = Names.Parse(fam.First()); var g = new Group { Key = n.Key, Title = Names.Title(n.Num, n.Key), Folder = root };
                if (all.All(x => x.Key != g.Key)) { Pick(g, fam.ToList()); all.Add(g); }
            }
            return all;
        }
        static void Pick(Group g, List<string> fs)
        {
            DateTime last = fs.Max(f => File.GetLastWriteTimeUtc(f));   // cùng mới trong một ngày thì ưu tiên họ có nhiều phiên bản hơn
            string fam = fs.GroupBy(f => Names.Parse(f).Key).Where(x => x.Max(f => File.GetLastWriteTimeUtc(f)) > last.AddDays(-1)).OrderByDescending(x => x.Count()).ThenByDescending(x => x.Max(f => File.GetLastWriteTimeUtc(f))).First().Key;
            fs = fs.Where(f => Family(f, fam)).ToList(); g.Main = Newest(fs); g.Older = fs.Where(f => f != g.Main).ToList();
        }
        static string Newest(IEnumerable<string> fs)
        {
            return fs.OrderByDescending(f => Names.Parse(f).V).ThenByDescending(f => File.GetLastWriteTimeUtc(f)).First();
        }
        public List<object> Preview(string root)
        {
            return Scan(root).Select(g => { NameInfo n = Names.Loose(g.Main); return (object)new { title = g.Title, raw = n.Raw.Contains(".") ? n.Raw : n.V.ToString(), ver = n.V.ToString(), old = g.Older.Count }; }).ToList();
        }
        public AI Find(string key)
        {
            AI a = S.ais.FirstOrDefault(x => x.key == key);
            if (a == null) throw new UserError("Không tìm thấy AI này trong app.");
            return a;
        }
        AI ByFamily(string fam) { return S.ais.FirstOrDefault(x => x.fam == fam); }
        AI Add(string key, string title, NameInfo n)
        {
            var a = new AI { key = key, title = title, prefix = n.Prefix, fam = n.Key };
            S.ais.Add(a); S.ais = S.ais.OrderBy(x => x.title, StringComparer.OrdinalIgnoreCase).ToList(); return a;
        }
        AI Ensure(NameInfo n, string title = null)
        {
            AI a = ByFamily(n.Key); if (a != null) return a;
            string key = n.Key; while (S.ais.Any(x => x.key == key)) key += "-2";
            title = Regex.Replace(title ?? "", "[\\\\/:*?\"<>|\\x00-\\x1f]+", " ").Trim(' ', '.');
            return Add(key, title.Length > 0 && title.Length < 80 ? title : Names.Title(n.Num, n.Key), n);
        }
        string FolderOf(AI a)
        {
            if (string.IsNullOrEmpty(a.folder))
            {
                if (string.IsNullOrEmpty(S.root)) throw new UserError("Chưa chọn thư mục AI. Mở Cài đặt để chọn.");
                a.folder = Path.Combine(S.root, a.title);
            }
            return a.folder;
        }

        // Đưa đường dẫn về một dạng duy nhất: bỏ dấu \ ở cuối và tên rút gọn kiểu PHUEDU~1.
        static string Full(string p) { p = Path.GetFullPath(p); return p.Length > 3 ? p.TrimEnd('\\', '/') : p; }
        static bool SameDir(string a, string b) { return string.Equals(Full(a), Full(b), StringComparison.OrdinalIgnoreCase); }
        public void Setup(string root, string downloads, string source, string tdir, bool auto, bool watch)
        {
            lock (Gate)
            {
                root = (root ?? "").Trim().Trim('"'); downloads = (downloads ?? "").Trim().Trim('"'); source = (source ?? "").Trim(); tdir = (tdir ?? "").Trim().Trim('"');
                if (root.Length == 0 || !Path.IsPathRooted(root)) throw new UserError("Hãy nhập đường dẫn đầy đủ của thư mục AI.");
                if (watch && IsAdmin && !Directory.Exists(downloads)) throw new UserError("Không thấy thư mục tải về: {0}", downloads);
                if (source.Length > 0 && Vault.Parse(source) == null) throw new UserError("Link GitHub cần có dạng https://github.com/tên/repo#khóa. Hãy dán đủ cả phần sau dấu #.");
                if (tdir.Length == 0) tdir = Path.Combine(Path.GetDirectoryName(root) ?? root, "Template");
                if (!Path.IsPathRooted(tdir) || Inside(root, tdir) || Inside(tdir, root)) throw new UserError("Thư mục Template phải là đường dẫn đầy đủ và tách riêng với thư mục AI.");
                root = Full(root); tdir = Full(tdir);
                try { Directory.CreateDirectory(root); } catch (Exception e) { throw new UserError("Không mở được thư mục AI: {0}", e.Message); }
                bool moved = S.root != root;
                S.root = root; S.downloads = downloads; S.auto = auto; S.watch = watch; if (S.tdir != tdir) { S.tdir = tdir; S.template = null; tcache = null; tag2 = null; }
                if (S.source != source) { S.source = source; SourceChanged(); etag = null; cached = null; tag2 = null; tcache = null; tag5 = null; tag6 = null; rel = null; Mu = null; RemoteState = ""; RemoteBad = false; foreach (AI a in S.ais) { a.lastRemote = null; a.pubSha = null; a.pending = null; } }
                if (moved) foreach (AI a in S.ais) a.folder = null;
                foreach (Group g in Scan(root)) Adopt(g);
                S.setup = true; Save();
            }
        }

        // Nhận file đang có sẵn trong thư mục; số cũ vượt quy tắc (3.15) được đổi sang số mới (4.5).
        void Adopt(Group g)
        {
            string f = g.Main; NameInfo n = Names.Loose(f); AI a = S.ais.FirstOrDefault(x => x.key == g.Key) ?? ByFamily(n.Key) ?? Add(g.Key, g.Title, n);
            a.folder = g.Folder;
            if (a.ver != null && a.fam == n.Key && Ver.Parse(a.ver).CompareTo(n.V) >= 0 && File.Exists(Path.Combine(a.folder, a.file))) return;
            a.prefix = n.Prefix; a.fam = n.Key;
            string raw = Txt.Read(f), t = Names.Stamp(raw, n.Raw, n.V), date = Iso(f);
            // File chưa có số thì giữ nguyên tên cho tới lần cập nhật đầu tiên.
            string name = !n.Raw.Contains(".") || (n.Raw == n.V.ToString() && t == raw) ? Path.GetFileName(f) : Names.Build(n.Prefix, n.V, n.Desc, n.Ext);
            foreach (string o in Files(Path.Combine(a.folder, Old)).Where(x => Family(x, a.fam)).Concat(g.Older).OrderBy(x => Names.Parse(x).V).ThenBy(x => File.GetLastWriteTimeUtc(x)))
            {
                NameInfo i = Names.Parse(o);
                if (a.history.All(h => h.ver != i.Raw)) a.history.Add(new Hist { ver = i.Raw, file = Path.GetFileName(o), note = Names.Note(i.Desc), date = Iso(o), src = "folder", local = true });
                if (SameDir(Path.GetDirectoryName(o), a.folder)) Archive(a, o, "");
            }
            if (name != Path.GetFileName(f) || t != raw)
            {
                Archive(a, f, "");
                Txt.Write(Path.Combine(a.folder, name), t);
                Log(false, "{0}: đổi số v{1} thành v{2}", a.title, n.Raw, n.V);
            }
            Commit(a, n.V, name, t, new Hist { note = n.Desc.Length > 0 ? Names.Note(n.Desc) : "", date = date, src = "folder" });
            // Đo mức sửa giữa các bản đang có trên máy để dòng thời gian thể hiện đúng.
            string prev = null, pv = null;
            foreach (Hist h in a.history)
            {
                string x; try { x = TextOf(a, h.ver); } catch (Exception) { x = null; } if (x == null) continue; h.words = Diff.Count(x);
                if (prev != null && h.add + h.rem == 0) { Edit e = Diff.Compare(Names.Stamp(prev, pv, Ver.Parse(h.ver)), Names.Stamp(x, h.ver, Ver.Parse(h.ver))); h.add = e.Added; h.rem = e.Removed; if (!e.Same) h.kind = e.Small ? "nho" : "lon"; }
                prev = x; pv = h.ver;
            }
        }
        static string Iso(string f) { return File.GetLastWriteTimeUtc(f).ToString("yyyy-MM-ddTHH:mm:ssZ"); }

        void Archive(AI a, string path, string suffix)
        {
            if (!File.Exists(path)) return;
            string d = Path.Combine(a.folder, Old); Directory.CreateDirectory(d);
            string b = Path.GetFileNameWithoutExtension(path) + suffix, x = Path.GetExtension(path), to = Path.Combine(d, b + x);
            for (int i = 2; File.Exists(to); i++)
            {
                if (Txt.Read(to) == Txt.Read(path)) { File.Delete(path); return; }
                to = Path.Combine(d, b + " (" + i + ")" + x);
            }
            File.Move(path, to);
        }

        static List<Hist> Sorted(List<Hist> h) { return h.OrderBy(x => Ver.Parse(x.ver)).ThenBy(x => x.date ?? "").ToList(); }
        void Commit(AI a, Ver v, string file, string text, Hist h)
        {
            a.ver = v.ToString(); a.file = file; a.sha = Txt.Sha(text); a.problem = null; a.edited = false; a.pending = null;
            Txt.Write(BaseFile(a), text);
            h.ver = a.ver; h.file = file; h.local = true; h.words = Diff.Count(text);
            a.history.RemoveAll(x => x.ver == h.ver); a.history.Add(h); a.history = Sorted(a.history);
            if (a.history.Count > 60) a.history.RemoveRange(0, a.history.Count - 60);
        }

        void Install(AI a, Ver v, string file, string text, Hist h)
        {
            string folder = FolderOf(a); Directory.CreateDirectory(folder);
            // Bản mới nằm yên trên đĩa trước, sau đó mới cất bản cũ.
            string to = Path.Combine(folder, file), stage = Path.Combine(folder, "~" + a.key + ".new");
            Txt.Write(stage, text);
            string cur = a.file == null ? null : Path.Combine(folder, a.file);
            foreach (string f in Files(folder).Where(f => Family(f, a.fam) || f == cur).Union(cur != null && File.Exists(cur) ? new[] { cur } : new string[0]))
            {
                bool touched = a.file == Path.GetFileName(f) && a.sha != null && Txt.Sha(Txt.Read(f)) != a.sha;
                Archive(a, f, touched ? " (sửa tay)" : "");
            }
            File.Move(stage, to);
            Commit(a, v, file, text, h);
        }

        // ---------- Kiểm tra ----------
        public void CheckLocal()
        {
            lock (Gate)
            {
                if (!S.setup) return;
                bool ch = false, admin = IsAdmin;
                foreach (AI a in S.ais.Where(x => x.file != null))
                {
                    string p = Path.Combine(a.folder, a.file), prob = null; bool ed = false;
                    if (!File.Exists(p)) prob = "Không thấy file " + a.file + " trong thư mục.";
                    else
                    {
                        string t; try { t = Txt.Read(p); } catch (IOException) { continue; }
                        string sh = Txt.Sha(t);
                        ed = sh != a.sha;
                        if (ed && File.Exists(BaseFile(a)))
                        {
                            Edit e = Diff.Compare(Txt.Read(BaseFile(a)), t);
                            if (e.Same) ed = false;
                            else if (!a.edited || a.editAdd != e.Added || a.editRem != e.Removed)
                            { a.editAdd = e.Added; a.editRem = e.Removed; a.editKind = e.Small ? "nho" : "lon"; a.editVer = Ver.Parse(a.ver).Next(e.Small).ToString(); ch = true; }
                        }
                    }
                    if (a.edited != ed || a.problem != prob) { a.edited = ed; a.problem = prob; ch = true; }
                }
                if (admin && S.watch && CheckDownloads()) ch = true;
                if (admin && S.watch && CheckFolder()) ch = true;
                if (ch) Save();
            }
        }

        // Admin bỏ file mới vào thư mục AI: số cao hơn thì thành bản đang dùng, thư mục con mới thì thành AI mới, bản cũ hơn được cất vào Old.
        // Chỉ xét file đã nằm yên qua hai lượt kiểm tra, để không đọc nhầm file đang chép dở.
        readonly Dictionary<string, string> still = new Dictionary<string, string>();
        static string Mark(string f) { var i = new FileInfo(f); return "#" + f + "|" + i.Length + "|" + i.LastWriteTimeUtc.Ticks; }
        bool Ready(string f)
        {
            string m, now; try { now = Mark(f); if (new FileInfo(f).Length == 0) return false; bool same = still.TryGetValue(f, out m) && m == now; still[f] = now; if (!same) return false; using (File.Open(f, FileMode.Open, FileAccess.Read, FileShare.Read)) { } return true; } catch (Exception) { return false; }
        }
        static IEnumerable<string> Texts(string d) { try { return Directory.GetFiles(d).Where(f => Regex.IsMatch(f, @"\.(txt|md)$", RegexOptions.IgnoreCase)).ToList(); } catch (Exception) { return new List<string>(); } }
        bool CheckFolder()
        {
            if (string.IsNullOrEmpty(S.root) || !Directory.Exists(S.root)) return false; bool ch = false; List<AI> own = S.ais.Where(x => x.file != null && x.folder != null).ToList();
            if (S.baseRoot != S.root) { S.baseRoot = S.root; S.seen.RemoveAll(x => x.StartsWith("#")); foreach (AI a in own) S.seen.AddRange(Texts(a.folder).Where(f => !Family(f, a.fam)).Select(Mark)); ch = true; }
            foreach (AI a in own)
            {
                List<string> l = Files(a.folder).Concat(SameDir(a.folder, S.root) ? new List<string>() : Files(S.root)).Where(f => Family(f, a.fam) && f != Path.Combine(a.folder, a.file) && !S.seen.Contains(Mark(f))).ToList();
                if (l.Count > 0 && l.All(Ready))
                {
                    string f = Newest(l); NameInfo n = Names.Parse(f); ch = true;
                    try
                    {
                        if (n.V.CompareTo(Ver.Parse(a.ver)) > 0)
                        {
                            string raw = Txt.Read(f), inner = Names.InnerVersion(raw), t = Names.Stamp(raw, n.Raw, n.V), from = a.ver; if (inner != null && inner != n.Raw) t = Names.Stamp(t, inner, n.V);
                            string name = n.Raw == n.V.ToString() && t == raw ? Path.GetFileName(f) : Names.Build(a.prefix, n.V, n.Desc, n.Ext); Edit e = File.Exists(BaseFile(a)) ? Diff.Compare(Names.Stamp(Txt.Read(BaseFile(a)), a.ver, n.V), t) : null;
                            Install(a, n.V, name, t, new Hist { note = Names.Note(n.Desc), date = Now(), src = "folder", add = e == null ? 0 : e.Added, rem = e == null ? 0 : e.Removed, kind = e == null ? null : e.Small ? "nho" : "lon" });
                            string twin = Path.Combine(a.folder, Old, name); if (File.Exists(twin) && Txt.Read(twin) == t) File.Delete(twin);   // bản vừa nhận không cần thêm một bản sao trong Old
                            Told(a, from, "từ thư mục AI");
                        }
                        foreach (string o in l.Where(x => File.Exists(x) && x != Path.Combine(a.folder, a.file)))
                        {
                            NameInfo i = Names.Parse(o); if (i.V.CompareTo(Ver.Parse(a.ver)) < 0 && a.history.All(h => h.ver != i.Raw)) { a.history.Add(new Hist { ver = i.Raw, file = Path.GetFileName(o), note = Names.Note(i.Desc), date = Iso(o), src = "folder", local = true }); a.history = Sorted(a.history); }
                            Archive(a, o, ""); if (o != f) Log(false, "{0}: đã cất v{1} vào Old", a.title, i.Raw);
                        }
                    }
                    catch (Exception x) { S.seen.AddRange(l.Where(File.Exists).Select(Mark)); Log(true, "{0}: không cài được v{1}. {2}", a.title, n.V, x.Message); }
                }
                if (!SameDir(a.folder, S.root)) foreach (string f in Texts(a.folder).Where(f => f != Path.Combine(a.folder, a.file) && !Family(f, a.fam) && !Path.GetFileName(f).StartsWith("~") && !S.seen.Contains(Mark(f))).Where(Ready).ToList())
                { S.seen.Add(Mark(f)); ch = true; Tell("ai", a.key, M("Chưa nhận {0}", Path.GetFileName(f)), M("Tên file cần khớp với AI này, ví dụ {0}", a.prefix + "-v" + Ver.Parse(a.ver).Next(false) + ".txt")); }
            }
            foreach (Group g in Scan(S.root))
            {
                NameInfo n = Names.Loose(g.Main); if (S.ais.Any(x => x.key == g.Key || x.fam == n.Key || (x.folder != null && !SameDir(g.Folder, S.root) && SameDir(x.folder, g.Folder))) || S.seen.Contains(Mark(g.Main)) || !Ready(g.Main)) continue; ch = true;
                try { Adopt(g); AI a = S.ais.First(x => x.key == g.Key); S.seen.AddRange(Texts(a.folder).Select(Mark)); Log(false, "{0}: thêm v{1} {2}", a.title, a.ver, "từ thư mục AI"); Tell("ai", a.key, M("Đã thêm AI mới: {0}", a.title), string.IsNullOrEmpty(S.source) ? M("File mới đã nằm trong thư mục.") : M("Mở mục AI rồi bấm Đăng tất cả để mọi người nhận được.")); }
                catch (Exception x) { S.seen.Add(Mark(g.Main)); Log(true, "Lỗi khi kiểm tra: {0}", x.Message); }
            }
            return ch;
        }

        bool CheckDownloads()
        {
            if (string.IsNullOrEmpty(S.downloads) || !Directory.Exists(S.downloads)) return false;
            bool ch = false; var fresh = new Dictionary<string, List<string>>();
            foreach (string f in Files(S.downloads))
            {
                var i = new FileInfo(f); string id = i.Name + "|" + i.Length + "|" + i.LastWriteTimeUtc.Ticks;
                if (S.seen.Contains(id) || (DateTime.UtcNow - i.LastWriteTimeUtc).TotalSeconds < 2 || i.Length == 0) continue;
                S.seen.Add(id); ch = true;
                string k = Names.Parse(f).Key; if (!fresh.ContainsKey(k)) fresh[k] = new List<string>(); fresh[k].Add(f);
            }
            if (S.seen.Count > 2000) S.seen.RemoveRange(0, S.seen.Count - 2000);
            foreach (var kv in fresh)
            {
                string f = Newest(kv.Value); NameInfo n = Names.Parse(f); AI a = ByFamily(n.Key);
                if (a == null) { if (n.Num.Length > 0 || n.Key.StartsWith("ai-")) Log(false, "Thấy {0} trong Downloads nhưng chưa thuộc AI nào. Bấm Nạp file nếu muốn thêm.", Path.GetFileName(f)); continue; }
                Ver cur = Ver.Parse(a.ver);
                if (cur != null && n.V.CompareTo(cur) <= 0)
                {
                    if (n.V.CompareTo(cur) < 0) Log(false, "{0}: bỏ qua v{1} trong Downloads vì đang dùng v{2}", a.title, n.Raw, a.ver);
                    continue;
                }
                try
                {
                    string t = Txt.Read(f), inner = Names.InnerVersion(t);
                    t = Names.Stamp(t, n.Raw, n.V); if (inner != null && inner != n.Raw) t = Names.Stamp(t, inner, n.V);
                    Edit e = cur != null && File.Exists(BaseFile(a)) ? Diff.Compare(Names.Stamp(Txt.Read(BaseFile(a)), a.ver, n.V), t) : null;
                    string from = a.ver;
                    Install(a, n.V, Names.Build(a.prefix, n.V, n.Desc, n.Ext), t, new Hist { note = Names.Note(n.Desc), date = Now(), src = "downloads", add = e == null ? 0 : e.Added, rem = e == null ? 0 : e.Removed, kind = e == null ? null : e.Small ? "nho" : "lon" });
                    Told(a, from, "từ Downloads");
                }
                catch (Exception x) { Log(true, "{0}: không cài được v{1}. {2}", a.title, n.V, x.Message); }
            }
            return ch;
        }

        void Told(AI a, string from, string src)
        {
            if (from == null) Log(false, "{0}: thêm v{1} {2}", a.title, a.ver, src); else Log(false, "{0}: v{1} lên v{2} {3}", a.title, from, a.ver, src);
            Tell("ai", a.key, M("{0} đã lên v{1}", a.title, a.ver), S.gemini != "" ? M("Chép nội dung mới rồi dán vào Gemini Skills.") : M("File mới đã nằm trong thư mục."));
        }

        byte[] Get(string url, ref string tag, out bool same)
        {
            same = false;
            var q = (HttpWebRequest)WebRequest.Create(url);
            q.UserAgent = "Edulab"; q.Timeout = 20000; q.ReadWriteTimeout = 20000;
            if (!string.IsNullOrEmpty(tag)) q.Headers["If-None-Match"] = tag;
            try
            {
                using (var r = (HttpWebResponse)q.GetResponse()) using (var s = r.GetResponseStream()) using (var m = new MemoryStream())
                {
                    s.CopyTo(m); tag = r.Headers["ETag"];
                    return m.ToArray();
                }
            }
            catch (WebException e)
            {
                var r = e.Response as HttpWebResponse;
                if (r != null && r.StatusCode == HttpStatusCode.NotModified) { same = true; return null; }
                if (r != null && r.StatusCode == HttpStatusCode.NotFound) return null;
                throw new UserError("Không kết nối được máy chủ cập nhật. App sẽ tự thử lại.");
            }
        }

        public void CheckRemote()
        {
            string src; lock (Gate) { if (!S.setup || Checking || S.source.Length == 0) return; Checking = true; src = S.source; Rev++; }
            try
            {
                Vault v = Vault.Parse(src); string b = RawBase + "/" + v.Owner + "/" + v.Repo + "/HEAD/data/"; bool same;
                if (cached == null) etag = null;
                byte[] d = Get(b + "index.bin", ref etag, out same);
                if (!same && d == null) cached = new RemoteIndex();
                else if (!same) cached = js.Deserialize<RemoteIndex>(v.Open("index", d));
                foreach (RemoteAI r in cached.ais.Where(x => x.versions.Count > 0))
                {
                    RemoteVer last = r.versions[r.versions.Count - 1]; Ver lv = Ver.Parse(last.v); bool auto, take;
                    NameInfo n = Names.Parse(last.file);
                    if (lv == null || n == null || n.Key != r.key) continue;
                    lock (Gate)
                    {
                        AI a = ByFamily(r.key); Ver cur = a == null ? null : Ver.Parse(a.ver); Ver lr = a == null ? null : Ver.Parse(a.lastRemote);
                        take = lr != null ? lv.CompareTo(lr) > 0 : cur == null || lv.CompareTo(cur) > 0 || (lv.CompareTo(cur) == 0 && a.sha != last.sha);
                        if (!take) { if (a.lastRemote != last.v || a.pubSha != last.sha) { a.lastRemote = last.v; a.pubSha = last.sha; Merge(a, r); Save(); } continue; }
                        auto = S.auto;
                        if (!auto)
                        {
                            a = Ensure(n, r.title);
                            if (a.pending == null || a.pending.ver != last.v)
                            {
                                a.pending = new Pending { ver = last.v, blob = last.blob, file = last.file, note = last.note, date = last.date, kind = last.kind, add = last.add, rem = last.rem };
                                Log(false, "{0}: có bản mới v{1}", a.title, last.v); Tell("ai", a.key, M("{0} có bản v{1}", a.title, last.v), M("{0}", last.note ?? "")); Save();
                            }
                            continue;
                        }
                    }
                    Pull(v, b, r, last, n);
                }
                CheckTemplate(v, b); CheckBoard(v, b); CheckMuseum(v, b); CheckApp(v, b);
                bool bad = false; try { FlushOutbox(); CheckInbox(); } catch (UserError) { bad = true; } if (InboxBad != bad) lock (Gate) { InboxBad = bad; Rev++; }   // hộp góp ý hỏng thì phần còn lại vẫn cập nhật
                lock (Gate) { RemoteState = ""; RemoteBad = false; }
            }
            catch (Exception e)
            {
                UserError ue = e as UserError;
                lock (Gate) { RemoteState = ue != null || e is InvalidDataException ? e.Message : "Lỗi khi nhận bản cập nhật: {0}"; RemoteArgs = ue != null ? ue.A : new object[] { e.Message }; RemoteBad = true; etag = null; cached = null; tag2 = null; tcache = null; tag5 = null; tag6 = null; rel = null; }
            }
            finally { lock (Gate) { Checking = false; LastCheck = Now(); Rev++; } }
        }

        void Merge(AI a, RemoteAI r)
        {
            foreach (RemoteVer x in r.versions)
            {
                Hist h = a.history.FirstOrDefault(y => y.ver == x.v);
                if (h == null) a.history.Add(new Hist { ver = x.v, file = x.file, note = x.note, date = x.date, src = "github", kind = x.kind, add = x.add, rem = x.rem, words = x.words });
                else { if (!string.IsNullOrEmpty(x.note)) h.note = x.note; h.kind = x.kind; h.add = x.add; h.rem = x.rem; }
            }
            a.history = Sorted(a.history);
        }

        void Pull(Vault v, string b, RemoteAI r, RemoteVer last, NameInfo n)
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(last.blob ?? "", "^[0-9a-f]{24}$")) throw new UserError("Bản cập nhật không hợp lệ.");
            bool x; string nt = null, t; byte[] raw = Get(b + last.blob + ".bin", ref nt, out x);
            if (raw == null) throw new UserError("Bản mới chưa sẵn sàng, app sẽ thử lại."); t = v.Open(last.blob, raw);
            if (Txt.Sha(t) != last.sha) throw new UserError("File tải về không khớp mã kiểm tra, app sẽ tải lại.");
            lock (Gate)
            {
                AI a = Ensure(n, r.title); string from = a.ver;
                Install(a, Ver.Parse(last.v), Names.Build(a.prefix, Ver.Parse(last.v), n.Desc, n.Ext), t, new Hist { note = last.note, date = last.date, src = "github", kind = last.kind, add = last.add, rem = last.rem });
                Merge(a, r); a.lastRemote = last.v; a.pubSha = last.sha; Told(a, from, "tự động"); Save();
            }
        }

        public void InstallPending(string key)
        {
            string src; Pending p; lock (Gate) { p = Find(key).pending; src = S.source; }
            if (p == null) throw new UserError("Không còn bản nào đang chờ.");
            Vault v = Vault.Parse(src); RemoteAI r = cached == null ? null : cached.ais.FirstOrDefault(x => x.key == Find(key).fam);
            if (v == null || r == null) throw new UserError("Hãy bấm Kiểm tra ngay rồi thử lại.");
            RemoteVer last = r.versions[r.versions.Count - 1];
            Pull(v, RawBase + "/" + v.Owner + "/" + v.Repo + "/HEAD/data/", r, last, Names.Parse(last.file));
        }

        // ---------- Nạp file thủ công, sửa tay, quay lại bản cũ ----------
        public object Import(string key, string name, string text, bool dry, string size)
        {
            lock (Gate)
            {
                NeedAdmin(); if (!S.setup) throw new UserError("Hãy hoàn tất phần thiết lập trước.");
                if (string.IsNullOrEmpty(text) || text.Trim().Length == 0) throw new UserError("File này không có nội dung.");
                NameInfo n = Names.Parse(name); AI a = null;
                if (!string.IsNullOrEmpty(key)) a = Find(key);
                else if (n != null) a = ByFamily(n.Key);
                if (a == null && n == null) throw new UserError("Tên file chưa có số phiên bản. Hãy bấm Nạp file ở đúng dòng AI cần cập nhật.");
                Ver now; Edit e = null; string kind = null, t = text;
                if (a == null || a.ver == null) { now = n != null ? n.V : new Ver(1, 0, 0); if (n != null) t = Names.Stamp(t, n.Raw, now); }
                else
                {
                    string inner = Names.InnerVersion(t);
                    if (n != null) t = Names.Stamp(t, n.Raw, Ver.Parse(a.ver)); if (inner != null) t = Names.Stamp(t, inner, Ver.Parse(a.ver));
                    e = Diff.Compare(File.Exists(BaseFile(a)) ? Txt.Read(BaseFile(a)) : "", t);
                    if (e.Same) throw new UserError("Nội dung giống hệt v{0} đang dùng.", a.ver);
                    kind = size == "nho" || size == "lon" ? size : e.Small ? "nho" : "lon";
                    now = Ver.Parse(a.ver).Next(kind == "nho"); t = Names.Stamp(t, a.ver, now);
                }
                string ttl = a != null ? a.title : Names.Title(n.Num, n.Key);
                if (!dry)
                {
                    if (a == null) a = Ensure(n);
                    string from = a.ver, desc = n != null ? n.Desc : "";
                    Install(a, now, Names.Build(a.prefix, now, desc, n != null ? n.Ext : "txt"), t, new Hist { note = desc.Length > 0 ? Names.Note(desc) : "Nạp từ " + Path.GetFileName(name), date = Now(), src = "file", kind = kind, add = e == null ? 0 : e.Added, rem = e == null ? 0 : e.Removed });
                    Told(a, from, "từ file bạn nạp"); Save();
                }
                return new { title = ttl, from = a == null || !dry ? null : a.ver, ver = now.ToString(), kind = kind, add = e == null ? 0 : e.Added, rem = e == null ? 0 : e.Removed,
                    small = e == null || a.ver == null ? null : Ver.Parse(a.ver).Next(true).ToString(), big = e == null || a.ver == null ? null : Ver.Parse(a.ver).Next(false).ToString() };
            }
        }

        public void SaveEdit(string key, string size)
        {
            lock (Gate)
            {
                NeedAdmin();
                AI a = Find(key); string p = Path.Combine(a.folder, a.file), t = Txt.Read(p), bas = Txt.Read(BaseFile(a));
                Edit e = Diff.Compare(bas, t); if (e.Same) throw new UserError("File không có thay đổi nào.");
                bool small = size == "nho" || (size != "lon" && e.Small); Ver now = Ver.Parse(a.ver).Next(small); string from = a.ver;
                Txt.Write(p, bas);   // trả bản cũ về nguyên trạng để cất, rồi lưu bản sửa thành số mới
                NameInfo n = Names.Loose(a.file);
                try { Install(a, now, Names.Build(a.prefix, now, "sửa tay", n.Ext), Names.Stamp(t, from, now), new Hist { note = "Sửa tay trong thư mục", date = Now(), src = "edit", kind = small ? "nho" : "lon", add = e.Added, rem = e.Removed }); }
                catch (Exception) { if (File.Exists(p)) Txt.Write(p, t); throw; }
                Told(a, from, "từ bản sửa tay"); Save();
            }
        }

        string TextOf(AI a, string ver)
        {
            if (ver == a.ver) { string c = Path.Combine(a.folder, a.file); return Txt.Read(File.Exists(c) ? c : BaseFile(a)); }
            string f = Files(Path.Combine(a.folder, Old)).Concat(Directory.Exists(Path.Combine(a.folder, Old)) ? Directory.GetFiles(Path.Combine(a.folder, Old)).Where(x => Names.Parse(x) == null) : new string[0])
                .Where(x => { NameInfo n = Names.Loose(x); return n.Key == a.fam && (n.Raw == ver || (n.Raw.Length == 0 && ver == "1.0") || a.history.Any(h => h.ver == ver && h.file == Path.GetFileName(x))) && !x.Contains("(sửa tay)"); })
                .OrderBy(x => a.history.Any(h => h.ver == ver && h.file == Path.GetFileName(x)) ? 0 : 1).FirstOrDefault();
            return f == null ? null : Txt.Read(f);
        }
        public void Rollback(string key, string ver)
        {
            lock (Gate)
            {
                NeedAdmin();
                AI a = Find(key); string t = TextOf(a, ver); Hist h = a.history.FirstOrDefault(x => x.ver == ver);
                if (t == null || h == null) throw new UserError("Không còn file của v{0} trong thư mục {1}.", ver, Old);
                NameInfo n = Names.Loose(h.file); string from = a.ver; Ver v = Ver.Parse(ver);
                a.history.Remove(h); h.src = "back";
                Install(a, v, Names.Build(a.prefix, v, n.Desc, n.Ext), Names.Stamp(t, ver, v), h);
                Log(false, "{0}: quay lại v{1} (trước đó v{2})", a.title, ver, from); Save();
            }
        }
        public void Restore(string key)
        {
            lock (Gate) { AI a = Find(key); if (!File.Exists(BaseFile(a))) throw new UserError("App không còn bản lưu của file này."); string p = Path.Combine(a.folder, a.file); if (File.Exists(p)) Archive(a, p, " (sửa tay)"); Txt.Write(Path.Combine(a.folder, a.file), Txt.Read(BaseFile(a))); a.problem = null; Log(false, "{0}: khôi phục file v{1}", a.title, a.ver); Save(); }
        }
        // Bản cũ không còn trên máy thì lấy từ kho chung, tải một lần rồi giữ lại.
        string OldText(string fam, string ver)
        {
            RemoteIndex x = cached; Vault v = Vault.Parse(S.source); if (x == null || v == null) return null;
            RemoteAI r = x.ais.FirstOrDefault(y => y.key == fam); RemoteVer w = r == null ? null : r.versions.FirstOrDefault(y => y.v == ver); if (w == null || !Regex.IsMatch(w.blob ?? "", "^[0-9a-f]{24}$")) return null;
            string f = Path.Combine(CacheDir, "v-" + w.blob + ".txt"); if (File.Exists(f)) { string c = Txt.Read(f); if (Txt.Sha(c) == w.sha) return c; }
            string e = null; bool same; byte[] raw = Get(RawBase + "/" + v.Owner + "/" + v.Repo + "/HEAD/data/" + w.blob + ".bin", ref e, out same); if (raw == null) return null;
            string t = v.Open(w.blob, raw); if (Txt.Sha(t) != w.sha) return null; Directory.CreateDirectory(CacheDir); Txt.Write(f, t); return t;
        }
        // So một phiên bản với bản liền trước nó còn đọc được: có thêm gì, bỏ gì.
        public object Changes(string key, string ver)
        {
            AI a; List<string> hs; string fam, now = null, old = null, from = null, to = "v" + ver;
            lock (Gate)
            {
                a = Find(key); fam = a.fam; hs = a.history.Select(h => h.ver).ToList();
                if (ver == "edit") { from = "v" + a.ver; to = "bản bạn đang sửa"; old = Txt.Read(BaseFile(a)); now = Txt.Read(Path.Combine(a.folder, a.file)); } else now = TextOf(a, ver);
            }
            if (ver != "edit")
            {
                int i = hs.IndexOf(ver); if (i < 0 || (now == null && (now = OldText(fam, ver)) == null)) throw new UserError("Chưa lấy được nội dung của v{0}.", ver);
                while (--i >= 0 && old == null) { from = hs[i]; lock (Gate) old = TextOf(a, from); if (old == null) old = OldText(fam, from); }
                if (old == null) return new { first = true, from = "", to = to, add = 0, rem = 0, hunks = new object[0] };
                old = Names.Stamp(old, from, Ver.Parse(ver)); now = Names.Stamp(now, ver, Ver.Parse(ver)); from = "v" + from;
            }
            Edit d = Diff.Compare(old, now); return new { first = false, from = from, to = to, add = d.Added, rem = d.Removed, hunks = d.Hunks.Take(400).Select(h => (object)new { line = h.Line, del = h.Del, add = h.Add }).ToArray() };
        }

        // ---------- Liên kết Gemini ----------
        // Một đường dẫn Gemini Skills dùng chung cho mọi AI, mỗi người tự dán của mình.
        public void GeminiSave(string url)
        {
            url = (url ?? "").Trim(); Uri u; if (url.Length == 0) { lock (Gate) { S.gemini = ""; Save(); } return; }
            if (!url.Contains("://")) url = "https://" + url;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u) || (u.Scheme != "https" && u.Scheme != "http")) throw new UserError("Đường dẫn chưa đúng. Hãy sao chép nguyên địa chỉ trên thanh trình duyệt, bắt đầu bằng https://");
            lock (Gate) { S.gemini = u.AbsoluteUri; Save(); }
        }
        public string Copied(string key) { lock (Gate) { AI a = Find(key); string t = Current(key); if (t.Length > 0) { a.gver = a.ver; Save(); } return t; } }
        // Bản cũ lưu đường dẫn theo từng AI: lấy đường dẫn đầu tiên làm đường dẫn chung.
        public void MoveLinks() { lock (Gate) { if (S.ais.All(a => a.links.Count == 0)) return; foreach (AI a in S.ais.Where(x => x.links.Count > 0)) { if (S.gemini == "") S.gemini = a.links[0].url ?? ""; if (a.gver == null) a.gver = a.links[0].ver; a.links.Clear(); } Save(); } }
        public string Current(string key) { lock (Gate) { AI a = Find(key); return a.ver == null ? "" : TextOf(a, a.ver); } }
        // Xuất một bản sao ra thư mục tải về, giữ đúng tên và số phiên bản.
        public string Export(string key, string ext)
        {
            lock (Gate)
            {
                AI a = Find(key); if (a.ver == null) throw new UserError("AI này chưa có nội dung."); string d = Directory.Exists(S.downloads) ? S.downloads : dir, b = Path.Combine(d, Path.GetFileNameWithoutExtension(a.file)), x = ext == "md" ? ".md" : ".txt", f = b + x, t = TextOf(a, a.ver);
                for (int i = 1; File.Exists(f) && Txt.Read(f) != t; i++) f = b + " (" + i + ")" + x; Txt.Write(f, t); return f;
            }
        }
        public string CurrentPath(string key) { lock (Gate) { AI a = Find(key); return a.file == null ? FolderOf(a) : Path.Combine(a.folder, a.file); } }
    }
}
