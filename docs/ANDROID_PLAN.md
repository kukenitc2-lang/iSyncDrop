# Kế hoạch phát triển ứng dụng Android đồng hành · Android companion plan

**Trạng thái:** Lập plan ngày 31/12/2026; **MVP Phase A1 đã có code** trong thư mục [`android/`](../android/) (Kotlin/Compose: kết nối QR/IP, nhận video lưu MediaStore, gửi lên PC qua photo picker + Share sheet, tự kiểm tra 5 giây ở tiền cảnh) — đã build `assembleDebug` + unit test pass ở máy dev, đang chờ CI GitHub (`android.yml`) và nghiệm thu trên **máy Android thật** (T-020/T-023–T-026 ở Review). Phase A2/A3 vẫn ở Backlog trong [`PROJECT_BOARD.md`](PROJECT_BOARD.md).
**Mục tiêu:** Cho điện thoại Android một app đồng hành ngang tầm app iOS hiện có: nhận video từ PC về thư viện, gửi ảnh/video lên PC, và xa hơn là giao tiếp trực tiếp bằng giao thức LocalSend — trong khi **không phá vỡ** bản Windows/iOS hiện hành.

## 1. Vì sao làm được ngay: nền tảng sẵn có

| Nền tảng sẵn có | Bằng chứng trong repo | Ý nghĩa cho Android |
|---|---|---|
| HTTP API dùng chung mọi hệ điều hành | `Services/LocalApiServer.cs`: `GET /api/ping`, `GET /api/list`, `GET /api/file/{name}`, `GET /api/latest`, `POST /api/upload`, `POST /api/saved/{fileName}`; xác thực bằng header `X-Secret-Key` hoặc phiên Kết nối nhanh QR không khóa | App Android dùng lại nguyên xi, phía Windows **không cần sửa** ở mức MVP |
| Giao thức LocalSend phía PC đã hoàn chỉnh 2 chiều | `Services/LocalSendServer.cs` (nhận: duyệt/tin cậy theo fingerprint, PIN lockout, giới hạn 8 GiB/file, 200 file/phiên, session TTL 2 h) + `Services/LocalSendClient.cs` (gửi) | Điện thoại Android cài LocalSend chính thức là gửi/nhận với PC **ngay hôm nay**, không cần app riêng |
| Trang web cho điện thoại | `wwwroot/phone.html` | Android Chrome mở QR là dùng được luồng tải lên/xuống cơ bản |
| Mẫu app di động gọn | `iOS/iSyncDrop.swift` (~11 KB, 1 file) + `iOS/Windows/Receiver.m` (~15 KB): quét QR, nhập IP, tải tuần tự, lưu thư viện, báo đã lưu, tự kiểm tra mỗi 5 giây ở tiền cảnh | MVP Android mô phỏng đúng mẫu này, quy mô tương đương |

## 2. Lựa chọn công nghệ (đề xuất, chốt ở thẻ T-021)

- **Kotlin + Jetpack Compose, native Android** (đề xuất): truy cập MediaStore/Photo Picker/Share sheet chuẩn nhất, APK nhẹ, ngang triết lý với app iOS native hiện tại. Thư mục dự kiến: `android/` (Gradle project độc lập, không đụng solution .NET).
- **HTTP client:** OkHttp (trưởng thành, hỗ trợ multipart + tải tuần tự dễ kiểm soát dung lượng).
- **Quét QR:** ML Kit Barcode Scanning (model nhúng, offline) qua CameraX.
- **Cấu hình:** DataStore — nhớ địa chỉ PC/Secret Key như app iOS; Secret Key cân nhắc bọc bằng Android Keystore ở Phase A2.
- **minSdk 26 (Android 8.0)**, targetSdk mới nhất tại thời điểm build — phủ gần như toàn bộ máy đang dùng, đồng thời có MediaStore scoped storage từ Android 10.
- Phương án thay thế đã cân nhắc: **.NET MAUI** (giữ một ngôn ngữ C# nhưng phải qua plugin ảnh/thư viện, APK nặng hơn) và **Flutter** (gộp được cả iOS nhưng là refactor lớn thay app Swift/ObjC hiện có) — cả hai không chọn cho MVP; Flutter có thể xét lại khi muốn hợp nhất iOS+Android.

## 3. Luồng người dùng mục tiêu (MVP)

1. Mở app → quét QR trên PC (hoặc nhập tay IPv4:cổng) → app gọi `/api/ping` kiểm tra kết nối, nhớ địa chỉ như app iOS.
2. Màn hình chính liệt kê video chờ trong Outbox của PC (tên, dung lượng, thumbnail khi tải được) — giống `/api/list` của iOS.
3. Bấm **Lưu tất cả**: tải tuần tự → lưu vào thư viện qua MediaStore (thư mục Movies/iSyncDrop hoặc DCIM) → thành công mới `POST /api/saved/...` để PC chuyển file sang Done đúng logic `consume` hiện tại. Bị gián đoạn thì giữ nguyên trạng như iOS (kiểm tra thư viện trước khi tải lại, tránh trùng).
4. Từ app khác bấm **Chia sẻ → iSyncDrop**, hoặc trong app chọn ảnh/video bằng **system photo picker** → upload lên PC vào Inbox qua `/api/upload` (multipart trường `file`, kèm `X-Secret-Key` khi không ở phiên Kết nối nhanh).
5. Trong khi app mở, tự kiểm tra video mới mỗi 5 giây (đúng cơ chế iOS, không chạy nền) + thông báo trong app khi có file mới.

## 4. Các phase & thẻ việc

Chủ sở hữu theo qui trình đội: `@uiux` (màn hình/luồng) → `@dev` (code) → `@security` + `@tester` (rà chéo) → `@qa` (nghiệm thu máy thật) → `@director` đóng thẻ. Chi tiết trạng thái ở [`PROJECT_BOARD.md`](PROJECT_BOARD.md).

### Phase A0 — Kiểm chứng liên thông sẵn có (không viết app)

- **T-020 · @qa** — Test liên thông Android thật với PC: (a) LocalSend chính thức gửi→PC (duyệt, tin cậy, PIN sai/khóa), PC gửi→Android; (b) quét QR mở `phone.html` trên Chrome: tải xuống, upload từ thư viện. Ghi kết quả + lỗi Chrome/Android khác Safari vào plan này. *Checkpoint A0: checklist liên thông ký duyệt, không lỗi chặn.*

### Phase A1 — MVP app Android đồng hành

- **T-021 · @dev** — Dựng khung `android/` Kotlin/Compose: cấu trúc module, `minSdk 26`, CI `android.yml` (build + lint + unit test trên GitHub Actions), `.gitignore` cho Gradle/keystore. Chốt các quyết định ở §6. *AC: `./gradlew assembleDebug` xanh trên CI, APK mở được trên máy thật/emulator.*
- **T-022 · @dev** — Kết nối PC: quét QR (ML Kit/CameraX) + nhập tay IPv4:cổng, gọi `/api/ping`, nhớ địa chỉ, xử lý phiên Kết nối nhanh không khóa và header `X-Secret-Key` khi có khóa; thông báo lỗi mạng dễ hiểu. *AC: kết nối thành công cả 2 chế độ trên máy thật.*
- **T-023 · @dev + @tester** — Nhận & lưu: liệt kê `/api/list`, tải tuần tự có kiểm tra dung lượng/thiếu dung lượng, lưu MediaStore, `POST savedUrl` chỉ sau khi lưu thành công; chống trùng khi xác nhận gián đoạn (theo logic iOS). *AC: lưu xong video hiện trong thư viện Android và biến mất khỏi Outbox ở PC (chuyển Done) khi consume.*
- **T-024 · @dev** — Gửi lên PC: system photo picker + Share sheet (`ACTION_SEND`/`ACTION_SEND_MULTIPLE`), upload multipart qua `/api/upload` kèm tiến độ; giới hạn theo phía server (8 GiB). *AC: ảnh/video từ cả 2 đường trên đều vào Inbox của PC.*
- **T-025 · @dev** — Tự nhận khi mở app: kiểm tra mỗi 5 giây ở tiền cảnh như iOS, thông báo trong app, không chạy nền. *AC: mở app → phát hiện video mới trong ≤ 1 chu kỳ kiểm tra.*
- **T-026 · @uiux + @dev** — Hoàn thiện MVP: chuỗi VI/EN trước (các ngôn ngữ còn lại theo sau), xử lý quyền Android hiện đại (photo picker không cần quyền đọc thư viện; thông báo; camera cho QR), README trong `android/` + mục Android trong README chính. *Checkpoint A1: luồng gửi–nhận trọn vẹn máy thật ↔ PC, không cần LocalSend chính thức.*

### Phase A2 — Tính ngang tầm LocalSend trong app (sau MVP)

- **T-027 · @dev** — Tự dò thiết bị: multicast UDP `224.0.0.167` (cần WifiManager multicast lock) + register TCP 53317, khớp giao thức với `LocalSendClient.cs` phía PC.
- **T-028 · @dev + @security** — Gửi trực tiếp: HTTPS với chứng chỉ tự ký, **ghim fingerprint** (callback xác minh như phía PC), HTTP chỉ trên LAN tin cậy kèm cảnh báo UI.
- **T-029 · @dev** — Nhận trực tiếp: foreground service (Android 14+ phải khai báo loại `dataSync` + chính sách Play), duyệt/tin cậy/PIN tương đương spec của `LocalSendServer.cs` (lockout 5 lần/5 phút, max 8 GiB/file, 200 file/phiên, TTL 2 h).
- **T-030 · @security** — Audit quyền & bảo mật app: bảng quyền theo phiên bản Android, cleartext HTTP chỉ trong LAN (network security config), lưu Secret Key bằng Keystore, không analytics/tracking. *Checkpoint A2: liên thông 2 chiều với LocalSend chính thức qua lại được, security review không finding High.*

### Phase A3 — Phát hành

- **T-031 · @dev + @qa** — Đóng gói: APK/AAB ký bằng keystore riêng của maintainer (**keystore không bao giờ vào git**), đính kèm GitHub Release + `SHA256SUMS` như bản Windows; bổ sung metadata F-Droid; Play Store chỉ khi đủ điều kiện khai báo (foreground service, data safety). *Checkpoint A3: người lạ tải APK từ Release, cài và dùng được theo README.*

## 5. Rủi ro & giảm thiểu

| Rủi ro | Mức | Giảm thiểu |
|---|---|---|
| Android scoped storage (10+) chặn ghi thư viện tùy tiện | Trung bình | Ghi qua MediaStore (`RELATIVE_PATH`) — không cần quyền ghi; đọc ảnh qua system photo picker |
| Quyền đọc ảnh/video Android 13+ (READ_MEDIA_*) | Trung bình | Không xin quyền đọc toàn thư viện ở MVP: dùng photo picker + share sheet |
| Hệ thống/OEM (Xiaomi, Samsung…) giết tiến trình nền | Trung bình | MVP tự nhận **chỉ ở tiền cảnh** như iOS (đã ghi rõ vào hướng dẫn); Phase A2 mới dùng foreground service kèm thông báo thường trực |
| Android 14+ khai báo foreground service + Play policy | Trung bình | Chỉ đặt ở A2; phát hành sideload/F-Droid trước, Play sau khi hoàn tất khai báo |
| Chứng chỉ tự ký của LocalSend không được Android tin mặc định | Trung bình | Ghim fingerprint tường minh (mô hình sẵn có ở phía PC), không tắt xác thực TLS |
| HTTP LAN truyền Secret Key không mã hóa | Trung bình | Chỉ dùng LAN/Tailscale như tài liệu hiện tại; không port-forward; Phase A2 chuyển dần sang HTTPS |
| Lộ keystore ký APK vào git | Cao | `.gitignore` khóa `*.keystore/*.jks` ngay từ T-021; keystore chỉ ở máy maintainer |

## 6. Quyết định mở (chốt ở T-021 trước khi code)

1. Tên hiển thị & package id Android (đề xuất: app name "iSyncDrop", namespace `com.hydb.isyncdrop` — kiểm tra trùng trên Play khi phát hành Play).
2. Giữ Kotlin native như đề xuất, hay đổi sang .NET MAUI/Flutter (nêu lý do nếu đổi).
3. Phát hành MVP qua GitHub Releases (APK sideload) trước — đã thống nhất sơ bộ — hay chờ Play.
4. Ngôn ngữ MVP: VI + EN trước, 9 ngôn ngữ còn lại theo sau như lộ trình i18n của Windows.

## 7. Mốc dự kiến (ước lượng, phụ thuộc thời gian maintainer)

- **M1 — MVP đồng hành (A0+A1):** app nhận/gửi qua API của PC, thay được vai trò app iOS trên Android.
- **M2 — Ngang tầm LocalSend (A2):** app tự nói chuyện trực tiếp với mọi app LocalSend, không cần PC chủ động.
- **M3 — Phát hành rộng (A3):** APK trên GitHub Releases + F-Droid, Play khi đủ điều kiện chính sách.

Windows và iOS **không bị ảnh hưởng** trong cả 3 mốc: MVP chỉ thêm client nói chuyện với API sẵn có; các thay đổi phía PC (nếu có, ví dụ tinh chỉnh `phone.html` cho Chrome) phải giữ nguyên hành vi với Safari/iOS và có smoke test kèm theo.
