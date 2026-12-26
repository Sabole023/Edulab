#!/usr/bin/env python3
"""Phát hành bản AI mới cho app Edulab.

  python3 tools/publish.py --newkey                       tạo link có khóa cho repo (chỉ làm một lần)
  python3 tools/publish.py --file 01-ai-agent-v3.15-....txt --note "Mô tả ngắn"
  python3 tools/publish.py --template THU_MUC --note "Mô tả ngắn"   đăng lại toàn bộ thư mục template
  python3 tools/publish.py --museum THU_MUC                đăng dữ liệu bảo tàng (museum.json và các file đi kèm)
  python3 tools/publish.py --app Edulab.exe --note "..."   phát hành app mới, máy của mọi người tự cập nhật
  python3 tools/publish.py --list

Link đọc từ --link hoặc biến môi trường EDULAB_LINK. Script tự so với bản trước, chọn số phiên bản, đổi số ghi
trong file, mã hóa rồi commit + push. Nội dung prompt không bao giờ nằm trên GitHub ở dạng đọc được.

Đánh số: x.9 lên (x+1).0; sửa ít (tối đa 10 từ, hoặc 120 từ và 3%) thì thêm một chấm: 3.0 -> 3.0.1. Ép bằng --size nho|lon.

  python3 tools/publish.py --admincode                     tạo mã admin (in ra một lần, kho không lưu mã)
  --app và --pack tự gắn link vào exe; thêm --out THU_MUC để lấy file đưa cho người khác.
"""
import argparse, base64, datetime, difflib, hashlib, hmac, json, os, re, secrets, subprocess, sys, unicodedata
try:
    from cryptography.hazmat.primitives.ciphers import Cipher, algorithms, modes
except ImportError:
    sys.exit("Thiếu thư viện: pip install cryptography --break-system-packages")

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DATA = os.path.join(ROOT, "data")
NAME = re.compile(r"^((?:(\d{1,3})[-_ ]+)?(.+?))[-_ ]+v(\d+(?:[._]\d+){0,2})(?:[-_ ]+(.*?))?(?:\s*\(\d+\))?\.(txt|md)$", re.I)


def ver(s):
    p = [int(x) for x in s.replace("_", ".").split(".")] + [0, 0]
    return norm(*p[:3])
def norm(a, b, c):
    b += c // 10; c %= 10
    return (a + b // 10, b % 10, c)
def vs(v): return f"{v[0]}.{v[1]}" + (f".{v[2]}" if v[2] else "")
def slug(s): return re.sub(r"[\W_]+", "-", unicodedata.normalize("NFC", s).lower()).strip("-")

class Vault:
    def __init__(s, link):
        m = re.match(r"^https://github\.com/([\w-]+)/([\w.-]+?)/?#([\w-]{43})$", (link or "").strip())
        if not m: sys.exit("Link chưa đúng. Cần dạng https://github.com/chu/repo#khoa (đặt vào biến EDULAB_LINK).")
        k = base64.urlsafe_b64decode(m[3] + "=")
        s.e, s.m = (hmac.digest(k, x, "sha256") for x in (b"edulab-enc", b"edulab-mac"))
    def seal(s, name, text):
        b = text if isinstance(text, bytes) else text.encode(); n = 16 - len(b) % 16; b += bytes([n]) * n; iv = secrets.token_bytes(16)
        c = Cipher(algorithms.AES(s.e), modes.CBC(iv)).encryptor(); d = b"\x01" + iv + c.update(b) + c.finalize()
        return d + hmac.digest(s.m, name.encode() + b"\n" + d, "sha256")
    def open(s, name, d):
        if not hmac.compare_digest(hmac.digest(s.m, name.encode() + b"\n" + d[:-32], "sha256"), d[-32:]): sys.exit("Khóa trong link không khớp dữ liệu.")
        c = Cipher(algorithms.AES(s.e), modes.CBC(d[1:17])).decryptor(); b = c.update(d[17:-32]) + c.finalize()
        return b[:-b[-1]].decode()

def words(ls): return " ".join(ls).split()
def compare(a, b):
    x, y = a.replace("\r\n", "\n").split("\n"), b.replace("\r\n", "\n").split("\n"); add = rem = 0
    for t, i, j, k, l in difflib.SequenceMatcher(None, x, y, autojunk=False).get_opcodes():
        if t == "equal": continue
        p, q = words(x[i:j]), words(y[k:l])
        same = sum(m.size for m in difflib.SequenceMatcher(None, p, q, autojunk=False).get_matching_blocks())
        add += len(q) - same; rem += len(p) - same
    return add, rem, max(len(a.split()), 1)
def stamp(t, old, new):
    return t if old == new else re.sub(r"(\b(?:version|phiên bản|bản|v)\s*)" + re.escape(old) + r"(?!\.?\d)", lambda m: m[1] + new, t, flags=re.I)
def git(*a):
    r = subprocess.run(["git", "-C", ROOT, *a], capture_output=True, text=True)
    if r.returncode: sys.exit("git " + a[0] + " lỗi:\n" + r.stderr)
    return r.stdout.strip()

def template(v, a):
    root = os.path.abspath(a.template); skip = {"thumbs.db", "desktop.ini", ".ds_store"}; now, data, dirs = [], {}, []
    for d, ds, fs in os.walk(root):
        ds[:] = [x for x in ds if x not in (".git", ".edulab-new") and not (d == root and x.lower() == "old")]
        dirs += [unicodedata.normalize("NFC", os.path.relpath(os.path.join(d, x), root).replace(os.sep, "/")) for x in ds]
        for f in fs:
            if f.startswith("~$") or f.lower() in skip: continue
            q = os.path.join(d, f); rel = unicodedata.normalize("NFC", os.path.relpath(q, root).replace(os.sep, "/"))
            if os.path.getsize(q) > 40 << 20: sys.exit(rel + " nặng hơn 40 MB.")
            if re.search(r'[\\\\:*?"<>|\x00-\x1f]', rel) or len(rel) >= 220: sys.exit("Tên file không dùng được: " + rel)
            b = open(q, "rb").read(); h = hashlib.sha256(b).hexdigest(); data[h] = b; now.append({"path": rel, "sha": h, "size": len(b)})
    dirs.sort(key=str.lower)
    if not now and not dirs: sys.exit("Thư mục này chưa có file nào.")
    p = os.path.join(DATA, "template.bin"); old = json.loads(v.open("template", open(p, "rb").read())) if os.path.exists(p) else {"format": 1, "versions": [], "files": []}
    was, cur = {x["path"]: x["sha"] for x in old["files"]}, {x["path"]: x["sha"] for x in now}
    A, C, D = [x for x in cur if x not in was], [x for x in cur if x in was and was[x] != cur[x]], [x for x in was if x not in cur]; od = old.get("dirs") or []; A += [x + "/" for x in dirs if x not in od]; D += [x + "/" for x in od if x not in dirs]; n = len(A) + len(C) + len(D)
    if not n: sys.exit("Thư mục này giống hệt template đang có trên GitHub.")
    small = n <= 3 and n * 10 <= max(len(was) + len(od), 1); new = "1.0" if not old.get("ver") else vs(norm(*(lambda c: (c[0], c[1], c[2] + 1) if small else (c[0], c[1] + 1, 0))(ver(old["ver"]))))
    have = {x["sha"]: x["blob"] for x in old["files"]}; os.makedirs(os.path.join(DATA, "t"), exist_ok=True)
    for x in sorted(now, key=lambda x: x["path"].lower()):
        if x["sha"] not in have:
            i = have[x["sha"]] = secrets.token_hex(12); open(os.path.join(DATA, "t", i + ".bin"), "wb").write(v.seal(i, data[x["sha"]]))
        x["blob"] = have[x["sha"]]
    for b in {x["blob"] for x in old["files"]} - {x["blob"] for x in now}: os.remove(os.path.join(DATA, "t", b + ".bin"))
    old.update(dirs=dirs, ver=new, files=sorted(now, key=lambda x: x["path"].lower())); old["versions"].append({"v": new, "date": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"), "note": a.note, "added": len(A), "changed": len(C), "removed": len(D)})
    open(p, "wb").write(v.seal("template", json.dumps(old, ensure_ascii=False))); git("add", "-A", "data"); git("commit", "-q", "-m", "Cập nhật dữ liệu")
    if not a.no_push: git("push", "-q")
    print(f"Đã đăng template v{new}: {len(A)} file mới, {len(C)} sửa, {len(D)} bỏ")

def now(): return datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
def commit(a):
    git("add", "-A", "data"); git("commit", "-q", "-m", "Cập nhật dữ liệu")
    if not a.no_push: git("push", "-q")

def museum(v, a):
    """THU_MUC có museum.json và các file nó nhắc tới (khóa "file"); mỗi file thành một blob mã hóa, file không đổi giữ blob cũ."""
    root = os.path.abspath(a.museum); m = json.load(open(os.path.join(root, "museum.json"), encoding="utf-8")); p = os.path.join(DATA, "museum.bin"); had = {}
    if os.path.exists(p):
        o = json.loads(v.open("museum", open(p, "rb").read())); had = {x["sha"]: x["blob"] for x in o["files"]}; m["rev"] = o["rev"] + 1
    else: m["rev"] = 1
    m["files"] = []; os.makedirs(os.path.join(DATA, "m"), exist_ok=True); seen = {}
    def put(name):
        if name in seen: return seen[name]
        b = open(os.path.join(root, name), "rb").read(); h = hashlib.sha256(b).hexdigest(); i = had.get(h)
        if not i or not os.path.exists(os.path.join(DATA, "m", i + ".bin")): i = secrets.token_hex(12); open(os.path.join(DATA, "m", i + ".bin"), "wb").write(v.seal(i, b))
        seen[name] = i; m["files"].append({"blob": i, "sha": h, "size": len(b)}); return i
    def walk(x):
        if isinstance(x, dict):
            if "file" in x: x["blob"] = put(x.pop("file"))
            for y in list(x.values()): walk(y)
        elif isinstance(x, list):
            for y in x: walk(y)
    walk({k: m[k] for k in ("looks", "friends", "scenes")}); m["thumbs"] = put(m["thumbs"]); m["cover"] = put(m["cover"])
    keep = {x["blob"] for x in m["files"]}
    for f in os.listdir(os.path.join(DATA, "m")):
        if f[:-4] not in keep: os.remove(os.path.join(DATA, "m", f))
    open(p, "wb").write(v.seal("museum", json.dumps(m, ensure_ascii=False))); commit(a)
    print(f"Đã đăng bảo tàng: {len(m['looks'])} trang phục, {len(m['friends'])} nhân vật phụ, {sum(x['size'] for x in m['files']) / 1e6:.1f} MB")

def pack(b, link):
    """Gắn link vào cuối file exe để người nhận mở lên là dùng được. Link chỉ nằm trong exe đưa tận tay hoặc bản mã hóa trên GitHub."""
    if b[-8:] == b"EDULINK1": b = b[:-10 - int.from_bytes(b[-10:-8], "little")]
    return b + link.encode() + len(link).to_bytes(2, "little") + b"EDULINK1"

def admincode(v, a):
    """Tạo mã admin. Trong kho chỉ lưu một ô mã hóa bằng chính mã đó, không lưu mã."""
    p = os.path.join(DATA, "config.bin"); c = json.loads(v.open("config", open(p, "rb").read())) if os.path.exists(p) else {}
    if c.get("admin"): sys.exit("Kho đã nối GitHub cho mã đang dùng. Hãy đổi mã trong Cài đặt của app để các máy khác không mất khóa đăng.")
    code = "".join(secrets.choice("ABCDEFGHJKLMNPQRSTUVWXYZ23456789") for _ in range(20)); k = hmac.digest(b"edulab-admin", code.encode(), "sha256")
    c["role"] = base64.b64encode(Vault("https://github.com/a/b#" + base64.urlsafe_b64encode(k).decode().rstrip("=")).seal("role", "1")).decode()
    open(p, "wb").write(v.seal("config", json.dumps(c))); commit(a); print("EDU-" + "-".join(code[i:i + 5] for i in range(0, 20, 5)))

def app(v, a):
    b = pack(open(a.app, "rb").read(), a.link.strip()); src = open(os.path.join(ROOT, "src", "Update.cs"), encoding="utf-8").read(); new = re.search(r'AppVer = "([\d.]+)"', src)[1]
    if b[:2] != b"MZ" or new.encode("utf-16-le") not in b: sys.exit("File này không phải Edulab.exe bản " + new)
    p = os.path.join(DATA, "app.bin"); o = json.loads(v.open("app", open(p, "rb").read())) if os.path.exists(p) else None
    if o and ver(o["ver"]) >= ver(new): sys.exit(f"GitHub đang có app {o['ver']}. Hãy tăng AppVer trong src/Update.cs.")
    os.makedirs(os.path.join(DATA, "a"), exist_ok=True)
    for f in os.listdir(os.path.join(DATA, "a")): os.remove(os.path.join(DATA, "a", f))
    i = secrets.token_hex(12); open(os.path.join(DATA, "a", i + ".bin"), "wb").write(v.seal(i, b))
    open(p, "wb").write(v.seal("app", json.dumps({"ver": new, "blob": i, "sha": hashlib.sha256(b).hexdigest(), "size": len(b), "date": now(), "note": a.note}, ensure_ascii=False))); commit(a)
    if a.out: open(os.path.join(a.out, "Edulab.exe"), "wb").write(b)
    print("Đã đăng app " + new + ". Mọi máy sẽ tự cập nhật.")

def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--link", default=os.environ.get("EDULAB_LINK")); ap.add_argument("--file"); ap.add_argument("--note", default="")
    ap.add_argument("--title", help="tên thư mục hiển thị trong app, ví dụ: 01 AI Agent"); ap.add_argument("--size", choices=["auto", "nho", "lon"], default="auto"); ap.add_argument("--out", help="thư mục lưu file đã đánh số")
    ap.add_argument("--guides", metavar="FILE.json", help="cập nhật phần giới thiệu các AI"); ap.add_argument("--template", metavar="THU_MUC"); ap.add_argument("--museum", metavar="THU_MUC"); ap.add_argument("--app", metavar="Edulab.exe"); ap.add_argument("--pack", metavar="Edulab.exe", help="gắn link vào exe rồi lưu ở --out, không đăng"); ap.add_argument("--admincode", action="store_true", help="tạo mã admin mới"); ap.add_argument("--newkey", metavar="CHU/REPO"); ap.add_argument("--list", action="store_true"); ap.add_argument("--no-push", action="store_true")
    a = ap.parse_args()
    if a.newkey:
        if os.path.exists(os.path.join(DATA, "index.bin")): sys.exit("Repo đã có dữ liệu mã hóa bằng khóa cũ. Tạo khóa mới sẽ làm mất quyền đọc các bản đó.")
        print(f"https://github.com/{a.newkey}#" + base64.urlsafe_b64encode(secrets.token_bytes(32)).decode().rstrip("=")); return
    v = Vault(a.link); p = os.path.join(DATA, "index.bin")
    if a.pack: open(os.path.join(a.out or ".", "Edulab.exe"), "wb").write(pack(open(a.pack, "rb").read(), a.link.strip())); return
    if not a.no_push and git("remote"): git("pull", "--rebase", "--quiet")
    idx = json.loads(v.open("index", open(p, "rb").read())) if os.path.exists(p) else {"format": 1, "ais": []}
    if a.guides:
        q = os.path.join(DATA, "board.bin"); b = json.loads(v.open("board", open(q, "rb").read())) if os.path.exists(q) else {"rev": 0, "upcoming": [], "status": {}, "guides": {}}
        b["guides"].update(json.load(open(a.guides, encoding="utf-8"))["guides"]); b["rev"] += 1; os.makedirs(DATA, exist_ok=True); open(q, "wb").write(v.seal("board", json.dumps(b, ensure_ascii=False)))
        git("add", "data"); git("commit", "-q", "-m", "Cập nhật dữ liệu")
        if not a.no_push: git("push", "-q")
        print(f"Đã cập nhật giới thiệu {len(b['guides'])} AI"); return
    if a.template: return template(v, a)
    if a.museum: return museum(v, a)
    if a.app: return app(v, a)
    if a.admincode: return admincode(v, a)
    if a.list or not a.file:
        for x in idx["ais"]: print(x["num"], x["key"], "v" + x["versions"][-1]["v"], x["versions"][-1]["note"], sep="  ")
        return
    fn = unicodedata.normalize("NFC", os.path.basename(a.file)); m = NAME.match(fn)
    if not m: sys.exit("Tên file cần dạng 01-ai-agent-v4.6-mo-ta.txt")
    prefix, num, key, raw, desc, ext = m[1], m[2] or "", slug(m[3]), m[4].replace("_", "."), (m[5] or "").strip("-_ "), m[6].lower()
    text = open(a.file, encoding="utf-8-sig", newline="").read()
    ai = next((x for x in idx["ais"] if x["key"] == key), None)
    add = rem = 0; kind = "lon"
    if ai:
        last = ai["versions"][-1]; blob = open(os.path.join(DATA, last["blob"] + ".bin"), "rb").read(); prev = v.open(last["blob"], blob); cur = ver(last["v"])
        inner = re.search(r"instructions are version (\d+(?:\.\d+){1,2})", text, re.I)
        for o in {raw, inner[1] if inner else raw}: text = stamp(text, o, last["v"])      # so sánh không tính số phiên bản
        add, rem, tot = compare(prev, text)
        if not add + rem: sys.exit(f"Nội dung giống hệt v{last['v']}, không có gì để phát hành.")
        kind = a.size if a.size != "auto" else ("nho" if add + rem <= 10 or (add + rem <= 120 and (add + rem) * 100 <= 3 * tot) else "lon")
        new = norm(cur[0], cur[1], cur[2] + 1) if kind == "nho" else norm(cur[0], cur[1] + 1, 0)
        text = stamp(text, last["v"], vs(new))
    else:
        ai = {"num": num, "key": key, "versions": []}; idx["ais"].append(ai); new = ver(raw); text = stamp(text, raw, vs(new))
    d = (desc or slug(a.note))[:110].strip("-_ "); out = f"{prefix}-v{vs(new)}" + (f"-{d}" if d else "") + "." + ext
    bid = secrets.token_hex(12); note = a.note or (desc.replace("-", " ").capitalize())
    ai["num"] = num; ai["title"] = a.title or ai.get("title")
    ai["versions"].append({"v": vs(new), "file": out, "blob": bid, "sha": hashlib.sha256(text.encode()).hexdigest(), "note": note,
        "date": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"), "kind": kind, "add": add, "rem": rem, "words": len(text.split())})
    os.makedirs(DATA, exist_ok=True)
    open(os.path.join(DATA, bid + ".bin"), "wb").write(v.seal(bid, text)); open(p, "wb").write(v.seal("index", json.dumps(idx, ensure_ascii=False)))
    od = a.out or os.path.dirname(os.path.abspath(a.file)); open(os.path.join(od, out), "w", encoding="utf-8", newline="").write(text)
    git("add", "data"); git("commit", "-q", "-m", "Cập nhật dữ liệu AI")
    if not a.no_push: git("push", "-q")
    print(f"Đã phát hành {prefix} v{vs(new)} (sửa {'ít' if kind == 'nho' else 'nhiều'}, +{add} -{rem} từ)\nFile: {os.path.join(od, out)}")

if __name__ == "__main__": main()
