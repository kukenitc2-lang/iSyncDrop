# iSyncDrop for Android (companion app)

Ứng dụng Android đồng hành cho iSyncDrop trên Windows — hiện thực **MVP (Phase A1)** trong [`../docs/ANDROID_PLAN.md`](../docs/ANDROID_PLAN.md): quét QR/nhập địa chỉ PC, nhận video từ Outbox của PC về thư viện (Movies/iSyncDrop), gửi ảnh/video lên Inbox của PC, tự kiểm tra file mới mỗi 5 giây khi app đang mở.

Yêu cầu: Android 8.0+ (minSdk 26). Điện thoại và PC phải cùng mạng LAN/Tailscale tin cậy — xem cảnh báo bảo mật ở [`../SECURITY.md`](../SECURITY.md). App dùng lại HTTP API của bản Windows (`/api/ping`, `/api/list`, `/api/file`, `/api/saved`, `/api/upload`), header `X-Secret-Key` hoặc phiên Kết nối nhanh QR không khóa giống app iOS.

## Build

Cần JDK 17+ và Android SDK (platform 35). Cách nhanh nhất: mở thư mục này bằng Android Studio và bấm Run, hoặc từ dòng lệnh:

```powershell
# Windows (đặt ANDROID_HOME tới SDK của bạn):
$env:JAVA_HOME = "<jdk-17>"
.\gradlew.bat assembleDebug
.\gradlew.bat testDebugUnitTest
```

APK debug nằm ở `app/build/outputs/apk/debug/app-debug.apk` — chép vào điện thoại và cài trực tiếp (cho phép cài từ nguồn không xác định khi được hỏi). Khi phát hành qua GitHub Release sẽ dùng bản ký riêng; keystore **không bao giờ** nằm trong git (xem `.gitignore`).

## Những gì chưa có (theo plan)

- Giao tiếp LocalSend trực tiếp trong app (tự dò thiết bị, HTTPS ghim fingerprint, nhận nền bằng foreground service) là Phase A2 (thẻ T-027…T-030).
- Secret Key hiện lưu trong SharedPreferences của app (chỉ trên máy này, không đồng bộ) — sẽ bọc bằng Android Keystore ở Phase A2.
- Giao diện MVP: tiếng Việt + English; các ngôn ngữ còn lại theo sau.
