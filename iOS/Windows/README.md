# iSyncDrop by HYDB · iPhone từ Windows

Bản iSyncDrop-HYDB-arm64.ipa chứa ứng dụng UIKit viết bằng Objective-C, cho iPhone ARM64 từ iOS 15. Đã biên dịch và liên kết trên Windows bằng Clang và LLD. Đây là bản chưa ký, chưa thử trên thiết bị. Thư mục Windows là mã nguồn của IPA. Dự án SwiftUI ở thư mục cha là một cách xây dựng khác.

## Cài lên iPhone bằng Windows

1. Trên PC tải Sideloadly từ https://sideloadly.io/ và làm theo yêu cầu trình điều khiển Apple của phiên bản Windows. Kết nối iPhone bằng USB và xác nhận tin cậy trên điện thoại nếu được hỏi.
2. Chọn đúng iPhone trong Sideloadly, kéo iSyncDrop-HYDB-arm64.ipa vào ứng dụng. Dùng tài khoản Apple của bạn để ký và cài bằng Start. Tự nhập thông tin vào công cụ bạn tin cậy, không gửi thông tin đăng nhập trong chat.
3. Làm theo thông báo của iOS nếu cần xác nhận nhà phát triển trong Cài đặt → Cài đặt chung → VPN & Quản lý thiết bị hoặc bật Chế độ nhà phát triển trong Quyền riêng tư & bảo mật. Với Personal Team miễn phí, thời hạn hồ sơ thông thường là 7 ngày, sau đó cần ký lại.
4. Đóng bản iSyncDrop cũ bằng menu khay hệ thống khi không có tác vụ. Mở dist/iSyncDrop-HYDB/iSyncDrop.exe, kiểm tra có chữ by HYDB. Bật Kết nối nhanh trên mạng nội bộ tin cậy. Chế độ này cho phép các thiết bị khác cùng mạng con truy cập Outbox và gửi tệp vào Inbox. Tắt khi dùng xong.
5. Trên iPhone quét QR của PC, chọn Mở app iSyncDrop đã cài. Có thể nhập địa chỉ IP và cổng trực tiếp, ví dụ 192.168.1.147:5050. Bấm Kiểm tra kết nối, cho phép mạng cục bộ.
6. Thử một video ngắn. Chọn Lưu tất cả vào Ảnh, cho phép thêm vào thư viện. Đối chiếu Ảnh trên iPhone và Done trên PC. Bật Tự nhận video mới để kiểm tra mỗi 5 giây khi ứng dụng ở tiền cảnh. Không khóa màn hình trong lúc truyền. App giữ lại dấu xác nhận nếu PC mất kết nối sau khi lưu.

Ứng dụng chỉ nhận video, không yêu cầu đọc toàn bộ thư viện ảnh. Để gửi lên PC, dùng trang Safari của iSyncDrop. Cần bản máy chủ HYDB có bytes và savedUrl trong /api/list. Các bản cũ thiếu bước xác nhận lưu.

## Build lại

Giữ nguyên thư mục iOS cùng với Info.plist ở thư mục cha của Windows. Dùng Python 3.12 x64 trên Windows, mở PowerShell ở thư mục chứa iOS và chạy

```powershell
python iOS/Windows/build.py
```

Lần đầu cần Internet để tải compiler Zig/Clang, thư viện kiểm tra Mach-O LIEF, Pillow và linker LLD trong gói Rust chính thức. Công cụ được đặt trong obj, không cần cài Xcode. Script tạo giao diện liên kết tạm cho các framework hệ thống và chỉ đóng gói chương trình, Info.plist cùng hai biểu tượng trong IPA. Tệp xuất nằm tại dist/iSyncDrop-HYDB-arm64.ipa. Kiểm tra cấu trúc không thay thế kiểm thử trên iPhone.
