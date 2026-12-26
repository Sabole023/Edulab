"""Thử trình soạn thảo AI Cá Nhân trong Chrome: gõ, dán, danh sách, hoàn tác, kéo khối, phiên bản, và giữ nguyên từng ký tự."""
import asyncio, os, subprocess, sys, tempfile, time, shutil
from playwright.async_api import async_playwright
R = os.path.dirname(os.path.dirname(os.path.abspath(__file__))); T = tempfile.mkdtemp(); n = 0; SH = os.environ.get("SHOTS")
def ok(c, m, x=""):
    global n
    print("ok  " if c else "FAIL", m, "" if c else repr(x)[:600]); n += 1
    if not c: raise SystemExit(1)
P = subprocess.Popen(["mono", R + "/dist/Edulab.exe", "--headless", "--data", T + "/d", "--port", "47720", "--token", "t"], stdout=subprocess.DEVNULL); time.sleep(2)
async def main():
    async with async_playwright() as p:
        b = await p.chromium.launch(executable_path=os.environ.get("CHROME", "/usr/bin/google-chrome"), args=["--no-sandbox"]); cx = await b.new_context(viewport={"width": 1120, "height": 800}); g = await cx.new_page(); errs = []
        g.on("pageerror", lambda e: errs.append(str(e))); g.on("console", lambda m: errs.append(m.text) if m.type == "error" else None)
        await g.goto("http://127.0.0.1:47720/?k=t"); await g.wait_for_selector("#dlg[open]"); api = lambda o, q={}: g.evaluate("([o,q])=>api(o,q)", [o, q]); os.makedirs(T + "/dl")
        root = os.environ.get("AIROOT", T + "/AI"); await api("settings", dict(root=root, tdir=T + "/tp", downloads=T + "/dl", source="", auto=True, watch=False, startup=False)); await api("enter", {"hide": True}); await g.reload(); await g.wait_for_selector("#tabs [data-v=me]"); await g.wait_for_timeout(800)
        k = g.keyboard; tx = lambda: g.evaluate("edText()"); shot = lambda nm: g.screenshot(path=f"{SH}/{nm}.png") if SH else asyncio.sleep(0)
        await g.click("#tabs [data-v=me]"); await g.wait_for_timeout(400); await shot("me0"); await g.click(".hd [data-do=meNew]"); await g.wait_for_timeout(200); await shot("menew"); await g.locator("#menu button").first.click(); await g.wait_for_selector("#ed")
        await k.type("Trợ lý viết kịch bản"); await k.press("Enter"); await k.type("# ROLE"); await k.press("Enter"); await k.type("Bạn là biên kịch phim hoạt hình, tiếng Việt có dấu đầy đủ."); await k.press("Enter")
        await k.type("- một"); await k.press("Enter"); await k.type("hai"); await k.press("Enter"); await k.press("Enter"); await k.type("1. đầu"); await k.press("Enter"); await k.type("sau"); await k.press("Enter"); await k.press("Enter"); await k.type("- [ ] việc"); await k.press("Enter"); await k.type("việc nữa")
        want = "# ROLE\nBạn là biên kịch phim hoạt hình, tiếng Việt có dấu đầy đủ.\n- một\n- hai\n1. đầu\n2. sau\n- [ ] việc\n- [ ] việc nữa"
        got = await tx(); ok(got == want, "gõ tiêu đề, danh sách, danh sách số, việc cần làm", got)
        d = g.locator("#ed .todo").first; q = await d.bounding_box(); await g.mouse.click(q["x"] + 6, q["y"] + 10); ok("- [x] việc\n" in await tx(), "bấm ô để đánh dấu đã xong")
        await k.press("Control+End"); await k.press("Enter"); await k.press("Enter"); await k.type("/bang"); await g.wait_for_timeout(150); await shot("slash"); ok(await g.locator("#menu:popover-open button").count() == 1, "gõ / rồi tên khối không dấu vẫn tìm ra"); await k.press("Enter"); ok("| --- | --- | --- |" in await tx(), "chèn bảng"); 
        for _ in range(8): await k.press("Control+z")
        s1 = await tx(); 
        for _ in range(8): await k.press("Control+y")
        ok("| ---" not in s1 and "| --- |" in await tx(), "hoàn tác và làm lại", s1)
        # dán nhiều dòng, bôi đen nhiều dòng rồi gõ đè
        await g.evaluate("()=>{go2([0,0],[lns().length-1,1e9]);const d=new DataTransfer();d.setData('text/plain','A\\r\\nB\\r\\n\\r\\n  C  \\tD');E.dispatchEvent(new ClipboardEvent('paste',{clipboardData:d,bubbles:true,cancelable:true}))}"); ok(await tx() == "A\nB\n\n  C  \tD", "dán đè nhiều dòng, giữ khoảng trắng và tab", await tx())
        await g.evaluate("go2([0,1],[1,0])"); await k.type("x"); ok((await tx()).startswith("AxB\n"), "gõ đè qua hai dòng"); await k.press("Home"); await k.press("Control+End"); await k.press("Home"); await k.press("Backspace"); ok(len((await tx()).split("\n")) in (2, 3), "xóa lùi ở đầu dòng", await tx())
        # bộ gõ kiểu composition (Telex của Windows)
        cd = await cx.new_cdp_session(g); await g.evaluate("()=>{setText('');paint();go2([0,0])}")
        for s in ("t", "ti", "tie", "tiê", "tiên", "tiêng", "tiếng"): await cd.send("Input.imeSetComposition", {"text": s, "selectionStart": len(s), "selectionEnd": len(s)})
        await cd.send("Input.insertText", {"text": "tiếng"}); await k.type(" Việt"); ok(await tx() == "tiếng Việt", "gõ bằng bộ gõ tiếng Việt", await tx())
        # Unikey: gửi phím lùi rồi gõ lại chữ có dấu
        await k.type(" goo"); await k.press("Backspace"); await k.press("Backspace"); await g.keyboard.insert_text("ô"); await k.type("n"); ok(await tx() == "tiếng Việt gôn", "gõ kiểu Unikey", await tx())
        # prompt thật dài phải giữ nguyên từng ký tự
        big = open(os.environ["BIG"], encoding="utf-8", newline="").read() if os.environ.get("BIG") else "\n".join(["# ROLE", "1. a", "", "  - b `c` [Leo01BASE] **d**", "| x | y |", "\u00a0nbsp", "```", "code # x", "```", "- [ ] z"] * 400)
        r = await api("page-new", {"title": "Dài", "text": big, "type": "ai"}); t0 = time.time(); await g.evaluate("id=>openPage(id)", r["id"]); await g.wait_for_timeout(600); print("     mở", len(big), "ký tự trong", round(time.time() - t0 - .6, 2), "giây"); ok(await tx() == big, "mở prompt dài không đổi ký tự nào")
        await g.evaluate("go2([2,0])"); t0 = time.time(); await k.type("abcdefghij"); dt = (time.time() - t0) / 10; print("     mỗi phím", round(dt * 1000), "ms"); ok(dt < .12, "gõ mượt trong prompt dài", dt)
        for _ in range(3): await k.press("Control+z")
        await g.wait_for_timeout(900); ok((await api("page", {"id": r["id"]}))["page"]["text"] == big, "lưu tự động rồi hoàn tác về đúng bản gốc"); await shot("big")
        # kéo khối
        await g.evaluate("()=>{closePage()}"); r = await api("page-new", {"title": "Khung cảnh báo", "type": "ai", "text": "# ROLE\nBạn là trợ lý.\n\n# RULES\n1. Luôn hỏi lại\n2. Không bịa\n\n> Ghi nhớ: giữ nguyên `ID` như [Leo01BASE]\n\n- [x] Viết khung\n- [ ] Thử trên Gemini\n\n| Loại | Mẫu |\n| --- | --- |\n| Ảnh | 3x3 |\n\n---\nHết **quan trọng**"}); await g.evaluate("id=>openPage(id)", r["id"]); await g.wait_for_timeout(500)
        a = await g.locator("#ed .ln").nth(5).bounding_box(); await g.mouse.move(a["x"] + 60, a["y"] + 8); await g.wait_for_timeout(200); await shot("doc"); h = await g.locator("#hdl button").nth(1).bounding_box(); await g.mouse.move(h["x"] + 9, h["y"] + 12); await g.mouse.down(); z = await g.locator("#ed .ln").nth(4).bounding_box(); await g.mouse.move(h["x"] + 9, z["y"] + 12, steps=4); await g.mouse.move(h["x"] + 9, z["y"] + 3, steps=3); await g.mouse.up(); await g.wait_for_timeout(200); x = await tx(); ok("2. Không bịa\n1. Luôn hỏi lại" in x, "kéo khối để đổi thứ tự", x)
        # phiên bản
        await g.wait_for_timeout(700); await g.click("[data-do=meVer]"); await g.wait_for_selector("#dlg[open]"); await g.click("#dlg .end .b.p"); await g.wait_for_timeout(1500); await g.evaluate("go2([1,14])"); await k.type(" thân thiện"); await g.wait_for_timeout(1900); await g.click("[data-do=meVer]"); await g.wait_for_selector(".two"); await shot("ver"); await g.click("#dlg .end .b.p"); await g.wait_for_timeout(1500)
        L = await api("state"); pg = [q for q in L["pages"] if q["id"] == r["id"]][0]; ok(pg["ver"] in ("1.0.1", "1.1") and pg["count"] == 2, "lưu phiên bản 1.0 rồi bản kế tiếp", pg)
        await api("page-restore", {"id": r["id"], "ver": "1.0"}); ok("thân thiện" not in (await api("page", {"id": r["id"]}))["page"]["text"], "khôi phục 1.0"); await g.evaluate("()=>{ED.dirty=false;closePage()}"); await g.wait_for_timeout(1800); await shot("me")
        await api("page-export", {"id": r["id"], "ext": "txt"}); f = os.listdir(T + "/dl"); ok(f == ["ca-nhan-khung-cảnh-báo-v" + pg["ver"] + ".txt"], "xuất file", f)
        await g.locator("tr [data-do=meMenu]").first.click(); await g.wait_for_timeout(150); await shot("memenu"); await k.press("Escape"); await api("page-trash", {"id": r["id"], "on": True}); await api("page-delete", {"id": r["id"]}); ok(len((await api("state"))["pages"]) == 2, "vào thùng rác rồi xóa hẳn")
        await api("prefs", {"lang": "en", "theme": "dark"}); await g.wait_for_timeout(1900); await g.click(".hd [data-do=meNew]"); await g.wait_for_timeout(200); await g.locator("#menu button").nth(1).click(); await g.wait_for_selector("#ed"); await g.wait_for_timeout(500); await shot("frame_en"); ok((await tx()).startswith("# ROLE\nYou are"), "khung instruction theo ngôn ngữ đang chọn"); await g.evaluate("()=>closePage()"); await api("prefs", {"lang": "zh"}); await g.wait_for_timeout(1900); await shot("me_zh")
        m = await g.evaluate("[...(window.miss||[])].filter(s=>/[À-ỹđĐ]/.test(s)&&s.length<200)"); ok(not m, "không sót câu chưa dịch", m); ok(not errs, "không có lỗi trong trang", errs); print(n, "kiểm tra đạt"); await b.close()
try: asyncio.run(main())
finally: P.kill(); shutil.rmtree(T, ignore_errors=True)
