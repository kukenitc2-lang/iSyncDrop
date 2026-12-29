# iSyncDrop · by HYDB

**Dùng Windows** — xem [hướng dẫn bản IPA](Windows/README.md). File IPA được biên dịch từ Receiver.m trong Windows. Phần dưới chỉ áp dụng cho phiên bản SwiftUI.

Dự án SwiftUI cho iPhone iOS 17 trở lên, dùng mạng LAN và Photos. Đây là mã nguồn chưa ký, cần Mac với Xcode và tài khoản Apple để chạy trên thiết bị.

1. Giải nén trên Mac. Mở iSyncDrop.xcodeproj bằng Xcode 15 trở lên tương thích với phiên bản iOS của máy.
2. Trong target iSyncDrop → Signing & Capabilities, chọn Team của bạn, bật Automatically manage signing. Đổi Bundle Identifier nếu com.hydb.iSyncDrop đã được sử dụng. Giữ URL scheme isyncdrophydb.
3. Ghép đôi iPhone với Xcode, chọn iPhone làm đích, bật Developer Mode nếu được yêu cầu. Bấm Run.
4. Trên PC chạy bản Windows có chữ by HYDB, bật Kết nối nhanh trên mạng tin cậy. Đưa một video thử vào Outbox qua hàng đợi.
5. Trên iPhone quét QR bằng Camera, chạm Mở app iSyncDrop đã cài. Hoặc nhập IPv4 LAN kèm cổng vào app. Kiểm tra địa chỉ, bấm Kiểm tra kết nối, cho phép truy cập mạng cục bộ.
6. Bấm Lưu tất cả vào Ảnh, cho phép thêm vào thư viện. Kiểm tra bản trong Ảnh và bản trên PC trong Done. Chế độ Tự nhận khi mở app kiểm tra mỗi 5 giây khi app ở tiền cảnh. Bật lại nếu app đã thoát hoặc có lỗi.
7. App chỉ nhận video từ IPv4 LAN riêng, dùng Kết nối nhanh không khóa. Địa chỉ được nhớ sau khi kết nối. Nếu IP đổi, quét lại QR. Không dùng trên mạng công cộng. Tắt Kết nối nhanh trên PC sau khi xong.

Tệp được tải tuần tự xuống thư mục tạm, kiểm tra kích thước và khả năng lưu trước khi gửi cho Photos. Sau khi Photos xác nhận thành công, app ghi dấu cục bộ và POST savedUrl về PC. Nếu xác nhận bị gián đoạn, app thử gửi lại xác nhận khi nhận lần sau với cùng phiên bản video. Hãy giữ ứng dụng trên màn hình cho tới khi hoàn tất. Không có cơ chế tự tải nền khi iPhone khóa màn hình.

Mã nguồn đã qua kiểm tra cú pháp trên Windows. Cần kiểm chứng build, ký và chạy bằng Xcode trên thiết bị thực.
