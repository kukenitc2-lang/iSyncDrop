# iSyncDrop · by HYDB

[![CI](https://github.com/kukenitc2-lang/iSyncDrop/actions/workflows/ci.yml/badge.svg)](https://github.com/kukenitc2-lang/iSyncDrop/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
[![Latest release](https://img.shields.io/github/v/release/kukenitc2-lang/iSyncDrop)](https://github.com/kukenitc2-lang/iSyncDrop/releases/latest)
[![Total downloads](https://img.shields.io/github/downloads/kukenitc2-lang/iSyncDrop/total)](https://github.com/kukenitc2-lang/iSyncDrop/releases)

> **English:** iSyncDrop is a portable Windows app (single EXE, no install) to send and receive videos/files between your PC and iPhone/Android via [LocalSend](https://localsend.org) on LAN/Tailscale — with a video library, iOS-ready H.264 conversion (ffmpeg), QR/Shortcuts receive flow, a Windows *Send to* shortcut and Explorer context menu. Ten UI languages included. Downloads: [Releases](https://github.com/kukenitc2-lang/iSyncDrop/releases/latest) · Contributing: [CONTRIBUTING.md](CONTRIBUTING.md) · Changelog: [CHANGELOG.md](CHANGELOG.md) · Security: [SECURITY.md](SECURITY.md)

**iSyncDrop** là ứng dụng Windows giúp gửi – nhận video giữa PC với iPhone (hoặc thiết bị khác chạy LocalSend) trong cùng mạng LAN/Tailscale, quản lý thư viện video, chuyển đổi video cho iOS và nhận video từ iPhone về Ảnh qua mã QR hoặc Phím tắt.

![Giao diện Thư viện iSyncDrop](docs/screenshots/main.png)

## Tính năng nổi bật

- **Gửi video qua LocalSend (PC → iPhone/thiết bị)**: tự quét thiết bị trên LAN bằng multicast UDP + TCP 53317, chọn máy nhận hoặc nhập IP thủ công; ưu tiên HTTPS có kiểm tra dấu vân tay chứng chỉ, hỗ trợ HTTP cho LAN tin cậy.
- **Tự quét và kết nối lại theo ghi nhớ**: app tự quét khi mở hoặc khi đổi mạng, nhớ tối đa 20 thiết bị theo mã nhận dạng (fingerprint) trong SQLite và tự chọn lại đúng máy kể cả khi DHCP đổi IP. Bảng **Thiết bị** chia mục *Trên mạng* / *Đã ghi nhớ*, có nút xóa khỏi ghi nhớ.
- **Thư viện video**: ảnh thu nhỏ, thời lượng, độ phân giải, tìm kiếm, lọc *Chờ gửi / Đã gửi / Cần kiểm tra*, lịch sử từng lượt gửi, gửi lại không encode lại.
- **Chuyển đổi video cho iOS**: remux H.264/AAC khi tệp đã đạt chuẩn; chuyển mã H.264 High@4.1 + AAC, MP4 faststart khi cần; preset iOS, 9:16, 16:9, 4:5, 1:1; nền mờ / cắt đầy / viền đen; NVENC hoặc x264; nén nhẹ CRF 23.
- **Nhận video từ iPhone**: máy chủ HTTP nội bộ có Secret Key, trang web tối ưu cho Safari, *Kết nối nhanh* bằng QR không cần khóa (tự tắt), Phím tắt iOS (Shortcuts) và app iOS riêng (mã nguồn trong `iOS/`).
- **Android**: điện thoại dùng ngay với app LocalSend chính thức (gửi/nhận hai chiều với PC) và trang QR trên Chrome; ngoài ra đã có **app Android đồng hành (MVP)** bằng Kotlin/Compose trong thư mục `android/` — quét QR, nhận video về thư viện, gửi ảnh/video lên PC — đang chờ kiểm thử máy thật, và sẽ nói LocalSend trực tiếp trong app ở phase sau. Xem [docs/ANDROID_PLAN.md](docs/ANDROID_PLAN.md).
- **Tự động hóa**: Hot Folder tự chuyển đổi video mới, tự gửi video vừa chuyển đổi, khởi động cùng Windows, chạy ẩn xuống khay hệ thống.
- **Portable một tệp EXE**: self-contained .NET 8 + ASP.NET Core + giao diện web nhúng sẵn (chạy offline, không CDN); cấu hình và dữ liệu nằm ở `%LOCALAPPDATA%\iSyncDrop`.
- **Đa ngôn ngữ (10 ngôn ngữ)**: Tiếng Việt (mặc định), English, 简体中文, Español, Français, Deutsch, Português, Русский, 日本語, 한국어. Đổi ngay trong **Cài đặt → Ngôn ngữ**; lựa chọn lưu vào `config.json` và áp dụng cho cả giao diện lẫn thông báo/hộp thoại Windows.

![Bảng Thiết bị LocalSend](docs/screenshots/devices.png)

## Tải và chạy nhanh

1. Tải **`iSyncDrop.exe`** tại [Releases](https://github.com/kukenitc2-lang/iSyncDrop/releases/latest).
2. Chép sang máy Windows 10/11 x64 bất kỳ và chạy trực tiếp — không cần cài .NET Runtime, không cần DLL hay thư mục đi kèm.
3. Mở LocalSend trên iPhone cùng Wi-Fi: app tự quét và kết nối lại thiết bị đã ghi nhớ (lần đầu bấm **Tìm thiết bị** để chọn máy).

### Yêu cầu

| Thành phần | Bắt buộc | Ghi chú |
| --- | --- | --- |
| Windows 10/11 x64 | Có | Chạy bằng tài khoản người dùng thường |
| Microsoft Edge WebView2 Runtime | Có | Windows 11 có sẵn; app hiện hộp thoại kèm liên kết tải nếu thiếu |
| `ffmpeg.exe` + `ffprobe.exe` | Không | Chỉ cần khi chuyển đổi video / tạo ảnh thu nhỏ; đặt cạnh EXE hoặc trong PATH |
| LocalSend trên iPhone/điện thoại | Không | Cần cho tính năng gửi qua LocalSend, cùng mạng LAN hoặc Tailscale |
| Tailscale | Không | Tuỳ chọn, dùng cho Phím tắt/URL qua Tailscale |

> Bản EXE chưa ký số nên Windows SmartScreen có thể cảnh báo lần đầu — chọn *More info → Run anyway*.

## Cấu trúc mã nguồn

| Đường dẫn | Vai trò |
| --- | --- |
| `Program.cs`, `MainForm.cs` | Khởi động, cửa sổ WinForms + WebView2, cầu nối message với giao diện |
| `Services/LocalSendClient.cs` | Quét LocalSend (multicast UDP + register TCP 53317), xác minh, gửi video |
| `Services/MediaLibrary.cs` | SQLite thư viện, lịch sử gửi, hàng đợi gửi, danh sách thiết bị ghi nhớ |
| `Services/LocalApiServer.cs` | Máy chủ HTTP (ping/list/file/upload), Kết nối nhanh QR |
| `Services/FfmpegService.cs` | ffprobe/ffmpeg: remux, chuyển mã theo preset |
| `Services/FirewallHelper.cs`, `TailscaleHelper.cs`, `JobQueueManager.cs`, `FolderWatcherService.cs`, `WebAssets.cs` | Windows Firewall, địa chỉ LAN/Tailscale + QR, hàng đợi chuyển đổi, Hot Folder, trích giao diện nhúng |
| `Services/Localization.cs`, `wwwroot/i18n.js` | Bộ từ điển 10 ngôn ngữ cho backend và giao diện (sinh từ cùng một bảng khóa) |
| `Models/` | `AppConfig`, `VideoPreset`, `VideoJob` |
| `wwwroot/` | Giao diện HTML/CSS/JS; Lucide cục bộ ở `wwwroot/vendor` |
| `iOS/` | App iOS (Swift + bản Objective-C build trên Windows) và hướng dẫn tạo IPA |
| `Tests/` | Smoke test chức năng và UI tự động |
| `iSyncDrop.csproj`, `app.ico`, `app.manifest` | Cấu hình build, biểu tượng, manifest |

## Build từ mã nguồn

Cần SDK .NET 8 hoặc mới hơn trên Windows x64. Không cần Node.js: giao diện dùng CSS/JS thuần, biểu tượng Lucide đặt sẵn trong `wwwroot/vendor` và toàn bộ `wwwroot/**` được nhúng làm EmbeddedResource vào EXE.

```powershell
dotnet build -c Release
dotnet run -c Release --project Tests/Smoke.csproj
dotnet run -c Release --project Tests/Smoke.csproj -- --ui
dotnet publish iSyncDrop.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o dist/_single
```

Sau khi publish, thư mục `dist/_single` chỉ chứa đúng một tệp `iSyncDrop.exe` — chép tệp này đi bất kỳ đâu là chạy được (máy khác cần WebView2 Runtime; ffmpeg chỉ cần khi chuyển đổi video). Giao diện được trích một lần vào `%LOCALAPPDATA%\iSyncDrop\WebUI\<hash nội dung>` khi chạy.

## Hướng dẫn sử dụng chi tiết

### LocalSend và thư viện video

1. Mở LocalSend trên iPhone, cấp quyền Mạng cục bộ và kết nối cùng mạng với PC. Để ứng dụng mở trong lúc nhận. Không cần cài LocalSend trên Windows, không cần bật máy chủ Start hay Kết nối nhanh.
2. Khi mở ứng dụng (và mỗi khi địa chỉ mạng thay đổi), app tự quét thiết bị LocalSend trên mạng LAN rồi kết nối lại thiết bị đã ghi nhớ. Bấm **Tìm thiết bị** (hoặc **Thiết bị** khi đã chọn máy) để quét lại và mở bảng Thiết bị: máy đang online nằm ở mục **Trên mạng**, các máy đã dùng trước đây nằm ở mục **Đã ghi nhớ**. Đối chiếu tên và IP rồi chọn máy nhận. Nếu không tìm thấy, nhập IPv4 của iPhone, có thể kèm cổng, ví dụ `192.168.1.10:53317`. Nếu thiết bị yêu cầu PIN, nhập tại bảng Thiết bị cho lượt gửi thủ công. PIN không lưu vào SQLite.
3. App nhớ thiết bị theo mã nhận dạng (không chỉ theo IP) và kiểm tra lại mã nhận dạng trước khi gửi. Nếu DHCP đổi IP, app tự quét LAN và chọn lại đúng máy đã ghi nhớ theo mã nhận dạng cùng chế độ mã hóa; nếu máy đang tắt, thiết bị vẫn được giữ trong **Đã ghi nhớ** để chọn lại. Nút **✕** cạnh máy trong **Đã ghi nhớ** xóa máy khỏi danh sách. Nếu thay đổi chế độ mã hóa hoặc cài lại LocalSend, kiểm tra và chọn lại máy. HTTPS kiểm tra dấu vân tay của chứng chỉ đã chọn. Với HTTP, mã nhận dạng chỉ tránh nhầm thiết bị và không chống giả mạo. Chỉ dùng HTTP trên LAN tin cậy.
4. **Thêm video** cho phép chọn file từ PC. Vào **Chuyển đổi** để đặt preset hoặc kéo thả. Thư viện tự nhận video chuyển đổi xong. Nếu chép MP4 thủ công vào Outbox hoặc Done, bấm **Quét lại**. **Tự gửi video mới** chỉ áp dụng trong phiên hiện tại, bao gồm Hot Folder, không tự gửi các file có sẵn. Chế độ này tắt sau khi thoát hoặc chọn lại thiết bị.
5. Chọn **Gửi** trên một thẻ hoặc đánh dấu nhiều video chờ gửi rồi bấm **Gửi đã chọn**. Các tệp được gửi lần lượt, độc lập với FFmpeg. Khi LocalSend trả về thành công, app chuyển tệp sang Done. Nếu muốn lưu vào Ảnh, chọn Save to Gallery và cấp quyền tương ứng trên iPhone. Trạng thái Đã gửi xác nhận truyền file, không xác nhận Photos.
6. Trong **Đã gửi**, tìm theo tên tệp hoặc thiết bị. Bấm **Chi tiết** để xem từng lượt thành công và tìm file trong Explorer. **Gửi lại** dùng bản MP4 trong Done, không encode lại. **Cần kiểm tra** lọc lỗi, phiên bị hủy, gián đoạn hoặc file đã mất. Sau khi đứt mạng, kiểm tra iPhone trước khi chủ động gửi lại. Thư viện không tự phát lại phiên cũ.

Lịch sử lưu tại `%LOCALAPPDATA%\iSyncDrop\Library\library.db` cùng thư mục ảnh thu nhỏ, danh sách thiết bị đã ghi nhớ và khóa nhận dạng thiết bị. Cấu hình lưu tại `%LOCALAPPDATA%\iSyncDrop\config.json` (không ghi cạnh EXE). Không chia sẻ thư mục này. Video có sẵn trong Done trước khi tích hợp được ghi là **Trong Done**, không tự suy đoán đã gửi cho ai. Thư viện chỉ ghi lịch sử xác nhận từ lúc dùng bản này.

Tìm tự động dùng multicast UDP và đăng ký TCP trên cổng 53317 trong thời gian tìm kiếm. Nếu mạng hoặc Firewall chặn tìm thiết bị, dùng IP trực tiếp. Không cần mở thêm cổng Internet. Tài liệu giao thức tại https://github.com/localsend/protocol.

### Nhận cả hàng đợi vào Ảnh từ Safari

Sau khi quét QR, chọn **Thiết lập Phím tắt HYDB lần đầu** trên iPhone. Tạo một Phím tắt có tên chính xác **HYDB**. Bật nhận đầu vào văn bản trong bảng chia sẻ để có biến Đầu vào phím tắt. Mỗi lần bấm **Lưu tất cả qua Phím tắt**, Safari chuyển địa chỉ PC hiện tại vào biến này. Không cần nhập IP tĩnh. Dùng biến của Phím tắt tại các vị trí có ngoặc vuông.

1. Đặt biến **PC** bằng **Đầu vào phím tắt**.
2. **Lấy nội dung của URL** với GET cho `[PC]/api/list`.
3. **Lặp lại với từng mục** trong danh sách.
4. Trong vòng lặp, **Lấy giá trị từ điển** với khóa `downloadUrl` từ **Mục lặp lại**. Đặt biến **Video** bằng kết quả.
5. **Lấy nội dung của URL** với GET cho `[PC][Video]`. **Lưu vào album ảnh** với đầu vào là video vừa nhận.
6. Sau khi lưu thành công, lấy giá trị từ điển `savedUrl` từ **Mục lặp lại** ban đầu. Đặt biến **ĐãLưu** bằng kết quả.
7. **Lấy nội dung của URL** với POST cho `[PC][ĐãLưu]`. Không cần trường dữ liệu. Kết thúc vòng lặp.

Không thêm `consume=true` vào luồng này. PC chuyển mỗi tệp sang Done khi nhận POST. Nếu mất mạng sau khi lưu, kiểm tra Ảnh trước khi chạy lại Phím tắt để tránh bản trùng. iOS có thể hỏi quyền mở Phím tắt, truy cập mạng và thêm vào Ảnh. Nút **Tải về** vẫn dùng được cho từng tệp nếu chưa tạo Phím tắt.

App iOS riêng nằm trong gói mã nguồn Xcode **iSyncDrop-HYDB-iOS.zip**. Sau khi cài trên iPhone, quét QR và dùng **Mở app iSyncDrop đã cài**. Bật **Tự nhận khi mở app** để tìm video mới mỗi 5 giây khi đang mở app. App iOS chỉ nhận video, gửi lên PC qua Safari hoặc Phím tắt 2 bên dưới.

### Kết nối nhanh bằng mã QR

1. Cho iPhone và PC vào cùng mạng nội bộ tin cậy. PC có thể dùng Ethernet. Nếu đây là mạng khách, bộ phát có thể chặn kết nối giữa các thiết bị.
2. Mở **Kết nối nhanh** ở thanh trên cùng. Kiểm tra địa chỉ LAN và chọn **Bật kết nối không cần khóa**. Máy chủ tự chạy. Nếu Firewall chưa mở, vào **Cài đặt → Mở cổng ngay**.
3. Dùng Camera iPhone quét QR và mở Safari. Chọn **Tải về** để tải video, sau đó mở tệp và chọn **Chia sẻ → Lưu video**. Chọn **Gửi ảnh và video lên PC** để gửi vào Inbox. Trang Safari giữ video gốc trong Outbox.
4. Khi dùng Phím tắt bên dưới, có thể bỏ bước tạo biến Key và các header X-Secret-Key trong phiên nhanh. Dùng địa chỉ LAN trên bảng QR cho Base. Nếu mạng phân giải được tên máy, thử dùng địa chỉ kết thúc bằng `.local` kèm cổng để không cần sửa Phím tắt mỗi lần IP đổi.
5. Bấm **Tắt kết nối nhanh** khi xong. Máy chủ vẫn nhận yêu cầu có khóa. Stop, lưu cài đặt làm khởi động lại máy chủ, sự kiện thay đổi địa chỉ mạng hoặc thoát app sẽ kết thúc phiên nhanh. Đóng cửa sổ xuống khay vẫn giữ phiên.

Chế độ này tắt mặc định. Mọi thiết bị cùng mạng con truy cập được địa chỉ LAN đã chọn đều có thể tải video, dùng consume để chuyển video sang Done và gửi ảnh hoặc video trong phiên. QR chỉ chứa URL. Không bật trên Wi-Fi công cộng. Truy cập qua Tailscale vẫn cần khóa. Không cần IP tĩnh nhưng PC phải có địa chỉ IPv4 LAN riêng. Khi địa chỉ đổi, bật lại và quét QR mới.

### Chạy trên Windows (một tệp EXE)

1. Chỉ cần chép `iSyncDrop.exe` (bản single-file self-contained, win-x64) sang máy Windows 10/11 x64 rồi chạy trực tiếp. Tệp đã gồm .NET 8, ASP.NET Core và toàn bộ giao diện web nhúng sẵn; không cần cài .NET Runtime, không cần thư mục `wwwroot` hay DLL đi kèm. Máy cần Microsoft Edge WebView2 Runtime (Windows 11 có sẵn, Windows 10 thường có theo Edge); nếu thiếu, ứng dụng hiện hộp thoại kèm liên kết tải.
2. Lần đầu chạy, ứng dụng tạo `%LOCALAPPDATA%\iSyncDrop\config.json` cùng bốn thư mục Outbox, Done, Inbox, HotFolder và khóa riêng. Có thể đặt EXE ở thư mục chỉ đọc (Program Files, USB) vì cấu hình và dữ liệu đều nằm trong LocalAppData. Nếu cạnh EXE có `config.json` cũ, ứng dụng đọc một lần rồi lưu sang LocalAppData.
3. Chuyển đổi video và tạo ảnh thu nhỏ cần `ffmpeg.exe` và `ffprobe.exe` đặt cạnh `iSyncDrop.exe` hoặc trong PATH. Nếu thiếu, gửi/nhận LocalSend và thư viện video có sẵn vẫn hoạt động; tab Chuyển đổi hiện cảnh báo. Chạy iSyncDrop bằng tài khoản thông thường để nhận kéo thả từ Explorer. Dấu X thu nhỏ xuống khay hệ thống. Nhấp phải biểu tượng và chọn **Thoát** để dừng hẳn.
4. Bật Tailscale trên PC và iPhone trong cùng mạng. Ứng dụng tìm địa chỉ IPv4 thuộc 100.64.0.0/10. Nếu có cảnh báo LAN, kiểm tra lại Tailscale rồi chuyển ra và trở lại cửa sổ để quét lại.
5. Vào **Cài đặt**. Sao chép Secret Key, kiểm tra thư mục và cổng mặc định 5050. Ứng dụng sinh khóa ngẫu nhiên và lưu dạng rõ trong `%LOCALAPPDATA%\iSyncDrop\config.json`. Không chia sẻ tệp này hoặc Phím tắt có chứa khóa.
6. Khi hiện **Chưa mở cổng**, bấm **Mở cổng ngay** rồi chọn **Yes**. Màu xanh cho biết Windows có rule tên tương ứng. Trạng thái này không kiểm tra router, ACL, rule chặn khác hoặc kết nối từ iPhone. Khi đổi cổng, bấm **Lưu cài đặt**. Ứng dụng xin quyền một lần để thêm rule mới và xóa rule cũ nếu cần. Nếu từ chối UAC, cấu hình cũ được giữ lại. Cập nhật URL trong cả hai Phím tắt.
7. Bấm **Start**, nhấn địa chỉ trên thanh trên cùng để sao chép. Trên iPhone, thử mở `http://100.x.y.z:5050/api/ping` bằng Safari với IP thực. Khi thấy `status` bằng `OK`, máy chủ đã phản hồi. Mỗi lần mở lại ứng dụng cần bấm Start. **Stop** dừng HTTP, giữ nguyên rule Firewall.
8. Chọn preset rồi thả video hoặc bấm **Chọn video từ máy**. Video xuất xong nằm trong Outbox. Hot Folder chỉ nhận tên tệp mới sau khi bật theo dõi, không quét đệ quy. Chọn bốn thư mục riêng, dành Inbox cho dữ liệu nhận từ điện thoại. Chờ hàng đợi hoàn tất trước khi đổi Outbox.

Kestrel nghe trên tất cả giao diện IPv4. Rule cho phép TCP đến cổng đã chọn trên các giao diện, không giới hạn riêng Tailscale. Ưu tiên URL Tailscale. HTTP trên LAN gửi khóa và dữ liệu không mã hóa. Chỉ dùng mạng tin cậy, không chuyển tiếp cổng ra Internet. Kiểm tra nguồn trước khi mở tệp nhận được.

#### Mở cổng thủ công nếu cần

Chạy trong PowerShell có quyền quản trị khi chưa có rule. Bỏ qua nếu đã mở trong ứng dụng.

```powershell
netsh advfirewall firewall add rule name="iSyncDrop_TCP_5050" dir=in action=allow protocol=TCP localport=5050
```

### Phím tắt 1 · Kéo hết video mới về Album Ảnh

1. Trong **Phím tắt** trên iPhone, nhấn **+** và đặt tên. Thêm hành động **Văn bản** chứa URL đã sao chép, ví dụ `http://100.x.y.z:5050`, không có dấu / cuối. Thêm **Đặt biến** và đặt tên `Base`.
2. Thêm **Văn bản** chứa Secret Key, rồi **Đặt biến** thành `Key`. Các phần trong ngoặc vuông bên dưới là biến chèn từ thanh chọn biến của Phím tắt. Không gõ dấu ngoặc.
3. Tạo **URL** với nội dung `[Base]/api/list`. Thêm **Lấy nội dung của URL** (Get Contents of URL), phương thức GET. Mở tùy chọn **Tiêu đề** (Headers), thêm `X-Secret-Key` có giá trị là biến `Key`.
4. Thêm **Lặp lại với từng mục** (Repeat with Each) cho kết quả vừa trả về. Trong vòng lặp, thêm **Lấy giá trị từ từ điển** (Get Dictionary Value), khóa `downloadUrl`, từ **Mục lặp lại**. Gán kết quả vào biến `Path`. Đường dẫn đã bao gồm dấu / đầu và tên tệp đã mã hóa.
5. Vẫn trong vòng lặp, tạo **URL** với nội dung `[Base][Path]?consume=true`. Thêm **Lấy nội dung của URL** với GET và khai báo lại header `X-Secret-Key` bằng `Key`.
6. Thêm **Lưu vào album ảnh** (Save to Photo Album), đầu vào là kết quả tải ở bước 5. Chọn album mong muốn. Đặt bước này trước **Kết thúc lặp lại**. Chạy thử với một video và cấp quyền mạng, Ảnh khi iOS hỏi.

Khi tải trọn tệp với `consume=true`, máy chủ chuyển video sang Done. Máy chủ không nhận xác nhận từ ứng dụng Ảnh. Nếu iOS không lưu được, chép tệp từ Done về Outbox để thử lại. Bỏ `?consume=true` nếu muốn giữ tệp trong Outbox. Dùng `[Base]/api/latest?consume=true` để chỉ lấy video mới nhất.

### Phím tắt 2 · Gửi lên PC

1. Tạo Phím tắt mới, mở **Chi tiết**, bật **Hiển thị trong bảng chia sẻ** (Show in Share Sheet). Cho phép nhận ảnh, video và tệp. Tạo biến `Base` và `Key` giống hai bước đầu của Phím tắt 1.
2. Thêm **Lặp lại với từng mục**. Chọn đầu vào là **Đầu vào của phím tắt** (Shortcut Input).
3. Trong vòng lặp tạo **URL** với `[Base]/api/upload`, thêm **Lấy nội dung của URL**, chọn POST. Thêm header `X-Secret-Key` bằng biến `Key`.
4. Trong **Nội dung yêu cầu** (Request Body) chọn **Biểu mẫu** (Form). Thêm trường kiểu **Tệp** (File), tên trường `file`, giá trị **Mục lặp lại**. Phím tắt tự đặt Content-Type. Mỗi lượt gửi một tệp, tối đa 8 GiB tính cả biểu mẫu.
5. Sau bước POST, lấy giá trị từ điển `fileName` từ phản hồi và thêm **Hiển thị thông báo** với tên vừa nhận. Kết thúc vòng lặp. Từ Ảnh hoặc Tệp chọn **Chia sẻ → Gửi lên PC**. Kiểm tra Inbox và thông báo trong khay hệ thống.

API cũng nhận POST dạng dữ liệu nhị phân trực tiếp, kèm header `X-File-Name` chứa tên tệp có phần mở rộng, mã hóa URL cho ký tự ngoài ASCII. Ngoài phiên nhanh trên LAN, mọi endpoint trừ ping đều yêu cầu `X-Secret-Key`. HTTP 401 thường do thiếu hoặc sai khóa. HTTP 404 khi tải nghĩa là không có video phù hợp.

### Ngôn ngữ

Ứng dụng có sẵn 10 ngôn ngữ: **Tiếng Việt** (mặc định), **English**, **简体中文**, **Español**, **Français**, **Deutsch**, **Português**, **Русский**, **日本語**, **한국어**. Mở **Cài đặt → Ngôn ngữ**, chọn ngôn ngữ rồi bấm **Lưu cài đặt** — giao diện, thông báo, khay hệ thống và hộp thoại Windows đổi ngay, lựa chọn được lưu trong `config.json`. Máy đã dùng bản cũ (chưa có trường `language`) tự dùng tiếng Việt; giá trị không hợp lệ cũng tự quay về tiếng Việt.

Thêm/sửa chuỗi: mọi khóa nằm trong `wwwroot/i18n.js` (`window.I18N`, 215 khóa × 10 ngôn ngữ) và `Services/Localization.cs` (khóa `be.*` cho backend). Hai tệp dùng chung bộ khóa; placeholder dạng `{name}` (JS) và `{0}` (C#) phải giữ nguyên khi dịch. Kiểm thử tự động sẽ báo nếu thiếu khóa hoặc thiếu bản dịch.

### Chuyển đổi và kiểm thử

Chuẩn iOS remux video H.264 yuv420p đến Level 4.1 có âm thanh AAC hoặc không tiếng, trừ khi bật nén nhẹ. Remux giữ luồng gốc. Các trường hợp chuyển mã dùng H.264 High 4.1, tối đa 30 fps, AAC stereo 48 kHz 192 kb/s nếu có tiếng, MP4 faststart. Video gốc quá lớn được thu về khung Full HD. Nén nhẹ dùng CRF 23 trên CPU hoặc CQ 23 với NVENC. Nếu driver không hỗ trợ NVENC, tắt GPU và thêm lại tệp. Chạy lại dùng preset của lượt trước.

Kiểm thử dùng thư mục tạm, Kestrel trên loopback và mô phỏng thao tác ghi Firewall. Kiểm thử UI chỉ đọc rule bằng netsh, mở WebView2 thật để kiểm tra giao diện, tài nguyên ngoại tuyến và bảng Thiết bị (thiết bị ghi nhớ). Để kiểm tra thủ công, kéo thả từ Explorer khi chạy thường, thử hủy UAC, mở cổng, đổi cổng, kiểm tra hai rule bằng `netsh advfirewall firewall show rule name="iSyncDrop_TCP_5050"` và thay 5050 bằng cổng mới. Kiểm tra tải và lưu Ảnh trên iPhone thực.

---

## Giấy phép & đóng góp

- Mã nguồn phát hành theo **giấy phép MIT** — xem [LICENSE](LICENSE) và thông tin thư viện bên thứ ba trong [NOTICE](NOTICE). `ffmpeg` không đóng kèm (người dùng tự đặt cạnh EXE nếu cần chuyển đổi video).
- Muốn đóng góp: đọc [CONTRIBUTING.md](CONTRIBUTING.md) (cách build/test, quy ước commit) và [ARCHITECTURE.md](ARCHITECTURE.md) để hiểu cấu trúc code. Lịch sử thay đổi tại [CHANGELOG.md](CHANGELOG.md), định hướng tại [docs/ROADMAP.md](docs/ROADMAP.md). Báo cáo lỗ hổng bảo mật theo [SECURITY.md](SECURITY.md) — không mở issue công khai cho lỗ hổng.
- Người mới bắt đầu: [English quick guide](docs/en/README.md) · Gặp lỗi: [FAQ & khắc phục sự cố](docs/FAQ.md) (SmartScreen, WebView2, ffmpeg, Firewall, iPhone không hiện trong Thiết bị…).
- EXE phát hành chưa ký số: đối chiếu `SHA256SUMS.txt` trong Release trước khi chọn *More info → Run anyway* qua SmartScreen.

---

Tác giả: **HYDB** · Mã nguồn: https://github.com/kukenitc2-lang/iSyncDrop · Giấy phép: MIT
