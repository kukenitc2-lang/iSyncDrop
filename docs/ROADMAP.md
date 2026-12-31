# Lộ trình phát triển · Roadmap

Định hướng công khai của iSyncDrop — thứ tự có thể thay đổi theo đóng góp của cộng đồng (xem [board điều phối](PROJECT_BOARD.md) cho chi tiết từng thẻ việc).

## Đã phát hành

- **v2.1.0** — Portable single-file EXE, tự quét/ghi nhớ thiết bị LocalSend, thư viện video, chuyển đổi iOS, Hot Folder, nhận qua QR/Shortcuts.
- **v2.2.0** — Đa ngôn ngữ 10 thứ tiếng.
- **v2.3.0** — Nhận file trực tiếp trên PC qua LocalSendServer (duyệt/tin cậy/PIN), Inbox thống nhất, sửa JPEG cho iOS Photos, *Send to* + menu Explorer (MSIX); mở mã nguồn MIT với CI/Release tự động.

## Hướng tiếp theo

1. **Ứng dụng Android đồng hành (MVP đã có code, chờ test máy thật)** — app Kotlin/Compose trong `android/`: quét QR, nhận video về thư viện, gửi ảnh/video lên PC, tự kiểm tra file mới; tiến tới nói chuyện LocalSend trực tiếp trong app (Phase A2). Chi tiết: [docs/ANDROID_PLAN.md](ANDROID_PLAN.md) (thẻ T-020…T-031 trong board). Android hiện dùng được ngay qua LocalSend chính thức và trang QR trên Chrome.
2. **Giảm rào cản người mới** — onboarding lần đầu chạy trong app, tách tài liệu EN/VI gọn hơn, thêm GIF/screenshot cho các luồng QR và Shortcuts.
3. **Bảo mật & ký số** — đánh giá DPAPI cho Secret Key; phát hành EXE có chữ ký (Azure Trusted Signing) khi cộng đồng đủ lớn để hết cảnh báo SmartScreen.
4. **Hoàn thiện nhận/gửi đa nền tảng** — test liên thông LocalSend thật với iPhone/Android/Windows cho mọi chế độ (duyệt, tin cậy, PIN) — thẻ T-018/T-020; cải tiến app iOS trong `iOS/`.
5. **Cộng đồng** — bật Discussions, gắn nhãn `good first issue`, giữ Release Notes tự sinh phân loại theo tính năng/sửa lỗi.

Bạn muốn đóng góp một hạng mục? Mở issue trao đổi trước để tránh trùng lặp — xem [CONTRIBUTING.md](../CONTRIBUTING.md).
