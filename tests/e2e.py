"""Chạy app thật (chế độ --headless) với kho GitHub giả lập, đi hết các luồng chính."""
import atexit, base64, http.server, json, socket, os, re, shutil, subprocess, sys, tempfile, threading, time, urllib.request, urllib.error, functools
R = os.path.dirname(os.path.dirname(os.path.abspath(__file__))); T = tempfile.mkdtemp(); keep = "--keep" in sys.argv
j = lambda *a: os.path.join(*a); W = lambda p, s: (os.makedirs(os.path.dirname(p), exist_ok=True), open(p, "w", encoding="utf-8", newline="").write(s)); RD = lambda p: open(p, encoding="utf-8", newline="").read()
import importlib.util as iu0; sp0 = iu0.spec_from_file_location("p0", j(R, "tools/publish.py")); m0 = iu0.module_from_spec(sp0); sp0.loader.exec_module(m0)
n = 0; procs = []; atexit.register(lambda: [q.kill() for q in procs])
with socket.socket() as _s, socket.socket() as _u, socket.socket() as _w: [x.bind(("127.0.0.1", 0)) for x in (_s, _u, _w)]; PORT, P2, P3 = [x.getsockname()[1] for x in (_s, _u, _w)]
def ok(c, m):
    global n
    if not c:
        print("FAIL", m); print(open(j(T, "app.log")).read()[-800:]); print([j(d, f) for d, _, fs in os.walk(j(T, "Tên Việt")) for f in fs][:40]); sys.exit(1)
    n += 1; print("ok  ", m)
root, dl = j(T, "Tên Việt", "AI Trained"), j(T, "Tên Việt"); D = j(root, "01 AI Agent")
body = "# ROLE\nThese instructions are version {v}.\nTheo hướng dẫn v{v}. Ví dụ v3.1 và 13.15 không đổi.\n" + "\n".join(f"Rule {i}: keep the scene number {i} exactly as the script says, with no change." for i in range(400)) + "\n"
W(j(D, "01-ai-agent-v3.15-rà-lỗi-kịch-bản.txt"), body.format(v="3.15")); W(j(D, "01-ai-agent-v3.14-biến-thể.txt"), body.format(v="3.14"))
W(j(root, "02 AI Generate", "02-ai-generate-v2.16-biến-thể-đạo-cụ (1).txt"), body.format(v="2.16")); W(j(root, "03 AI Edit Prompt", "03-ai-fix-v1.7-an-toàn.txt"), "fix\n" * 50); W(j(root, "02 AI Generate", "02-ai-generate-GRACE-SOLO-v2.3.1-x.txt"), "nhánh"); os.utime(j(root, "02 AI Generate", "02-ai-generate-GRACE-SOLO-v2.3.1-x.txt"), (1.7e9, 1.7e9)); W(j(root, "04 AI Summary & Analyzing", "04-ai-summary.txt"), "tóm tắt"); W(j(root, "ghi chú.txt"), "x")
# kho GitHub giả
repo = j(T, "www", "Sabole023", "kho", "HEAD"); os.makedirs(j(repo, "tools")); shutil.copy(j(R, "tools/publish.py"), j(repo, "tools"))
box = j(T, "gopy"); os.makedirs(box); subprocess.run("git init -q -b main && git config user.email t@t && git config user.name t && git config commit.gpgsign false && git commit -q --allow-empty -m x", shell=True, check=True, cwd=box)
g = lambda *a: subprocess.run(["git", "-C", repo, *a], check=True, capture_output=True); g("init", "-q", "-b", "main"); g("config", "user.email", "t@t"); g("config", "user.name", "t"); g("config", "commit.gpgsign", "false")
pub = lambda *a, **k: subprocess.run([sys.executable, j(repo, "tools/publish.py"), *a], capture_output=True, text=True, env={**os.environ, **k})
link = pub("--newkey", "Sabole023/kho").stdout.strip(); ok(re.match(r"https://github.com/Sabole023/kho#[\w-]{43}$", link), "tạo link có khóa")
def gi(*a, inp=None, **e): return subprocess.run(["git", "-C", repo, *a], check=True, capture_output=True, input=inp, env={**os.environ, **e}).stdout
class H(http.server.SimpleHTTPRequestHandler):
    """Phục vụ file thô và một phần GitHub API vừa đủ cho việc đăng, chạy trên git thật."""
    conflict = 0
    def log_message(s, *a): pass
    def out(s, code, o): b = o if isinstance(o, bytes) else json.dumps(o).encode(); s.send_response(code); s.send_header("Content-Length", str(len(b))); s.end_headers(); s.wfile.write(b)
    def do_GET(s): return s.api(None) if s.path.startswith("/api/") else super().do_GET()
    def do_POST(s): s.api(json.loads(s.rfile.read(int(s.headers["Content-Length"]))))
    do_PATCH = do_POST
    def api(s, b):
        tk = s.headers["Authorization"]; R1 = s.path.split("/")[4]; p = "/" + "/".join(s.path.split("/")[5:]) if s.path.count("/") > 4 else ""; gi = lambda *a, inp=None, **e: subprocess.run(["git", "-C", repo if R1 == "kho" else box, *a], check=True, capture_output=True, input=inp, env={**os.environ, **e}).stdout
        if b is not None and not tk.endswith("_dung") and R1 == "kho": return s.out(403, {})
        if tk.endswith("_sai"): return s.out(401, {})
        if p == "": return s.out(200, {"default_branch": "main", "permissions": {"push": tk.endswith(("_dung", "_chidoc")) if R1 == "kho" else tk.endswith(("_dung", "_gopy"))}})
        if p.startswith("/git/ref/heads/"): return s.out(200, {"object": {"sha": gi("rev-parse", "HEAD").decode().strip()}})
        if p.startswith("/git/trees/"): return s.out(200, {"sha": gi("rev-parse", "HEAD^{tree}").decode().strip(), "tree": [{"path": x} for x in gi("ls-tree", "-r", "--name-only", "HEAD").decode().split("\n") if x]})
        if p.startswith("/git/commits/"): return s.out(200, {"tree": {"sha": gi("rev-parse", p[13:] + "^{tree}").decode().strip()}})
        if p.startswith("/contents/"):
            f, _, ref = p[10:].partition("?ref="); ref = ref or "HEAD"
            try: return s.out(200, gi("show", ref + ":" + f))
            except subprocess.CalledProcessError: return s.out(404, {})
        if p == "/git/blobs": return s.out(201, {"sha": gi("hash-object", "-w", "--stdin", inp=base64.b64decode(b["content"])).decode().strip()})
        if p == "/git/trees":
            ix = {"GIT_INDEX_FILE": j(T, "ix")}; gi("read-tree", b["base_tree"], **ix)
            gi("update-index", "--index-info", inp="".join(f"{'0' if t['sha'] is None else t['mode']} {t['sha'] or '0' * 40}\t{t['path']}\n" for t in b["tree"]).encode(), **ix); return s.out(201, {"sha": gi("write-tree", **ix).decode().strip()})
        if p == "/git/commits": return s.out(201, {"sha": gi("commit-tree", b["tree"], "-p", b["parents"][0], "-m", b["message"]).decode().strip()})
        if p.startswith("/git/refs/heads/"):
            if H.conflict: H.conflict -= 1; gi("commit", "--allow-empty", "-q", "-m", "người khác")
            if gi("merge-base", "HEAD", b["sha"]).decode().strip() != gi("rev-parse", "HEAD").decode().strip(): return s.out(422, {})
            gi("reset", "-q", "--hard", b["sha"]); return s.out(200, {})
srvh = http.server.ThreadingHTTPServer(("127.0.0.1", 0), functools.partial(H, directory=j(T, "www"))); threading.Thread(target=srvh.serve_forever, daemon=True).start()
exe = [j(R, "dist/Edulab.exe")] if os.name == "nt" else ["mono", "--debug", j(R, "dist/Edulab.exe")]
def start(data="data", port=None, more=(), wait=True, exe=exe):
    if not more: open(j(T, data + ".exe"), "wb").write(b"MZ"); more = ["--exe", j(T, data + ".exe")]
    p = subprocess.Popen(exe + ["--headless", "--data", j(T, data), "--port", str(port or PORT), "--token", "t", "--raw", f"http://127.0.0.1:{srvh.server_port}", *more], stdout=open(j(T, "app.log"), "a"), stderr=subprocess.STDOUT); procs.append(p)
    if not wait: return p
    for _ in range(80):
        try: api("state", port=port); return p
        except OSError: time.sleep(.25)
    ok(False, "app khởi động")
def api(op, tok="t", port=None, **q):
    r = urllib.request.Request(f"http://127.0.0.1:{port or PORT}/api/" + op, json.dumps(q).encode(), {"X-Key": tok})
    try: return json.load(urllib.request.urlopen(r, timeout=30))
    except urllib.error.HTTPError as e: return {"code": e.code, **(json.loads(e.read() or b"{}"))}
def until(f, m, s=25, port=None):
    for _ in range(s * 4):
        x = api("state", port=port)
        if f(x): ok(True, m); return x
        time.sleep(.25)
    print(json.dumps(x, ensure_ascii=False)[:3000]); ok(False, m)
A = lambda s, k="01-ai-agent": next(x for x in s["ais"] if x["key"] == k)
p = start()
ok(api("state", tok="sai")["code"] == 403, "từ chối lệnh không có mã phiên")
pv = api("scan", root=root); ok("ais" in pv, "quét thư mục: " + str(pv)[:300]); pv = pv["ais"]; ok([(x["raw"], x["ver"]) for x in pv] == [("3.15", "4.5"), ("2.16", "3.6"), ("1.7", "1.7"), ("1.0", "1.0")], "xem trước: 3.15 thành 4.5, 2.16 thành 3.6, 1.7 giữ nguyên, file chưa có số là 1.0")
api("enter", hide=True); base = dict(root=root, downloads=dl, auto=True, watch=True, startup=False)
ok(api("settings", **base, source="https://github.com/a/b")["error"].startswith("Link GitHub"), "báo lỗi khi link thiếu khóa")
api("settings", **base, source=""); s = api("state"); a = A(s); t = RD(j(D, a["file"]))
ok(a["file"] == "01-ai-agent-v4.5-rà-lỗi-kịch-bản.txt" and t == body.format(v="4.5"), "đổi số trong tên và trong nội dung, không đụng số khác")
ok(sorted(os.listdir(j(D, "Old"))) == ["01-ai-agent-v3.14-biến-thể.txt", "01-ai-agent-v3.15-rà-lỗi-kịch-bản.txt"] and os.path.exists(j(root, "ghi chú.txt")), "bản cũ vào Old, file khác không bị động")
ok(A(s, "02-ai-generate")["folder"].endswith("02 AI Generate"), "nhận đúng thư mục con của từng AI")
ok(sorted(os.listdir(j(root, "02 AI Generate"))) == ["02-ai-generate-GRACE-SOLO-v2.3.1-x.txt", "02-ai-generate-v3.6-biến-thể-đạo-cụ.txt", "Old"] and os.listdir(j(root, "04 AI Summary & Analyzing")) == ["04-ai-summary.txt"], "nhánh GRACE-SOLO và file chưa có số được để yên")
# liên kết Gemini
ok("Đường dẫn" in api("gemini-save", url="javascript:alert(1)")["error"] and "Chưa có" in api("gemini-open")["error"], "chặn đường dẫn không phải web")
api("gemini-save", url="gemini.google.com/gems/view"); ok(api("state")["gemini"] == "https://gemini.google.com/gems/view" and api("gemini-open").get("ok"), "một đường dẫn Gemini Skills cho mọi AI"); api("copy", key="01-ai-agent"); import hashlib; sl = RD(j(T, "data", "shell.log")); ok("open https://gemini.google.com/gems/view" in sl and "copy " + hashlib.sha256(t.encode()).hexdigest() in sl, "mở đúng trang, chép đúng nội dung")
ok(A(api("state"))["gver"] == "4.5" and not A(api("state"), "02-ai-generate")["gver"], "ghi nhớ AI nào đã chép sang Gemini")
# sửa tay ít -> thêm một chấm
W(j(D, a["file"]), t.replace("number 7 exactly", "number 7 always")); s = until(lambda s: A(s)["edited"], "phát hiện file bị sửa tay"); ok(A(s)["editVer"] == "4.5.1", "sửa ít thành 4.5.1")
ok(api("changes", key="01-ai-agent", ver="edit")["add"] == 1, "xem được thay đổi đang sửa"); api("save-edit", key="01-ai-agent"); a = A(api("state")); ok(a["ver"] == "4.5.1" and "version 4.5.1." in RD(j(D, a["file"])) and RD(j(D, "Old", "01-ai-agent-v4.5-rà-lỗi-kịch-bản.txt")) == t, "lưu 4.5.1, bản 4.5 gốc còn nguyên")
# nạp file sửa nhiều
big = t + "\n".join(f"New rule {i} about colour and light in every scene." for i in range(60)); d = api("import", name="01-ai-agent-v4.5-thêm.txt", text=big, dry=True); ok((d["ver"], d["kind"], d["small"]) == ("4.6", "lon", "4.5.2"), "nạp file sửa nhiều đề xuất 4.6")
# Downloads
W(j(dl, "01-ai-agent-v3.16-theo-mùa (1).txt"), big.replace("4.5", "3.16")); s = until(lambda s: A(s)["ver"] == "4.6", "tự bắt v3.16 trong Downloads và cài thành 4.6"); ok("version 4.6." in RD(j(D, A(s)["file"])) and A(s)["gver"] == "4.5", "bản mới chuyển sang cần chép lại")
W(j(dl, "01-ai-agent-v2.9-cũ.txt"), "cũ"); until(lambda s: any("bỏ qua" in x["text"] and "2.9" in x["a"] for x in s["log"]), "bỏ qua file cũ hơn trong Downloads")
# GitHub
W(j(T, "w", "01-ai-agent-v4.6-theo-mùa.txt"), RD(j(D, A(api("state"))["file"]))); r = pub("--file", j(T, "w", "01-ai-agent-v4.6-theo-mùa.txt"), "--no-push", EDULAB_LINK=link); ok("v4.6" in r.stdout, "phát hành lần đầu lên kho: " + r.stderr[-200:])
W(j(T, "w", "01-ai-agent-v4.7-mùa-hè.txt"), big.replace("version 4.5", "version 4.7").replace("v4.5", "v4.7") + "\n" + "\n".join(f"Summer rule {i}: bright light and light clothes for all." for i in range(50))); r = pub("--file", j(T, "w", "01-ai-agent-v4.7-mùa-hè.txt"), "--note", "Thêm quy tắc mùa hè", "--no-push", EDULAB_LINK=link); ok("v4.7 (sửa nhiều" in r.stdout, "script tự chọn 4.7: " + r.stdout[:80] + r.stderr[-200:])
raw = b"".join(open(j(repo, "data", f), "rb").read() for f in os.listdir(j(repo, "data"))); ok(b"ROLE" not in raw and b"ai-agent" not in raw, "trên kho không đọc được nội dung hay tên file")
bad = link[:-3] + ("AAA" if link[-3:] != "AAA" else "BBB"); api("settings", **base, source=bad); until(lambda s: s["remoteBad"] and "Khóa" in s["remote"], "báo rõ khi link sai khóa")
api("settings", **base, source=link); s = until(lambda s: A(s)["ver"] == "4.7", "tự tải v4.7 từ GitHub"); ok(not s["admin"] and all("Chỉ admin" in x["error"] for x in (api("rollback", key="01-ai-agent", ver="4.5"), api("import", key="01-ai-agent", name="a.txt", text="x"), api("request-status", id="x", status="approved"), api("publish-ai"), api("template-publish", dir=root))), "người dùng thường chỉ xem, không sửa hay đăng được"); ok(A(s)["history"][-1]["note"] == "Thêm quy tắc mùa hè" and "version 4.7." in RD(j(D, A(s)["file"])), "file đúng nội dung, có mô tả thay đổi"); ok("notify 01 Ai " not in RD(j(T, "data", "shell.log")) and "notify 01 AI Agent đã lên v4.7" in RD(j(T, "data", "shell.log")), "gửi thông báo")
# tắt tự động
api("settings", **{**base, "auto": False}, source=link); f = RD(j(T, "w", "01-ai-agent-v4.7-mùa-hè.txt")); W(j(T, "w", "01-ai-agent-v4.7-chỉnh-nhẹ.txt"), f.replace("Summer rule 3:", "Summer rule three:")); r = pub("--file", j(T, "w", "01-ai-agent-v4.7-chỉnh-nhẹ.txt"), "--no-push", EDULAB_LINK=link); ok("v4.7.1 (sửa ít" in r.stdout, "script tự chọn 4.7.1 khi sửa ít")
api("check"); s = until(lambda s: A(s)["pending"], "tắt tự động: chỉ báo, chưa cài"); ok(A(s)["ver"] == "4.7", "file vẫn là 4.7"); ok(api("install", key="01-ai-agent").get("ok"), "bấm cập nhật"); ok(A(api("state"))["ver"] == "4.7.1", "lên 4.7.1")
# quay lại, mất file, khởi động lại
api("prefs", autoPub=False); ok(api("admin", code="github_pat_dung").get("ok"), "thành admin bằng khóa GitHub"); ok(api("rollback", key="01-ai-agent", ver="3.14").get("ok") and A(api("state"))["ver"] == "4.4" and "version 4.4." in RD(j(D, A(api("state"))["file"])), "dùng lại bản tên cũ 3.14 thành 4.4"); ok(api("rollback", key="01-ai-agent", ver="4.5").get("ok"), "quay lại 4.5"); ok(RD(j(D, A(api("state"))["file"])) == t, "đúng nội dung 4.5"); api("settings", **base, source=link); time.sleep(6); ok(A(api("state"))["ver"] == "4.5", "không tự nhảy lại bản vừa bỏ")
os.remove(j(D, A(api("state"))["file"])); until(lambda s: A(s)["problem"], "báo khi file bị xóa"); api("restore", key="01-ai-agent"); until(lambda s: not A(s)["problem"], "khôi phục file")
p.terminate(); p.wait(); q_ = json.load(open(j(T, "data", "state.json"), encoding="utf-8")); q_["gemini"] = ""; q_["ais"][0]["links"] = [{"id": "x", "name": "cũ", "url": "https://gemini.google.com/gems/edit/cu", "ver": "4.5"}]; json.dump(q_, open(j(T, "data", "state.json"), "w", encoding="utf-8")); p = start(); s = api("state"); ok(s["gemini"] == "https://gemini.google.com/gems/edit/cu" and not A(s)["links"], "đường dẫn lưu từ bản cũ được chuyển thành đường dẫn chung"); ok(A(s)["ver"] == "4.5" and s["gemini"] and s["setup"], "mở lại app vẫn giữ mọi thứ")
r = pub("--file", j(T, "w", "01-ai-agent-v4.7-chỉnh-nhẹ.txt"), "--size", "lon", "--no-push", EDULAB_LINK=link); ok("giống hệt" in r.stderr, "script không phát hành bản không đổi")
# đăng AI từ app
api("admin-leave"); ok("chưa có quyền ghi" in api("admin", code="github_pat_chidoc")["error"] and "hết hạn" in api("admin", code="github_pat_sai")["error"] and "chưa có mã" in api("admin", code="EDU-AAAAA-AAAAA-AAAAA-AAAAA")["error"] and not api("state")["admin"], "từ chối khóa sai, khóa chỉ đọc và mã bịa")
# mã admin tạo bằng script: có quyền admin trước, nối GitHub sau
code0 = pub("--admincode", "--no-push", EDULAB_LINK=link).stdout.strip(); ok(re.match(r"EDU(-[A-Z2-9]{5}){4}$", code0) and code0[4:].encode() not in open(j(repo, "data/config.bin"), "rb").read(), "script tạo mã admin")
ok("không đúng" in api("admin", code="EDU-AAAAA-AAAAA-AAAAA-AAAAA")["error"] and api("admin", code=code0).get("ok"), "nhập mã admin"); s = api("state"); ok(s["admin"] and not s["publisher"] and code0[4:].replace("-", "").encode() not in open(j(T, "data", "admin.bin"), "rb").read(), "có quyền admin khi chưa có khóa đăng, mã lưu dạng mã hóa"); ok("khóa đăng" in api("publish-ai")["error"], "chưa nối GitHub thì chưa đăng được")
packd = j(T, "đưa bạn bè"); os.makedirs(packd); pub("--pack", j(R, "dist/Edulab.exe"), "--out", packd, EDULAB_LINK=link); exe3 = exe[:-1] + [j(packd, "Edulab.exe")]; p3 = start("data3", P3, exe=exe3); s = api("state", port=P3)
ok(not s["setup"] and s["linked"] and not s["admin"] and s["link"] is None and "Sabole023" not in json.dumps(s) and "github.com" not in json.dumps(s), "chỉ với file exe: đã sẵn link, giao diện không nhận link hay tên GitHub")
api("settings", port=P3, root=j(T, "máy ba", "AI"), tdir="", auto=True, startup=False); until(lambda s: any(a["ver"] for a in s["ais"]), "người mới bấm Bắt đầu là nhận được AI", port=P3)
ok("Chỉ admin" in api("open-token", port=P3, to="main")["error"] and api("admin", port=P3, code=code0).get("ok") and not api("state", port=P3)["publisher"], "máy ba nhập cùng mã")
api("prefs", autoPub=False); ok(api("admin", code="github_pat_dung").get("ok") and b"_dung" not in open(j(T, "data", "publisher.bin"), "rb").read(), "nhận quyền admin, khóa lưu ở dạng mã hóa")
api("check", port=P3); until(lambda s: s["publisher"], "admin chính nối GitHub một lần, máy ba tự nhận quyền đăng", port=P3)
code = api("admin-code")["code"]; ok(api("state")["publisher"], "máy đổi mã vẫn giữ quyền"); api("check", port=P3); until(lambda s: not s["admin"] and not s["publisher"], "máy dùng mã cũ mất quyền", port=P3); ok(not api("admin", port=P3, code="github_pat_dung").get("error") and api("state", port=P3)["publisher"], "dán khóa GitHub trước"); ok(api("admin", port=P3, code=code).get("ok") and api("state", port=P3)["publisher"], "rồi nhập mã sau vẫn đăng được"); api("admin-leave", port=P3); ok("không đúng" in api("admin", port=P3, code=code0)["error"], "đổi mã thì mã cũ hết hiệu lực"); p3.terminate(); ok("Hãy đổi mã trong Cài đặt" in pub("--admincode", "--no-push", EDULAB_LINK=link).stderr, "script không ghi đè mã đang gắn khóa đăng"); ok(re.match(r"EDU(-[A-Z2-9]{5}){4}$", code), "tạo mã admin")
H.conflict = 1; r = api("publish-ai"); s = api("state"); ok(r.get("n") == 3 and A(s, "02-ai-generate")["lastRemote"] == "3.6" and H.conflict == 0, "đăng các AI chưa có trên GitHub, tự làm lại khi có người đăng cùng lúc: " + str(r))
ok("02  ai-generate  v3.6" in pub("--list", EDULAB_LINK=link).stdout, "script đọc được bản do app đăng")
# template
tp = j(T, "Tên Việt", "Template"); src = j(T, "goc", "Mẫu dự án"); BIN = bytes(range(256)) * 400
W(j(src, "Kịch bản", "mẫu 01.txt"), "một"); W(j(src, "đọc trước.md"), "hai"); W(j(src, "Old", "bỏ qua.txt"), "x"); W(j(src, "~$tạm.docx"), "x"); [W(j(src, "Kịch bản", f"cảnh {i}.txt"), f"cảnh {i}") for i in range(30)]; open(j(src, "ảnh.png"), "wb").write(BIN); os.makedirs(j(src, "Video", "Generated", "Gud")); W(j(src, "Source", "Hạn chế tóc nâu.txt"), ""); W(j(src, "Thông tin chung.txt"), "Kịch bản mới #EE\r\n\r\n*Tóm tắt:")
x = api("template-scan", dir=src); ok(len(x["added"]) == 40 and x["ver"] == "1.0", "quét folder template, bỏ Old và file tạm")
ok(api("template-publish", dir=src, note="Bản đầu").get("ok"), "đăng template"); s = api("state"); ok(s["template"]["ver"] == "1.0" and open(j(tp, "ảnh.png"), "rb").read() == BIN and not os.path.exists(j(tp, "Old")) and os.path.isdir(j(tp, "Video", "Generated", "Gud")) and os.path.getsize(j(tp, "Source", "Hạn chế tóc nâu.txt")) == 0, "máy người đăng có đủ template")
ok("giống hệt" in api("template-publish", dir=src)["error"], "không đăng lại folder không đổi")
raw = b"".join(open(j(d, f), "rb").read() for d, _, fs in os.walk(j(repo, "data")) for f in fs); ok(b"PNG" not in raw and BIN[:64] not in raw and "cảnh".encode() not in raw, "template trên kho cũng được mã hóa")
# máy của người khác, chỉ có app và link
p2 = start("data2", P2); r2 = j(T, "máy hai", "AI"); api("settings", port=P2, root=r2, downloads=dl, auto=True, watch=False, startup=False, source=link)
s = until(lambda s: s["template"] and len([a for a in s["ais"] if a["ver"]]) == 4, "người mới nhận đủ 4 AI và template", port=P2); t2 = j(T, "máy hai", "Template")
ok(not s["publisher"] and open(j(t2, "ảnh.png"), "rb").read() == BIN and RD(j(t2, "Kịch bản", "mẫu 01.txt")) == "một" and os.path.isdir(j(r2, "02 AI Generate")) and os.path.isdir(j(t2, "Video", "Generated", "Gud")), "đúng nội dung, đúng tên thư mục")
W(j(t2, "đọc trước.md"), "người nhận tự sửa"); W(j(src, "đọc trước.md"), "hai, đã sửa"); os.remove(j(src, "Kịch bản", "cảnh 5.txt")); x = api("template-scan", dir=src); ok((x["ver"], x["changed"], x["removed"]) == ("1.0.1", ["đọc trước.md"], ["Kịch bản/cảnh 5.txt"]), "sửa ít: template 1.0.1")
pj = j(T, "Dự án"); os.makedirs(pj); ok(api("project-create", port=P2, name="EE722 Thiệp", dest=pj).get("ok") and os.path.isdir(j(pj, "EE722 Thiệp", "Video", "Generated", "Gud")) and RD(j(pj, "EE722 Thiệp", "Thông tin chung.txt")) == "Kịch bản mới #EE722\r\n\r\n*Tóm tắt:" and "Đã có" in api("project-create", port=P2, name="EE722 Thiệp", dest=pj)["error"], "tạo dự án mới từ template, đủ thư mục trống, tự điền mã kịch bản")
nb = len(os.listdir(j(repo, "data", "t"))); api("template-publish", dir=src, note="Sửa hướng dẫn"); api("check", port=P2); until(lambda s: s["template"]["ver"] == "1.0.1", "máy kia tự nhận bản mới", port=P2)
ok(RD(j(t2, "đọc trước.md")) == "hai, đã sửa" and RD(j(t2, "Old", "v1.0", "đọc trước.md")) == "người nhận tự sửa" and not os.path.exists(j(t2, "Kịch bản", "cảnh 5.txt")) and os.path.exists(j(t2, "Old", "v1.0", "Kịch bản", "cảnh 5.txt")), "bản người nhận tự sửa được giữ trong Old, file đã bỏ cũng vào Old")
ok(len(os.listdir(j(repo, "data", "t"))) == nb - 1, "chỉ tải lên file thay đổi, dọn file không còn dùng")
W(j(src, "thêm.txt"), "mới"); r = pub("--template", src, "--note", "từ script", "--no-push", EDULAB_LINK=link); ok("template v1.0.2" in r.stdout, "script cũng đăng được template: " + r.stdout + r.stderr[-300:]); api("check"); until(lambda s: s["template"]["ver"] == "1.0.2", "app nhận bản do script đăng")
# vai trò và mã admin trên máy thứ hai
ok("không đúng" in api("admin", port=P2, code="EDU-AAAAA-AAAAA-AAAAA-AAAAA")["error"], "mã admin sai bị từ chối"); ok(api("admin", port=P2, code=code.lower().replace("-", " ")).get("ok") and api("state", port=P2)["admin"], "mã admin đúng thì thành admin"); api("admin-leave", port=P2)
# góp ý: người dùng gửi, admin duyệt
ok("khác kho chính" in api("inbox", repo="Sabole023/kho", token="github_pat_gopy")["error"] and "ghi được cả vào kho chính" in api("inbox", repo="Sabole023/gopy", token="github_pat_dung")["error"], "không cho phát khóa mở được kho chính")
def attach(name, data, port):
    import urllib.parse; return json.load(urllib.request.urlopen(urllib.request.Request(f"http://127.0.0.1:{port}/api/attach?" + urllib.parse.quote(name, safe=""), data, {"X-Key": "t"})))
f0 = attach("sớm.txt", b"gui som", P2); r = api("post", port=P2, title="Gửi khi chưa có hộp nhận", text="", by="Minh", ais=["ai-agent"], tags=[], files=[f0]); s = api("state", port=P2); ok(r.get("sent") is False and s["requests"][0]["wait"] and not s["inbox"], "chưa mở hộp nhận vẫn gửi được, góp ý chờ trên máy")
q = [x for x in procs if "data2" in " ".join(map(str, x.args))][-1]; q.terminate(); q.wait(); p2 = start("data2", P2); ok(api("state", port=P2)["requests"][0]["wait"], "khởi động lại vẫn còn góp ý đang chờ")
ok(api("inbox", repo="Sabole023/gopy", token="github_pat_gopy").get("ok"), "mở hộp nhận"); api("check", port=P2); until(lambda s: s["inbox"] and not s["requests"][0]["wait"], "hộp nhận mở thì góp ý tự gửi", port=P2)
api("check"); s = until(lambda s: s["requests"], "admin nhận được góp ý gửi sớm"); ok(s["requests"][0]["by"] == "Minh" and not s["requests"][0]["wait"] and urllib.request.urlopen(urllib.request.Request(f"http://127.0.0.1:{PORT}/api/file?{s['requests'][0]['id']}/0", headers={"X-Key": "t"})).read() == b"gui som", "đủ nội dung và file")
f1, f2 = attach("Prompt của tôi/cảnh 1.txt", "prompt riêng".encode(), P2), attach("ảnh mẫu.png", BIN, P2)
ok("tiêu đề" in api("post", port=P2, title=" ", text="", ais=[], files=[])["error"], "bài phải có tiêu đề")
ai_before = {f: RD(j(d, f)) for d, _, fs in os.walk(j(root, "01 AI Agent")) for f in fs}; r = api("post", port=P2, title="Thêm góc máy cận mặt", text="khi hai người nói chuyện", by="Lan", ais=["ai-agent", "ai-fix"], tags=["camera", "talk"], files=[f1, f2]); ok(r.get("sent"), "người dùng gửi góp ý kèm file: " + str(r))
gone = b"".join(gi("cat-file", "blob", x.split()[2].decode()) for x in subprocess.run(["git", "-C", box, "ls-tree", "-r", "HEAD"], capture_output=True).stdout.split(b"\n") if x) if False else subprocess.run(["git", "-C", box, "grep", "-a", "-c", "Lan", "HEAD"], capture_output=True).stdout; ok(not gone, "góp ý cũng được mã hóa trên kho")
api("check"); s = until(lambda s: len(s["requests"]) == 2, "admin nhận được góp ý"); q1 = s["requests"][0]; ok(q1["by"] == "Lan" and q1["tags"] == ["camera", "talk"] and [f["name"] for f in q1["files"]] == ["Prompt của tôi/cảnh 1.txt", "ảnh mẫu.png"] and s["notes"][0]["title"] == "Có bài chờ duyệt" and not s["notes"][0]["read"], "đủ nội dung, chủ đề, file, có thông báo chưa xem")
d = urllib.request.urlopen(urllib.request.Request(f"http://127.0.0.1:{PORT}/api/file?{q1['id']}/1", headers={"X-Key": "t"})).read(); ok(d == BIN, "admin mở được ảnh đính kèm")
ok("Chỉ admin" in api("request-status", port=P2, id=q1["id"], status="added")["error"], "người gửi không tự duyệt được"); api("prefs", port=P2, autoPub=True); ok(api("state", port=P2)["autoPub"] is False and "Chỉ admin" in api("publish-ai", port=P2)["error"], "người dùng thường không có phần tự đăng")
api("request-status", id=q1["id"], status="approved"); s = api("state"); ok(s["board"]["upcoming"][0]["title"] == "Thêm góc máy cận mặt" and s["board"]["upcoming"][0]["ais"] == ["ai-agent", "ai-fix"] and s["board"]["upcoming"][0]["tags"] == ["camera", "talk"] and s["board"]["upcoming"][0]["by"] == "Lan", "duyệt thì bài lên Sắp tới, đủ tag và tên người đăng"); ok(ai_before == {f: RD(j(d, f)) for d, _, fs in os.walk(j(root, "01 AI Agent")) for f in fs}, "bài đăng không đụng tới file AI")
api("check", port=P2); s = until(lambda s: s["board"]["status"].get(q1["id"], {}).get("s") == "approved", "người gửi thấy đã duyệt", port=P2)
api("request-status", id=q1["id"], status="added"); ok(api("state")["board"]["upcoming"][0]["state"] == "done", "đánh dấu đã thêm, bài vẫn còn để xem lại"); api("check", port=P2); s = until(lambda s: s["notes"][0]["title"] == "Bài của bạn đã được thêm", "người gửi được báo khi đã thêm", port=P2)
api("read", port=P2); ok(all(x["read"] for x in api("state", port=P2)["notes"]), "đánh dấu đã xem hết")
cfg = json.loads(m0.Vault(link).open("config", open(j(repo, "data/config.bin"), "rb").read())); cfg["inbox"]["token"] = "x_sai"; open(j(repo, "data/config.bin"), "wb").write(m0.Vault(link).seal("config", json.dumps(cfg))); gi("commit", "-qam", "hỏng"); api("check", port=P2); s = until(lambda s: s["inboxBad"], "khóa hộp nhận hết hạn thì báo riêng", port=P2); ok(not s["remoteBad"], "AI và template vẫn cập nhật khi hộp nhận hỏng"); cfg["inbox"]["token"] = "github_pat_gopy"; open(j(repo, "data/config.bin"), "wb").write(m0.Vault(link).seal("config", json.dumps(cfg))); gi("commit", "-qam", "sửa")
early = next(x for x in api("state")["requests"] if x["by"] == "Minh"); api("request-status", id=early["id"], status="hidden"); ok(all(x.get("req") != early["id"] for x in api("state")["board"]["upcoming"]), "không duyệt thì bài không lên Sắp tới")
fa = attach("của admin.txt", b"admin", PORT); ok(api("post", title="Bài có file", text="", ais=[], tags=[], files=[fa]).get("sent") and any(x["title"] == "Bài có file" and x["files"] for x in api("state")["board"]["upcoming"]), "admin đăng kèm file thì lên thẳng"); af = next(x for x in api("state")["requests"] if x["title"] == "Bài có file")["id"]
ok(api("post", title="Quy tắc mùa hè", text="", by="Ken", ais=["ai-agent"], tags=["season"], files=[]).get("sent"), "admin đăng bài"); api("check", port=P2); s = until(lambda s: {"Quy tắc mùa hè", "Bài có file"} <= {x["title"] for x in s["board"]["upcoming"]} and s["notes"][0]["title"] == "Có bài mới ở Sắp tới", "mọi người thấy bài của admin và có thông báo", port=P2); ok(all(x["mine"] for x in s["requests"]), "người dùng chỉ nhận bài của mình và bài đã duyệt"); ok(urllib.request.urlopen(urllib.request.Request(f"http://127.0.0.1:{P2}/api/file?{af}/0", headers={"X-Key": "t"})).read() == b"admin", "xem được file của bài đã duyệt")
mid = next(x for x in api("state")["board"]["upcoming"] if x["title"] == "Bài có file"); api("request-status", id=af, status=""); api("check", port=P2); until(lambda s: all(x["title"] != "Bài có file" for x in s["board"]["upcoming"]), "trả về chờ duyệt thì rút khỏi Sắp tới", port=P2)
try: urllib.request.urlopen(urllib.request.Request(f"http://127.0.0.1:{P2}/api/file?{af}/0", headers={"X-Key": "t"})); ok(False, "chặn file của bài chưa duyệt")
except urllib.error.HTTPError as e_: ok(e_.code == 404, "chặn file của bài chưa duyệt")
api("prefs", lang="en", theme="dark"); s = api("state"); ok(s["lang"] == "en" and s["theme"] == "dark", "đổi ngôn ngữ và giao diện"); api("prefs", lang="vi", theme="light")
import importlib.util as iu; sp = iu.spec_from_file_location("p", j(R, "tools/publish.py")); m = iu.module_from_spec(sp); sp.loader.exec_module(m)
ok([m.vs(m.norm(*x)) for x in ((2, 10, 0), (3, 0, 1), (2, 9, 10), (3, 15, 0))] == ["3.0", "3.0.1", "3.0", "4.5"], "2.9 lên 3.0, 3.0.1, 2.9.9 lên 3.0")
# tự đăng lên GitHub
s = api("state"); a0 = A(s); loc = [x["key"] for x in s["ais"] if x["ver"] and not x["lastRemote"]]; cur = max(m.ver(a0["ver"]), m.ver(a0["lastRemote"])); nv = m.vs(m.norm(cur[0], cur[1] + 1, 0)); W(j(root, "05 Riêng", "05-ai-rieng-v1.0.txt"), "riêng tư")
api("prefs", autoPub=True); W(j(dl, f"01-ai-agent-v{nv}-tự đăng.txt"), body.format(v=nv) + "thêm\n" * 30)
s = until(lambda s: A(s)["ver"] == nv and A(s)["lastRemote"] == nv, "bản mới trong Downloads tự cài và tự lên GitHub"); ok(f"01  ai-agent  v{nv}" in pub("--list", EDULAB_LINK=link).stdout, "GitHub có bản tự đăng"); ok(s["notes"][0]["title"].endswith("đã lên GitHub"), "có thông báo đã tự đăng")
time.sleep(5); ok(all(not x["lastRemote"] for x in api("state")["ais"] if x["key"] in loc) and b"rieng" not in pub("--list", EDULAB_LINK=link).stdout.encode(), "AI chưa từng đăng thì không tự đưa lên")
# admin bỏ file mới thẳng vào thư mục AI
a0 = A(api("state")); D1 = a0["folder"]; c0 = m.ver(a0["ver"]); n1 = m.vs(m.norm(c0[0], c0[1] + 1, 0)); W(j(D1, f"01-ai-agent-v{n1}-bỏ vào thư mục.txt"), body.format(v=n1) + "tay\n" * 40); W(j(D1, "01-ai-agent-v0.3-rất cũ.txt"), "cũ xưa"); W(j(D1, "ghi chú của tôi.txt"), "x")
s = until(lambda s: A(s)["ver"] == n1 and A(s)["lastRemote"] == n1, "bỏ file vào thư mục AI thì tự nhận và tự đăng cho mọi người"); until(lambda s: any(x["title"] == "Chưa nhận {0}" and x["ta"] == ["ghi chú của tôi.txt"] for x in s["notes"]), "báo khi tên file không khớp"); time.sleep(9)
ok(sorted(f for f in os.listdir(D1) if f != "Old") == sorted([f"01-ai-agent-v{n1}-bỏ vào thư mục.txt", "ghi chú của tôi.txt"]) and os.path.exists(j(D1, "Old", "01-ai-agent-v0.3-rất cũ.txt")) and not os.path.exists(j(D1, "Old", f"01-ai-agent-v{n1}-bỏ vào thư mục.txt")) and sum(x["title"] == "Chưa nhận {0}" for x in api("state")["notes"]) == 1, "bản cũ vào Old, file lạ để yên và chỉ báo một lần")
n2 = m.vs(m.norm(c0[0], c0[1] + 2, 0)); W(j(root, f"01-ai-agent-v{n2}-để ngoài.txt"), body.format(v=n2) + "ngoài\n" * 50); until(lambda s: A(s)["ver"] == n2, "để file ở ngoài thư mục con vẫn nhận đúng AI"); ok(not os.path.exists(j(root, f"01-ai-agent-v{n2}-để ngoài.txt")) and os.path.exists(j(D1, f"01-ai-agent-v{n2}-để ngoài.txt")), "file được xếp về đúng thư mục")
W(j(root, "07 AI Mới", "07-ai-moi-v1.0-thử.txt"), "xin chào"); s = until(lambda s: any(x["title"] == "07 AI Mới" for x in s["ais"]), "thư mục con mới thành AI mới"); time.sleep(5); ok(next(x for x in api("state")["ais"] if x["title"] == "07 AI Mới")["lastRemote"] is None and any(x["title"] == "Đã thêm AI mới: {0}" for x in s["notes"]), "AI mới hoàn toàn chờ admin bấm đăng")
r = api("export", key="01-ai-agent", ext="md"); ok(r.get("ok") and RD(j(dl, f"01-ai-agent-v{n2}-để ngoài.md")) == RD(j(D1, f"01-ai-agent-v{n2}-để ngoài.txt")) and "reveal" in RD(j(T, "data", "shell.log")), "xuất prompt ra thư mục tải về"); time.sleep(5); ok(A(api("state"))["ver"] == n2 and os.path.exists(j(dl, f"01-ai-agent-v{n2}-để ngoài.md")), "bản xuất không bị nhận nhầm thành bản mới")
W(j(j(T, "máy hai", "AI"), "02 AI Generate", "02-ai-generate-v8.0-giả.txt"), "giả"); time.sleep(10); ok(next(x for x in api("state", port=P2)["ais"] if x["title"] == "02 AI Generate")["ver"] != "8.0", "người dùng thường bỏ file vào thư mục thì không đổi gì")
api("check", port=P2); until(lambda s: any(x["title"] == "01 AI Agent" and x["ver"] == n2 for x in s["ais"]), "máy hai nhận bản mới nhất", port=P2); r = next(x for x in api("state", port=P2)["ais"] if x["title"] == "01 AI Agent"); d_ = r["folder"]; shutil.rmtree(j(d_, "Old"), ignore_errors=True); c = api("changes", port=P2, key=r["key"], ver=r["ver"]); ok(c.get("add", 0) > 0 and c["from"].startswith("v") and any("ngoài" in y for h in c["hunks"] for y in h["add"]), "máy không còn bản cũ vẫn xem được bản mới thêm gì, bỏ gì: " + str(c)[:120]); ok(api("changes", key="02-ai-generate", ver=A(api("state"), "02-ai-generate")["history"][0]["ver"]).get("first"), "bản đầu tiên thì không có gì để so")
# bảo tàng
md = j(T, "mus"); os.makedirs(md); [open(j(md, f), "wb").write(x) for f, x in (("a.bin", BIN), ("b.webp", b"hinh"), ("t.webp", b"thumb"))]
W(j(md, "museum.json"), json.dumps({"tw": 1, "th": 1, "thumbs": "t.webp", "cover": "t.webp", "looks": [{"ch": "Leo", "name": ["Thường ngày", "Everyday", "日常"], "file": "a.bin"}, {"ch": "Leo", "name": ["Mưa"] * 3, "pic": {"file": "b.webp", "w": 3, "h": 4}}], "friends": [{"name": ["Tom"] * 3, "file": "b.webp", "small": {"file": "t.webp"}}], "scenes": []}))
r = pub("--museum", md, "--no-push", EDULAB_LINK=link); ok("2 trang phục" in r.stdout, "đăng bảo tàng: " + r.stdout + r.stderr[-300:]); ok(BIN not in gi("show", "HEAD:" + gi("ls-tree", "-r", "--name-only", "HEAD", "data/m").decode().split()[0]), "hình trên GitHub đã mã hóa")
api("check", port=P2); s = until(lambda s: s["museum"], "máy người dùng thấy bảo tàng", port=P2); vk = s["museum"]["k"]
def web(path, key="", host="localhost", port=P2):
    try:
        r = urllib.request.urlopen(urllib.request.Request(f"http://127.0.0.1:{port}{path}", headers={"X-Key": key, "Host": f"{host}:{port}"})); return r.status, r.read(), r.headers
    except urllib.error.HTTPError as e: return e.code, e.read(), e.headers
ix = json.loads(web("/m/index", vk)[1]); ok(web("/m/" + ix["looks"][0]["blob"], vk)[1] == BIN and web("/m/" + ix["looks"][1]["pic"]["blob"], vk)[1] == b"hinh" and os.path.exists(j(T, "data2", "museum", ix["looks"][0]["blob"] + ".bin")), "tải hình khi xem và giữ lại trên máy")
c, b, hd = web("/museum?k=" + vk); ok(c == 200 and b"class" in b and f"frame-ancestors http://127.0.0.1:{P2}" in hd["Content-Security-Policy"], "trang bảo tàng mở ở tên miền riêng")
ok([web("/m/index", "sai")[0], web("/museum?k=sai")[0], web("/api/state", vk, "127.0.0.1")[0], web("/api/state", "t", "localhost")[0], web("/m/index", vk, "evil.com")[0], web("/m/../state.json", vk)[0]] == [403, 403, 403, 403, 403, 404], "mã của bảo tàng không mở được phần làm việc")
# app tự cập nhật
def rel(v):
    os.makedirs(j(repo, "src"), exist_ok=True); W(j(repo, "src", "Update.cs"), f'const string AppVer = "{v}";'); x = b"MZ" + v.encode("utf-16-le") + os.urandom(3000); open(j(T, "new.exe"), "wb").write(x)
    r = pub("--app", j(T, "new.exe"), "--note", "thử", "--no-push", EDULAB_LINK=link); ok("Đã đăng app " + v in r.stdout, f"đăng app {v}: " + r.stdout + r.stderr[-300:]); return m0.pack(x, link)
fx = j(T, "Edu lab.exe"); open(fx, "wb").write(b"MZcu"); q = [x for x in procs if "data2" in " ".join(map(str, x.args))][-1]; q.terminate(); q.wait(); open(j(T, "data2", "window.open"), "w").close(); q = start("data2", P2, ["--exe", fx]); rel("0.4")
api("check", port=P2); time.sleep(3); ok(not api("state", port=P2)["appNew"], "không hạ xuống bản app cũ hơn"); x9 = rel("9.8"); api("check", port=P2); until(lambda s: s["appNew"] == "9.8", "thấy app mới", port=P2); time.sleep(5)
ok(open(fx, "rb").read() == b"MZcu" and q.poll() is None, "cửa sổ đang mở thì không tự thay"); api("app-update", port=P2); q.wait(20); ok(open(fx, "rb").read() == x9 and open(fx + ".old", "rb").read() == b"MZcu" and "restart" in RD(j(T, "data2", "shell.log")), "bấm khởi động lại thì thay đúng bản mới")
x9 = rel("9.9"); os.remove(j(T, "data2", "window.open")); q = start("data2", P2, ["--exe", fx], False); q.wait(40); ok(open(fx, "rb").read() == x9 and "restart --tray" in RD(j(T, "data2", "shell.log")), "cửa sổ đóng thì tự thay, không cần hỏi")
q = start("data2", P2, ["--exe", j(T, "khong", "co.exe")]); api("check", port=P2); until(lambda s: any("Chưa cập nhật được Edulab" in l["text"] for l in s["log"]) and not s["appNew"], "không thay được thì báo lý do và chạy tiếp", port=P2)
print(n, "kiểm tra đạt")
if keep: rel_ = [os.remove(j(repo, "data", "app.bin"))]; print("PORT", PORT, P2, link, repo, flush=True); time.sleep(3600)
p.terminate(); srvh.shutdown(); shutil.rmtree(T, ignore_errors=True)
