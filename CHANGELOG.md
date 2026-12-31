# Changelog — iSyncDrop

Định dạng theo [Keep a Changelog](https://keepachangelog.com/vi/1.1.0/), versioning theo [SemVer](https://semver.org).

## [Unreleased]

### Đã sửa (Fixed)

- Gửi nhanh bằng kéo-thả / SendTo / mở file từ Explorer không ghi lịch sử gửi: các lượt gửi này đi qua `UploadBatch` thay vì hàng đợi thư viện nên thiếu Receipt và không chuyển file sang Done. Nay `RunQuickSendAsync` gọi `MediaLibrary.RecordDelivered` sau khi gửi thành công — file đã thuộc thư viện được ghi lịch sử (thiết bị + thời điểm) và chuyển sang Done như gửi bằng nút Gửi; file kéo từ ngoài thư viện không bị đưa vào thư viện.

## [2.3.0] — 2026-12-31

### Tính năng mới (New features)

- **LocalSendServer — nhận file trực tiếp trên PC (2 chiều):** iSyncDrop giờ không chỉ gửi mà còn nhận video/file từ iPhone/Android/Windows qua giao thức LocalSend v2. Chế độ duyệt (hỏi trước từng lượt, 60 giây), tin cậy thiết bị (Accept & trust theo dấu vân tay chứng chỉ), chế độ chỉ nhận thiết bị tin cậy, và PIN (sai 5 lần khoá 5 phút → HTTP 429). Giới hạn an toàn: 8 GiB/file, 200 file/phiên, session hết hạn sau 2 giờ.
- **Inbox thống nhất (`InboxStore`):** file nhận qua LocalSend/HTTP/QR rơi vào một Inbox chung kèm metadata (người gửi, nguồn, thời điểm), thumbnail, phân loại ảnh/video/text, và danh sách thiết bị đã tin cậy lưu bền vững.
- **ImageCompat — sửa JPEG cho iOS:** tự phát hiện JPEG do FFmpeg xuất sai sampling (1x2/1x2/1x2), JPEG CMYK hoặc file khác định dạng đội lốt `.jpg`, và chuẩn hoá sang Baseline sRGB 4:2:0 (Quality 95, giữ nguyên độ phân giải) trước khi gửi sang iPhone — ảnh không còn bị mờ/sai màu trong Photos. JPEG chuẩn được gửi nguyên byte, không encode lại.
- **Gửi nhanh từ Windows:** mục *Send to → iSyncDrop* (shortcut trong thư mục SendTo, bật/tắt trong Cài đặt) chuyển file cho cửa sổ đang mở qua named-pipe IPC; thêm tuỳ chọn ở menu chuột phải Explorer qua `ShellExtension/` (MSIX context menu, build bằng `ShellExtension/build-msix.ps1`).

### Kiểm thử (Tests)

- Smoke test mở rộng: vòng đời LocalSendServer trên loopback (register, duyệt/tin cậy, PIN đúng/sai/khoá, từ chối path traversal, token sai, huỷ session), InboxStore (metadata, an toàn đường dẫn, trusted peers), SendToHelper qua pipe, ImageCompat với JPEG lỗi sampling và JPEG chuẩn.

## [2.2.0] — 2026-12-29

- Đa ngôn ngữ 10 thứ tiếng (vi, en, zh, es, fr, de, pt, ru, ja, ko): chọn trong **Cài đặt → Ngôn ngữ**, áp dụng ngay cho giao diện web, thông báo và hộp thoại Windows; lưu vào `config.json`.

## [2.1.0] — 2026-12-29

- Bản portable một tệp EXE (self-contained .NET 8 + ASP.NET Core + giao diện nhúng, chạy offline không CDN).
- Tự quét và ghi nhớ thiết bị LocalSend theo dấu vân tay (tối đa 20 thiết bị, tự kết nối lại kể cả khi DHCP đổi IP), bảng Thiết bị chia *Trên mạng* / *Đã ghi nhớ*.
- Thư viện video (SQLite): thumbnail, lịch sử gửi, gửi lại không encode lại; chuyển đổi H.264/AAC cho iOS (remux/faststart/NVENC); Hot Folder; nhận video từ iPhone qua QR/Phím tắt/Safari.
