// AI Cá Nhân: trang riêng của từng người, chỉ nằm trên máy này. Mỗi trang là một file JSON kèm các phiên bản đã lưu.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Edulab
{
    public class PVer { public string v, date, note, kind, text; public int add, rem, words; }
    public class Page { public string id, title = "", type = "ai", icon = "file", text = "", created, updated, trashed, url, urlVer; public bool pin; public List<string> tags = new List<string>(); public List<PVer> versions = new List<PVer>(); }
    public class PageInfo { public string id, title, type, icon, updated, trashed, ver, url, urlVer; public bool pin, changed; public int words, count; public List<string> tags; }

    public partial class Engine
    {
        readonly Dictionary<string, Page> pages = new Dictionary<string, Page>();
        public List<PageInfo> Pages = new List<PageInfo>();
        string MineDir { get { return Path.Combine(dir, "mine"); } }
        string PageFile(string id) { return Path.Combine(MineDir, id + ".json"); }

        public void LoadPages()
        {
            Directory.CreateDirectory(MineDir);
            foreach (string f in Directory.GetFiles(MineDir, "*.json"))
            {
                Page p = null; foreach (string x in new[] { f, f + ".bak" }) { try { if (File.Exists(x)) { p = js.Deserialize<Page>(Txt.Read(x)); if (p != null && p.id == Path.GetFileNameWithoutExtension(f)) break; p = null; } } catch (Exception) { } }
                if (p == null) continue; p.tags = p.tags ?? new List<string>(); p.versions = p.versions ?? new List<PVer>(); p.text = p.text ?? "";
                DateTime t; if (p.trashed != null && DateTime.TryParse(p.trashed, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out t) && (DateTime.UtcNow - t).TotalDays > 30) { File.Delete(f); if (File.Exists(f + ".bak")) File.Delete(f + ".bak"); continue; }
                pages[p.id] = p;
            }
            Index();
        }
        void Index()
        {
            Pages = pages.Values.OrderByDescending(p => p.pin).ThenByDescending(p => p.updated).Select(p => { PVer l = p.versions.LastOrDefault(); return new PageInfo { id = p.id, title = p.title, type = p.type, icon = p.icon, updated = p.updated, trashed = p.trashed, pin = p.pin, tags = p.tags, url = p.url, urlVer = p.urlVer, ver = l == null ? null : l.v, count = p.versions.Count, changed = l != null && l.text != p.text, words = Diff.Count(p.text) }; }).ToList(); Rev++;
        }
        void Keep(Page p) { string f = PageFile(p.id); if (File.Exists(f)) File.Copy(f, f + ".bak", true); Txt.Write(f, js.Serialize(p)); pages[p.id] = p; Index(); }
        Page P(string id) { Page p; if (id == null || !pages.TryGetValue(id, out p)) throw new UserError("Không tìm thấy trang này."); return p; }
        static string Clip(string s, int n) { s = Regex.Replace(s ?? "", "[\\r\\n\\t]+", " ").Trim(); return s.Length > n ? s.Substring(0, n).Trim() : s; }

        public object PageGet(string id) { lock (Gate) { Page p = P(id); return new { page = new { p.id, p.title, p.type, p.icon, p.text, p.tags, p.pin, p.updated, p.url, p.urlVer }, versions = p.versions.Select(v => new { v.v, v.date, v.note, v.kind, v.add, v.rem, v.words }).ToList() }; } }
        // Tên file có số phiên bản thì bản đầu tiên lấy đúng số đó.
        public string PageNew(string title, string text, string type, string file, string fromAi)
        {
            lock (Gate)
            {
                var p = new Page { id = Txt.NewId(), created = Now(), updated = Now(), type = type == "draft" || type == "temp" ? type : "ai", icon = type == "draft" ? "pen" : type == "temp" ? "time" : "cmd" }; string v = null;
                if (!string.IsNullOrEmpty(fromAi)) { AI a = Find(fromAi); text = TextOf(a, a.ver); title = a.title; v = "1.0"; }
                if (!string.IsNullOrEmpty(file)) { NameInfo n = Names.Loose(file); title = Names.Title(n.Num, n.Key); v = n.Raw.Length > 0 ? n.V.ToString() : "1.0"; }
                p.title = Clip(title, 120); p.text = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
                if (v != null) p.versions.Add(new PVer { v = v, date = Now(), note = "", text = p.text, words = Diff.Count(p.text) });
                Keep(p); return p.id;
            }
        }
        public string PageSave(string id, Dictionary<string, object> q)
        {
            lock (Gate)
            {
                Page p = P(id); object o; bool body = false;
                if (q.TryGetValue("text", out o) && o != null) { string t = o.ToString(); if (t != p.text) { p.text = t; body = true; } }
                if (q.TryGetValue("title", out o) && o != null) { string t = Clip(o.ToString(), 120); if (t != p.title) { p.title = t; body = true; } }
                if (q.TryGetValue("type", out o) && o != null && Regex.IsMatch(o.ToString(), "^(ai|draft|temp)$")) p.type = o.ToString();
                if (q.TryGetValue("icon", out o) && o != null && Regex.IsMatch(o.ToString(), "^[a-z]{1,8}$")) p.icon = o.ToString();
                if (q.TryGetValue("pin", out o) && o is bool) p.pin = (bool)o;
                if (q.TryGetValue("tags", out o) && o is System.Collections.IEnumerable && !(o is string)) p.tags = ((System.Collections.IEnumerable)o).Cast<object>().Select(x => Clip(x.ToString(), 30)).Where(x => x.Length > 0).Distinct().Take(8).ToList();
                if (body) p.updated = Now(); Keep(p); return p.updated;
            }
        }
        public object PageVersion(string id, bool dry, string size, string note)
        {
            lock (Gate)
            {
                Page p = P(id); PVer l = p.versions.LastOrDefault(); if (p.text.Trim().Length == 0) throw new UserError("Trang này chưa có nội dung.");
                if (l == null) { if (!dry) { p.versions.Add(new PVer { v = "1.0", date = Now(), note = Clip(note, 140), text = p.text, words = Diff.Count(p.text) }); Keep(p); } return new { ver = "1.0" }; }
                Edit e = Diff.Compare(l.text, p.text); if (e.Same && l.text == p.text) throw new UserError("Chưa có gì thay đổi so với v{0}.", l.v);
                bool small = size == "nho" || (size != "lon" && e.Small); Ver a = Ver.Parse(l.v), n = a.Next(small);
                if (!dry) { p.versions.Add(new PVer { v = n.ToString(), date = Now(), note = Clip(note, 140), kind = small ? "nho" : "lon", add = e.Added, rem = e.Removed, text = p.text, words = Diff.Count(p.text) }); if (p.versions.Count > 200) p.versions.RemoveAt(0); Keep(p); }
                return new { ver = n.ToString(), from = l.v, kind = small ? "nho" : "lon", add = e.Added, rem = e.Removed, small = a.Next(true).ToString(), big = a.Next(false).ToString() };
            }
        }
        public object PageChanges(string id, string ver)
        {
            lock (Gate)
            {
                Page p = P(id); string old, now, from, to; int i = p.versions.FindIndex(x => x.v == ver);
                if (ver == "edit") { PVer l = p.versions.Last(); old = l.text; now = p.text; from = "v" + l.v; to = "bản bạn đang sửa"; }
                else { if (i < 1) throw new UserError("Không có bản nào trước v{0} trên máy để so sánh.", ver); old = p.versions[i - 1].text; now = p.versions[i].text; from = "v" + p.versions[i - 1].v; to = "v" + ver; }
                Edit e = Diff.Compare(old, now); return new { from = from, to = to, add = e.Added, rem = e.Removed, hunks = e.Hunks.Take(200).Select(h => new { line = h.Line, del = h.Del, add = h.Add }).ToList() };
            }
        }
        // Khôi phục bản cũ: nội dung đang viết dở mà chưa lưu thành phiên bản thì được giữ lại trước.
        public void PageRestore(string id, string ver)
        {
            lock (Gate)
            {
                Page p = P(id); PVer v = p.versions.FirstOrDefault(x => x.v == ver); if (v == null) throw new UserError("Không tìm thấy trang này."); PVer l = p.versions.Last();
                if (l.text != p.text && p.text.Trim().Length > 0 && p.versions.All(x => x.text != p.text)) { Edit e = Diff.Compare(l.text, p.text); p.versions.Add(new PVer { v = Ver.Parse(l.v).Next(e.Small).ToString(), date = Now(), note = "Tự lưu trước khi khôi phục", kind = e.Small ? "nho" : "lon", add = e.Added, rem = e.Removed, text = p.text, words = Diff.Count(p.text) }); }
                p.text = v.text; p.updated = Now(); Keep(p);
            }
        }
        public void PageTrash(string id, bool on) { lock (Gate) { Page p = P(id); p.trashed = on ? Now() : null; p.pin = p.pin && !on; Keep(p); } }
        public void PageDelete(string id) { lock (Gate) { Page p = P(id); if (p.trashed == null) throw new UserError("Hãy đưa trang vào thùng rác trước."); pages.Remove(id); foreach (string f in new[] { PageFile(id), PageFile(id) + ".bak" }) if (File.Exists(f)) File.Delete(f); Index(); } }
        public string PageCopy(string id, string suffix) { lock (Gate) { Page p = P(id); var n = js.Deserialize<Page>(js.Serialize(p)); n.id = Txt.NewId(); n.title = Clip(p.title + " " + suffix, 120); n.created = n.updated = Now(); n.pin = false; n.url = n.urlVer = null; Keep(n); return n.id; } }
        public string PageText(string id) { lock (Gate) return P(id).text; }
        public string PageExport(string id, string ext)
        {
            lock (Gate)
            {
                Page p = P(id); string d = Directory.Exists(S.downloads) ? S.downloads : dir, v = p.versions.Count > 0 ? "-v" + p.versions.Last().v : "", b = Names.Slug(p.title); if (b.Length == 0) b = "trang"; if (b.Length > 80) b = b.Substring(0, 80);
                // Thêm tiền tố để tính năng bắt file AI trong thư mục tải về không nhận nhầm.
                string f = Path.Combine(d, "ca-nhan-" + b + v + (ext == "md" ? ".md" : ".txt")); for (int i = 2; File.Exists(f); i++) f = Path.Combine(d, "ca-nhan-" + b + v + " (" + i + ")" + (ext == "md" ? ".md" : ".txt")); Txt.Write(f, p.text); return f;
            }
        }
        public void PageLink(string id, string url)
        {
            lock (Gate)
            {
                Page p = P(id); url = (url ?? "").Trim(); if (url.Length == 0) { p.url = p.urlVer = null; Keep(p); return; } Uri u; if (!url.Contains("://")) url = "https://" + url;
                if (!Uri.TryCreate(url, UriKind.Absolute, out u) || (u.Scheme != "https" && u.Scheme != "http")) throw new UserError("Đường dẫn chưa đúng. Hãy sao chép nguyên địa chỉ trên thanh trình duyệt, bắt đầu bằng https://"); p.url = u.AbsoluteUri; Keep(p);
            }
        }
    }
}
