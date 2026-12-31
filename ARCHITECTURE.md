# Kiến trúc iSyncDrop · Architecture

Tài liệu này dành cho **contributor** muốn hiểu code trước khi mở PR. Người dùng cuối chỉ cần [README](README.md).

## Tổng quan

Một tiến trình Windows duy nhất: cửa sổ WinForms host WebView2 hiển thị giao diện web nhúng; backend C# chạy máy chủ HTTP nội bộ và hàng đợi tác vụ nền. Không có tiến trình/server tách rời, không cần cài đặt — publish ra **một file EXE** (`PublishSingleFile`, self-contained .NET 8).

```
┌─────────────────────────────── iSyncDrop.exe ───────────────────────────────┐
│  Program.cs ──► MainForm (WinForms + WebView2) ◄──bridge (message JSON)──►   │
│                    │                                       wwwroot/ (UI)    │
│                    ├── LocalApiServer ── HTTP (ping/list/file/upload, QR)   │
│                    ├── LocalSendClient ── quét/gửi LocalSend (UDP 224.0.0.167 + TCP 53317) │
│                    ├── LocalSendServer ── nhận LocalSend v2 (PIN, fingerprint, trusted) │
│                    ├── MediaLibrary (SQLite) ── thư viện, lịch sử, thiết bị đã nhớ │
│                    ├── InboxStore ── inbox chung + metadata + trusted peers  │
│                    ├── FfmpegService ── probe/remux/transcode/thumbnail      │
│                    ├── JobQueueManager / FolderWatcherService ── hàng đợi + Hot Folder │
│                    └── SendToHelper (named-pipe IPC) + ShellExtension (MSIX) │
└─────────────────────────────────────────────────────────────────────────────┘
        │ iPhone/Android (LocalSend, Safari/Shortcuts)        ▲
        └──────────────── LAN / Tailscale ────────────────────┘
```

## Các thành phần chính

| Đường dẫn | Vai trò |
|---|---|
| `Program.cs`, `MainForm.cs` | Khởi động, cửa sổ WinForms/WebView2, cầu nối message hai chiều với giao diện, điều phối khởi tạo các service |
| `Services/LocalSendClient.cs` | Phía gửi: multicast discovery, register TCP 53317, xác minh fingerprint, gửi nhiều file |
| `Services/LocalSendServer.cs` | Phía nhận: duyệt/tin cậy theo fingerprint, PIN lockout (5 lần/5 phút → 429), giới hạn 8 GiB/file, 200 file/phiên, session TTL 2 giờ, chống path traversal bằng token |
| `Services/LocalApiServer.cs` | HTTP cho Safari/Shortcuts: `ping/list/file/upload`, phiên Kết nối nhanh QR (không khoá, chỉ LAN, tự tắt) |
| `Services/MediaLibrary.cs` | SQLite: thư viện video, lịch sử gửi, hàng đợi gửi, tối đa 20 thiết bị ghi nhớ theo fingerprint |
| `Services/InboxStore.cs` | Inbox thống nhất cho mọi nguồn nhận: metadata (người gửi/nguồn/thời điểm), thumbnail, phân loại ảnh/video/text, lưu trusted peers |
| `Services/FfmpegService.cs`, `Services/ImageCompat.cs` | ffprobe/ffmpeg (remux/transcode/thumbnail) + chuẩn hoá JPEG lỗi sampling cho iOS Photos |
| `Services/SendToHelper.cs`, `ShellExtension/` | *Send to* qua named-pipe IPC giữa các instance; menu chuột phải Explorer qua MSIX (C, `build-msix.ps1` tự tạo cert ký ở `obj/`) |
| `Services/Localization.cs`, `wwwroot/i18n.js` | 215 khoá dịch × 10 ngôn ngữ dùng chung bộ khoá; placeholder `{0}` (C#) và `{name}` (JS) |
| `Services/FirewallHelper.cs`, `TailscaleHelper.cs`, `FolderWatcherService.cs`, `JobQueueManager.cs`, `WebAssets.cs` | Rule Firewall (UAC), nhận diện địa chỉ LAN/Tailscale + QR, Hot Folder, hàng đợi chuyển đổi, trích `wwwroot` nhúng ra `%LOCALAPPDATA%` |
| `Models/` | `AppConfig`, `VideoPreset`, `VideoJob` |
| `wwwroot/` | Giao diện HTML/CSS/JS thuần (không build step, không CDN) — được nhúng `EmbeddedResource` vào EXE |
| `iOS/` | App iOS nhận video (Swift/Xcode) + bản Objective-C build trên Windows và cách tạo IPA |
| `Tests/` | Smoke test (loopback Kestrel, mô phỏng Firewall/UAC) + chế độ `--ui` mở WebView2 thật |

## Dữ liệu & cấu hình

- Mọi thứ ghi vào `%LOCALAPPDATA%\iSyncDrop` — `config.json` (Secret Key dạng rõ, **không chia sẻ**), `Library/library.db` + thumbnail, chứng chỉ TLS tự sinh `localsend.pfx`, bốn thư mục Outbox/Done/Inbox/HotFolder. EXE có thể nằm ở thư mục chỉ đọc.
- Giao diện nhúng được trích một lần vào `WebUI\<hash nội dung>` và tái dùng theo hash.

## Mô hình bảo mật ngắn gọn

Chi tiết trong [SECURITY.md](SECURITY.md). Điểm cần nhớ khi đóng góp: server HTTP là LAN/Tailscale, không phải Internet; mọi endpoint nhận file đều có giới hạn kích thước/số lượng và kiểm tra đường dẫn; LocalSend HTTPS kiểm tra fingerprint, HTTP chỉ dùng cho LAN tin cậy.

## Kiểm thử trước khi mở PR

```powershell
dotnet build -c Release
dotnet run -c Release --project Tests/Smoke.csproj            # chức năng (cần ffmpeg trong PATH để tạo fixture)
dotnet run -c Release --project Tests/Smoke.csproj -- --ui    # thêm UI/WebView2 thật
```

CI trên GitHub chạy đúng chuỗi này (kèm publish single-file) cho mọi PR.
