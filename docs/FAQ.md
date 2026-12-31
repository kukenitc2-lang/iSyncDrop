# FAQ & khắc phục sự cố · Troubleshooting

Các lỗi hay gặp nhất khi dùng iSyncDrop lần đầu — kiểm tra theo thứ tự dưới đây trước khi [mở issue](https://github.com/kukenitc2-lang/iSyncDrop/issues).

## 1. Mở EXE bị Windows SmartScreen cảnh báo

EXE phát hành hiện **chưa ký số** nên SmartScreen có thể chặn lần đầu. Tải bản chính thức từ [Releases](https://github.com/kukenitc2-lang/iSyncDrop/releases/latest), đối chiếu `SHA256SUMS.txt`, rồi chọn **More info → Run anyway**.

## 2. App báo thiếu Microsoft Edge WebView2 Runtime

Nhấn vào liên kết tải trong hộp thoại của app (hoặc tải **Evergreen Bootstrapper** từ Microsoft). Windows 11 thường có sẵn; Windows 10 có thể thiếu nếu chưa cài Edge mới. Cài xong mở lại app, không cần cài .NET.

## 3. Tab Chuyển đổi báo thiếu ffmpeg

Chuyển đổi video và tạo thumbnail cần `ffmpeg.exe` + `ffprobe.exe`: đặt **cạnh** `iSyncDrop.exe` hoặc thêm vào PATH (ví dụ `winget install Gyan.FFmpeg`). Thiếu ffmpeg thì gửi/nhận LocalSend và thư viện video vẫn dùng bình thường. ffmpeg **không** đóng kèm theo giấy phép MIT của repo.

## 4. Không tìm thấy iPhone trong bảng Thiết bị

- iPhone và PC phải **cùng một mạng LAN** (hoặc cùng mạng Tailscale) — mạng Wi-Fi khách thường chặn thiết bị nhìn thấy nhau.
- Trên iPhone, mở app LocalSend và cấp quyền **Mạng cục bộ**; để app mở khi nhận.
- Bấm **Tìm thiết bị** để quét lại (multicast UDP + cổng TCP 53317). Nếu Firewall/router chặn multicast, nhập IP thủ công dạng `192.168.1.10:53317`.
- Bật **Mở cổng ngay** trong Cài đặt nếu Windows Firewall chưa có rule cho cổng iSyncDrop.

## 5. iPhone đổi IP (DHCP) thì có phải chọn lại không?

Không, nếu thiết bị đã ở mục **Đã ghi nhớ**: app tự quét lại và nhận diện theo mã fingerprint, không theo IP. Nếu đổi chế độ mã hoá hoặc cài lại LocalSend thì kiểm tra và chọn lại thiết bị một lần.

## 6. Gửi qua QR/Kết nối nhanh không vào được bằng Safari

- Quét QR bằng Camera iPhone để mở Safari (không quét bằng app QR lạ).
- Đảm bảo đang ở mạng LAN tin cậy — Kết nối nhanh chỉ nên bật trong Wi-Fi nhà/công ty, và **tắt ngay khi xong** vì phiên này không cần khoá.
- Nếu Firewall chặn, vào **Cài đặt → Mở cổng ngay**.

## 7. Video gửi sang iPhone nhưng không thấy trong Ảnh

Tải về bằng Safari mới chỉ nằm trong **Tệp (Files)** — mở file rồi chọn **Chia sẻ → Lưu video**. Muốn vào thẳng Ảnh, dùng luồng **Phím tắt HYDB** trong hướng dẫn ở README chính, hoặc app iOS trong thư mục `iOS/`.

## 8. Ảnh gửi sang bị mờ/sai màu trong Photos

Đã xử lý ở v2.3.0 (`ImageCompat`): JPEG sai sampling do FFmpeg được chuẩn hoá trước khi gửi. Nếu vẫn gặp, gửi file lỗi vào issue để bổ sung trường hợp.

## 9. Dữ liệu/config nằm ở đâu? Xoá app thế nào?

Toàn bộ dữ liệu nằm ở `%LOCALAPPDATA%\iSyncDrop` (`config.json`, thư viện SQLite, thư mục Outbox/Done/Inbox/HotFolder, chứng chỉ LocalSend). Xoá app = xoá file EXE; xoá dữ liệu vĩnh viễn = xoá thư mục trên. **Không chia sẻ thư mục này** vì chứa Secret Key dạng rõ.

## 10. App chạy nền xuống khay hệ thống

Bấm dấu **X** chỉ thu nhỏ xuống khay. Nhấp phải biểu tượng khay → **Thoát** để dừng hẳn. Muốn mở lại, chạy EXE như bình thường.

Vẫn chưa được? Mở issue kèm: phiên bản iSyncDrop, Windows 10/11, thiết bị nhận, LAN hay Tailscale — và **che Secret Key** trong mọi ảnh chụp/log gửi đính kèm.
