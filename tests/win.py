"""Chỉ chạy trên Windows: app thật tự thay bằng bản mới, và bảo tàng mở được trong Edge."""
import functools, glob, hashlib, http.server, json, os, re, shutil, subprocess, sys, tempfile, threading, time, urllib.request
R = os.path.dirname(os.path.dirname(os.path.abspath(__file__))); T = tempfile.mkdtemp(); j = os.path.join; sha = lambda p: hashlib.sha256(open(p, "rb").read()).hexdigest()
def ok(c, m):
    print("ok  " if c else "FAIL", m, flush=True)
    if not c: print(open(j(T, "d", "state.json"), encoding="utf-8").read()[:3000] if os.path.exists(j(T, "d", "state.json")) else ""); os._exit(1)
def until(f, s):
    e = time.time() + s
    while time.time() < e:
        try:
            if f(): return True
        except OSError: pass
        time.sleep(.5)
    return False
ps = lambda c: subprocess.run(["powershell", "-NoProfile", "-Command", c], capture_output=True, text=True).stdout.strip()
pids = lambda: sorted(int(x) for x in ps("(Get-Process Edulab -ErrorAction SilentlyContinue).Id").split())
def make(v):
    d = j(T, "s" + v); shutil.copytree(j(R, "src"), j(d, "src")); shutil.copy(j(R, "build.bat"), d); p = j(d, "src", "Update.cs"); t = open(p, encoding="utf-8").read(); open(p, "w", encoding="utf-8").write(re.sub(r'AppVer = "[\d.]+"', f'AppVer = "{v}"', t)); subprocess.run(["cmd", "/c", "build.bat"], cwd=d, check=True); return j(d, "dist", "Edulab.exe")
repo = j(T, "w", "Sabole023", "kho", "HEAD"); os.makedirs(repo); g = lambda *a: subprocess.run(["git", "-C", repo, *a], check=True, capture_output=True); g("init", "-q"); g("config", "user.email", "t@t"); g("config", "user.name", "t"); shutil.copytree(j(R, "tools"), j(repo, "tools"))
def pub(*a, link=""): r = subprocess.run([sys.executable, j(repo, "tools", "publish.py"), *a], capture_output=True, text=True, env={**os.environ, "EDULAB_LINK": link}); print(r.stdout, r.stderr[-400:]); return r.stdout.strip()
link = pub("--newkey", "Sabole023/kho")
def release(v): x = make(v); shutil.rmtree(j(repo, "src"), ignore_errors=True); shutil.copytree(j(T, "s" + v, "src"), j(repo, "src")); o = j(T, "o" + v); os.makedirs(o); pub("--app", x, "--note", "thử", "--no-push", "--out", o, link=link); return sha(j(o, "Edulab.exe"))
class H(http.server.SimpleHTTPRequestHandler):
    def log_message(s, *a): pass
srv = http.server.ThreadingHTTPServer(("127.0.0.1", 0), functools.partial(H, directory=j(T, "w"))); threading.Thread(target=srv.serve_forever, daemon=True).start(); raw = f"http://127.0.0.1:{srv.server_port}"
app = j(T, "Thư mục app", "Edulab.exe"); os.makedirs(os.path.dirname(app)); shutil.copy(j(R, "dist", "Edulab.exe"), app); os.makedirs(j(T, "AI")); os.makedirs(j(T, "d"))
json.dump({"setup": True, "root": j(T, "AI"), "tdir": j(T, "Mau"), "source": link, "watch": False, "askRole": False}, open(j(T, "d", "state.json"), "w"))
h1 = release("9.1"); a = [subprocess.Popen([app, "--tray", "--data", j(T, "d"), "--raw", raw]).pid]
ok(until(lambda: sha(app) == h1, 60), "chạy nền thì tự thay file app bằng bản mới"); ok(until(lambda: len(pids()) == 1 and pids() != a, 40), "bản cũ thoát, đúng một bản mới chạy lên"); b = pids(); time.sleep(8); ok(pids() == b, "bản mới chạy ổn định")
ok(until(lambda: not os.path.exists(app + ".old"), 100), "dọn file bản cũ")
subprocess.Popen([app]); ok(until(lambda: "Edulab" in ps("(Get-Process msedge -ErrorAction SilentlyContinue).MainWindowTitle").split("\n"), 120), "mở cửa sổ từ bản mới")
h2 = release("9.2"); ps("Stop-Process -Name Edulab"); time.sleep(1); ps("Stop-Process -Name msedge -Force"); time.sleep(2); subprocess.Popen([app, "--data", j(T, "d"), "--raw", raw]); ok(until(lambda: glob.glob(j(T, "d", "update", "*.exe")) and any(sha(x) == h2 for x in glob.glob(j(T, "d", "update", "*.exe"))), 60), "tải sẵn bản 9.2")
time.sleep(8); ok(sha(app) == h1, "cửa sổ đang mở thì chưa thay"); ps("Stop-Process -Name msedge -Force"); ok(until(lambda: sha(app) == h2, 70), "đóng cửa sổ thì tự thay"); time.sleep(4); ok(len(pids()) == 1, "app vẫn chạy")
# cửa sổ đang mở mà không ai dùng: tự thay, cửa sổ cũ nối tiếp vào bản mới
h3 = release("9.3"); ps("Stop-Process -Name Edulab"); time.sleep(1); subprocess.Popen([app, "--data", j(T, "d"), "--raw", raw])
edge = lambda: re.findall(r"--app=\"?http://127\.0\.0\.1:(\d+)", ps("(Get-CimInstance Win32_Process -Filter \"Name='msedge.exe'\").CommandLine")); listen = lambda: ps("(Get-NetTCPConnection -State Listen -OwningProcess (Get-Process Edulab).Id).LocalPort").split(); win = lambda: ps("(Get-Process msedge -ErrorAction SilentlyContinue | Where-Object MainWindowTitle -eq 'Edulab').Id")
ok(until(lambda: win(), 40), "cửa sổ mở"); time.sleep(12); w0, o0, l0 = win(), pids(), listen(); print("trước", w0, o0, l0, edge()); ok(until(lambda: sha(app) == h3, 240), "để yên cửa sổ thì app tự thay"); ok(until(lambda: len(pids()) == 1 and pids() != o0, 40), "bản mới chạy lên"); cmd = lambda: re.sub(r"(--token )\w+", r"\1…", ps("(Get-CimInstance Win32_Process -Filter \"Name='Edulab.exe'\").CommandLine")); print(cmd()); time.sleep(8); print("sau", win(), pids(), listen(), edge())
ok(win() == w0 and listen() == l0 and set(edge()) & set(l0), "cửa sổ cũ còn nguyên và nối đúng vào bản mới"); st3 = json.load(open(j(T, "d", "state.json"), encoding="utf-8")); ok(st3["appSeen"] == "9.3" and st3["notes"][0]["title"] == "Edulab đã lên {0}", "có báo đã tự cập nhật"); ps("Stop-Process -Name Edulab"); ps("Stop-Process -Name msedge -Force")
# máy mới chỉ có file exe đã gắn link
nw = j(T, "may moi"); os.makedirs(nw); pub("--pack", j(R, "dist", "Edulab.exe"), "--out", nw, link=link); q = subprocess.Popen([j(nw, "Edulab.exe"), "--headless", "--data", j(T, "d3"), "--port", "47812", "--token", "t", "--raw", raw, "--exe", j(T, "x.exe")])
def st(): return json.load(urllib.request.urlopen(urllib.request.Request("http://127.0.0.1:47812/api/state", b"{}", {"X-Key": "t"})))
ok(until(st, 30), "file exe đã gắn link chạy được"); s = st(); print(s["defaults"]); ok(s["linked"] and not s["setup"] and not s["admin"] and s["link"] is None and "TRAINED" not in s["defaults"]["root"], "sẵn link, thư mục mặc định trung tính"); q.kill()
# mở thẳng trong file nén thì app nhắc giải nén, không chạy từ thư mục tạm
zp = j(tempfile.gettempdir(), "Temp1_Edulab.zip", "Edulab"); os.makedirs(zp, exist_ok=True); shutil.copy(j(nw, "Edulab.exe"), zp); q = subprocess.Popen([j(zp, "Edulab.exe")]); ok(until(lambda: ps("(Get-Process Edulab -ErrorAction SilentlyContinue).MainWindowTitle").strip() == "Edulab", 20) and not os.path.exists(j(os.environ["LOCALAPPDATA"], "Edulab", "window", "Default", "zip")), "mở trong file nén thì hiện lời nhắc"); q.kill()
# bảo tàng trong Edge
from playwright.sync_api import sync_playwright
md = j(T, "m"); os.makedirs(md); [open(j(md, f), "wb").write(b"x" + f.encode()) for f in ("a.bin", "t.webp")]; json.dump({"hall": [[c, 0, 1, 0] for c in "ABCD"], "tw": 1, "th": 1, "thumbs": "t.webp", "cover": "t.webp", "looks": [{"ch": c, "name": ["x"] * 3, "file": "a.bin"} for c in "ABCD"], "friends": [], "scenes": []}, open(j(md, "museum.json"), "w")); pub("--museum", md, "--no-push", link=link)
q = subprocess.Popen([j(R, "dist", "Edulab.exe"), "--headless", "--data", j(T, "d2"), "--port", "47811", "--token", "t", "--raw", raw, "--exe", j(T, "x.exe")])
def api(o, **k): return json.load(urllib.request.urlopen(urllib.request.Request("http://127.0.0.1:47811/api/" + o, json.dumps(k).encode(), {"X-Key": "t"})))
ok(until(lambda: api("state"), 30), "app chạy"); api("prefs", autoApp=False); api("settings", root=j(T, "AI"), tdir=j(T, "Mau"), downloads=T, source=link, auto=True, watch=False, startup=False); api("enter", hide=True); ok(until(lambda: api("state")["museum"], 40), "nhận dữ liệu bảo tàng")
with sync_playwright() as p:
    e = p.chromium.launch(channel="msedge"); w = e.new_page(viewport={"width": 1120, "height": 800}); w.goto("http://127.0.0.1:47811/?k=t"); w.click(".muc"); t0 = time.time()
    f = None
    while time.time() - t0 < 5.5 and not f: w.wait_for_timeout(200); f = next((x for x in w.frames if x.url.startswith("http://localhost:47811/museum")), None)
    ok(f, "bảo tàng mở ở localhost"); w.wait_for_timeout(7000); ok(f.url.startswith("http://localhost") and f.evaluate("typeof Stage") == "function", "Edge vào được localhost, không phải dùng đường dự phòng")
    ok(f.evaluate("!!document.createElement('canvas').getContext('webgl')"), "Edge có WebGL"); f.click("#back"); w.wait_for_timeout(700); ok(w.locator("#mus").count() == 0 and not any("museum" in x.url for x in w.frames), "đóng thì bỏ hẳn khung"); e.close()
q.kill(); print("xong"); os._exit(0)
