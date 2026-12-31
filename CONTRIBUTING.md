# Đóng góp cho iSyncDrop · Contributing

Cảm ơn bạn muốn cải thiện iSyncDrop! Mọi đóng góp — báo lỗi, dịch thuật, test, tính năng — đều được hoan nghênh.

## Chuẩn bị môi trường

- Windows 10/11 x64, [.NET SDK 8](https://dotnet.microsoft.com/download/dotnet/8.0) trở lên.
- Không cần Node.js: giao diện là HTML/CSS/JS thuần trong `wwwroot/`, icon Lucide đã vendored sẵn.
- Muốn thử tính năng chuyển đổi video: đặt `ffmpeg.exe` + `ffprobe.exe` cạnh EXE hoặc trong PATH (ffmpeg **không** đóng kèm repo).

## Build & test

```powershell
dotnet build -c Release
dotnet run -c Release --project Tests/Smoke.csproj          # smoke test chức năng
dotnet run -c Release --project Tests/Smoke.csproj -- --ui  # thêm test UI (mở WebView2 thật)
dotnet publish iSyncDrop.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o dist/_single
```

App ghi cấu hình/dữ liệu vào `%LOCALAPPDATA%\iSyncDrop` — test dùng thư mục tạm nên không đụng dữ liệu thật của bạn.

## Quy ước commit

Dùng định dạng Conventional Commits, viết rõ lý do trong thân commit:

```
feat(localsend): nhận file qua LocalSendServer với PIN lockout

- Mô tả tính năng...
- Test: Smoke.csproj (liệt kê case mới)
```

Các `type` thường dùng: `feat`, `fix`, `docs`, `ci`, `test`, `refactor`, `perf`, `chore`.

## Gửi Pull Request

1. Fork repo, tạo nhánh từ `main` (ví dụ `feat/qr-timeout`).
2. Mỗi PR một việc; tính năng mới phải có smoke test tương ứng trong `Tests/Program.cs`.
3. Đảm bảo build + smoke test pass; cập nhật `CHANGELOG.md` mục `[Unreleased]` và chuỗi dịch nếu thêm khoá i18n (đủ 10 ngôn ngữ, giữ nguyên placeholder `{0}`/`{name}`).
4. Mô tả PR theo mẫu: **vấn đề → thay đổi → cách test → ảnh chụp màn hình** (nếu có UI).
5. Không commit: secret, chứng chỉ (`.pfx`/`.cer`), file build (`bin/`, `obj/`, `dist/`), `config.json`. Cert tự ký cho ShellExtension được tạo ở `obj/msix-cert/` (xem `ShellExtension/build-msix.ps1`).

## Báo lỗi & bảo mật

- Lỗi thông thường: mở [Issue](https://github.com/kukenitc2-lang/iSyncDrop/issues) theo mẫu.
- Lỗ hổng bảo mật: **đừng mở issue công khai** — xem `SECURITY.md`.

## Ứng xử

Repo áp dụng [Contributor Covenant Code of Conduct](CODE_OF_CONDUCT.md). Hãy tử tế, tập trung vào kỹ thuật, tôn trọng maintainer và người dùng ở mọi trình độ.

## Dịch thuật

Khoá dịch nằm ở hai nơi dùng chung bộ khoá: `wwwroot/i18n.js` (215 khoá × 10 ngôn ngữ) và `Services/Localization.cs` (`be.*` cho backend). Thêm khoá phải thêm đủ 10 ngôn ngữ; smoke test sẽ báo nếu thiếu.
