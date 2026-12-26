# Edulab

App Windows để quản lý, cập nhật và chia sẻ các AI đã train cùng template dự án. Tiếng Việt, English, 中文.

- `src/`: mã nguồn C# và giao diện. Chạy `build.bat` (dùng trình biên dịch có sẵn của Windows) ra một file `dist\Edulab.exe`.
- `tools/publish.py`: đăng bản AI, template và phần giới thiệu từ dòng lệnh.
- `data/`: dữ liệu mã hóa AES-256. Khóa nằm sau dấu `#` trong đường link và không được lưu trong repo này.

## Đánh số phiên bản

- `2.9` lên `3.0`. Không có số `.10`.
- Sửa ít (tối đa 10 từ, hoặc 120 từ và 3% nội dung) thì thêm một chấm: `3.0` lên `3.0.1`.
- Số cũ được nhớ sang hàng trên: `3.15` là `4.5`.

## Đăng từ dòng lệnh

```
pip install cryptography
export EDULAB_LINK='<link có khóa>'      # không ghi link này vào file nào trong repo
python3 tools/publish.py --file 01-ai-agent-v4.6-mo-ta.txt --note "Mô tả ngắn"
python3 tools/publish.py --template "duong/dan/folder" --note "Mô tả ngắn"
python3 tools/publish.py --museum "duong/dan/bao-tang"            # museum.json và các file đi kèm
python3 tools/publish.py --app dist/Edulab.exe --note "Có gì mới"  # tăng AppVer trong src/Update.cs trước
```

App nhận bản mới trong khoảng 5 phút. Từ 0.5, app cũng tự thay chính nó bằng bản mới khi cửa sổ đang đóng, và máy admin tự đăng phiên bản mới của các AI đã có trên GitHub.

Từ 0.7, cửa sổ đang mở mà không ai dùng thì app cũng tự thay và cửa sổ nối tiếp vào bản mới.

Từ 0.6, `publish.py --app` gắn sẵn link vào file exe, nên người nhận chỉ cần file đó. `publish.py --admincode` tạo mã admin; kho chỉ lưu một ô đã mã hóa bằng chính mã này.

## Bảo tàng

`src/museum.html` và `src/stage.js` chạy trong khung riêng ở `localhost`, tách tiến trình với phần làm việc. Dữ liệu nhân vật nằm trong `data/museum.bin` và `data/m/`, chỉ tải khi có người xem.
