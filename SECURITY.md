# Chính sách bảo mật · Security Policy

## Báo cáo lỗ hổng

Vui lòng báo cáo riêng qua **GitHub Private Vulnerability Reporting**:
vào tab **Security** của repo → **Report a vulnerability**.
Đừng mở issue công khai cho lỗ hổng chưa được xử lý.

Xin kèm: phiên bản iSyncDrop, các bước tái hiện, tác động dự kiến
(rò dữ liệu / qua mặt xác thực / ghi file ngoài thư mục cho phép…).
Maintainer sẽ xác nhận trong vài ngày và thông báo khi bản vá phát hành.

## Phiên bản được hỗ trợ

Chỉ bản phát hành mới nhất trên [Releases](https://github.com/kukenitc2-lang/iSyncDrop/releases)
nhận bản vá bảo mật.

## Mô hình tin cậy — đọc trước khi dùng trên mạng lạ

iSyncDrop là công cụ **mạng cục bộ (LAN) / Tailscale**, không phải dịch vụ Internet:

- Máy chủ HTTP nội bộ (`LocalApiServer`) nghe trên mọi IPv4, bảo vệ bằng
  **Secret Key** lưu ở `%LOCALAPPDATA%\iSyncDrop\config.json` (định dạng rõ).
  HTTP gửi khoá và dữ liệu **không mã hoá** — chỉ dùng trong mạng tin cậy,
  không port-forward ra Internet.
- Chế độ **Kết nối nhanh bằng QR** tắt khoá tạm thời theo phiên; chỉ bật
  trong Wi-Fi tin cậy và tắt ngay khi xong.
- LocalSend dùng HTTPS với kiểm tra **dấu vân tay chứng chỉ**; chế độ HTTP
  chỉ tránh nhầm thiết bị, không chống giả mạo — chỉ dùng trên LAN tin cậy.
- EXE hiện phát hành **chưa ký số** (unsigned) nên Windows SmartScreen có thể
  cảnh báo lần đầu: tải từ GitHub Releases chính thức, đối chiếu
  `SHA256SUMS.txt`, rồi chọn *More info → Run anyway*.
- Chứng chỉ TLS của LocalSend (`.pfx`) và dữ liệu thư viện nằm trong
  `%LOCALAPPDATA%\iSyncDrop` — không chia sẻ thư mục này.
