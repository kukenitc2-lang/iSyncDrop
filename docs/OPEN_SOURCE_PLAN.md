# Plan nâng cấp iSyncDrop thành dự án mã nguồn mở trên GitHub

**Ngày lập:** 31/12/2026 · **Phạm vi:** chỉ lập plan — chưa sửa code tính năng, chưa commit/push.
**Board điều phối:** `.opencode/tasks/BOARD.md` (thẻ T-001…T-019, luồng `@uiux/@data → @dev → @security+@tester → @qa → @director` đóng thẻ).

## 1. Tóm tắt mục tiêu

Đưa iSyncDrop từ "EXE cá nhân của HYDB" thành repo cộng đồng mà người khác **tải về dùng ngay, build lại được trong 5 phút, và đóng góp PR không bị lạc hướng**. Thứ tự ưu tiên: (1) an toàn để công khai, (2) người ngoài cài/build được, (3) có CI + Release tự động, (4) tính năng mới (v2.3.0 đang dở) chỉ công khai khi có test, (5) xây cộng đồng.

### Quyết định cần bạn chốt trước khi thực thi (xem §7)

1. Giấy phép **MIT (đề xuất)** hay GPL-3.0.
2. Phát hành EXE **unsigned** trước (SmartScreen: *More info → Run anyway*) hay đầu tư ký số (Azure Trusted Signing rẻ nhất hiện nay).
3. Repo **public ngay** hay giữ private để review 1 tuần.
4. `ShellExtension/` (MSIX context-menu) vào bản OSS đầu tiên hay để experimental.
5. `ffmpeg` đóng kèm hay để người dùng tự tải (đề xuất: **không đóng kèm** — tránh GPL của ffmpeg binary và nặng ~100 MB).
6. App iOS trong `iOS/` chỉ phát hành **source + cách tạo IPA**, không phát hành IPA ký sẵn (cert Apple hết hạn/đụng bản quyền ký).

## 2. Hiện trạng đã kiểm chứng (31/12/2026)

| Hạng mục | Trạng thái | Bằng chứng |
|---|---|---|
| Sản phẩm | v2.3.0 trong `iSyncDrop.csproj`, .NET 8 WinForms + WebView2 + ASP.NET Core nhúng, single-file EXE | `iSyncDrop.csproj:9-10`, README |
| Repo | Đã có remote `github.com/kukenitc2-lang/iSyncDrop`, `main`, commit cuối **v2.2.0** | `git log` ef7c17c, dbddec8 |
| **Working tree dở dang** | **16 file sửa (+1.409/−118 dòng) + 5 file/thư mục mới chưa commit** — rủi ro lớn nhất trước khi public | `git status` |
| Tính năng mới chưa commit | `Services/LocalSendServer.cs` (nhận file LocalSend v2: PIN lockout 5 lần/5 phút, xác minh fingerprint qua callback, session TTL 2h, max 8 GiB/file, 200 file/session), `Services/InboxStore.cs` (inbox ảnh/text + trusted peers), `Services/ImageCompat.cs` (chuẩn hoá JPEG lỗi sampling cho iOS Photos), `Services/SendToHelper.cs` (shortcut *Send To* + named-pipe IPC `iSyncDrop_SendTo_IPC`), `ShellExtension/` (context-menu MSIX, C + def + ps1) | đọc trực tiếp 4 file |
| Test | `Tests/Smoke.csproj` (chạy thường + `--ui` WebView2 thật); `Tests/Program.cs` đã +220 dòng theo feature mới | README §Build |
| Đã có | README VI rất đầy đủ, screenshots trong `docs/screenshots/`, i18n 10 ngôn ngữ (215 khoá), `.gitignore` có `dist/ bin/ obj/ *.pfx config.json` | README, `.gitignore` |
| **Chưa có** | **LICENSE, CI (`.github/workflows`), CONTRIBUTING.md, SECURITY.md, CODE_OF_CONDUCT, CHANGELOG.md, issue/PR template, `.editorconfig`, `.gitattributes`, file `.sln`, Dependabot, quy trình Release tự động** | kiểm tra thư mục gốc: không tồn tại |
| Secrets | Không thấy `.pfx/.cer/.key/config.json/secret` nào đã tracked (fingerprint TLS tạo mới ở `%LOCALAPPDATA%\iSyncDrop\localsend.pfx` khi chạy — nằm ngoài repo, đúng thiết kế) | `git ls-files` lọc extension nhạy cảm: rỗng |
| Artifact nguy cơ lọt | Máy đang có `dist/` chứa EXE/ZIP/`.ipa`/`.msix`/`.cer` (đã gitignore) — cần khóa chặt để không ai `git add -f` nhầm, và bổ sung ignore cho `*.cer *.ipa *.msix *.zip *.snk` | `dist/` listing |
| Thư viện bên thứ ba | QRCoder 1.8.0, Microsoft.Data.Sqlite 9.0.16, WebView2 SDK 1.0.4191.47, Lucide vendored trong `wwwroot/vendor/lucide.min.js` — cần file NOTICE ghi giấy phép từng cái | `iSyncDrop.csproj:21-23` |

**Nhận định:** nền sản phẩm đã đủ tốt để OSS (docs VI chi tiết, test smoke chạy được, single-file không cần cài đặt). Thiếu toàn bộ "lớp vỏ cộng đồng" và còn nợ một đợt đóng băng v2.3.0 có test. Không nên public nguyên trạng working tree hiện tại.

## 3. Giấy phép — đề xuất MIT

- **MIT (đề xuất):** đơn giản, tối đa hoá lượt dùng/fork, hợp mục tiêu "công cụ chia sẻ với mọi người". Hệ quả: người khác được bán bản phái sinh — chấp nhận được với công cụ cá nhân. Các lib hiện tại đều tương thích MIT (QRCoder MIT, Sqlite public domain, Lucide ISC).
- GPL-3.0 nếu bạn muốn ép bản phái sinh cũng mở mã nguồn — đổi lại ít người dám đóng góp/distribute hơn, và **không đóng kèm ffmpeg binary** cùng điều kiện.
- Dù chọn giấy phép nào: ghi rõ trong NOTICE rằng WebView2/Edge Runtime và ffmpeg là phần mềm ngoài của bên thứ ba, không thuộc giấy phép của repo.

## 4. Lộ trình theo phase

Quy ước cỡ thẻ: S = 1–2 file, M = 3–5 file. Không thẻ nào quá 5 file. Mỗi phase có checkpoint; **chưa qua checkpoint thì không sang phase sau**.

### Phase 0 — Đóng băng & làm sạch bản v2.3.0 dở dang ⭐ (điều kiện tiên quyết để public)

| Thẻ | Việc | Agent | Acceptance (đo được) |
|---|---|---|---|
| T-001 | Tách working tree thành các commit theo tính năng: (a) LocalSendServer+InboxStore, (b) ImageCompat, (c) SendTo+ShellExtension, (d) UI/i18n/library.js sửa kèm. Mỗi commit build được | @dev | `dotnet build -c Release` sạch ở từng commit; `git log` rõ ràng |
| T-002 | Security audit phần mới: PIN lockout, giới hạn 8 GiB/200 file, fingerprint callback, ACL named-pipe IPC, đường ghi file theo `fileName` từ peer (chống `../`), cert MSIX không nằm trong repo | @security | Báo cáo liệt kê findings (kể cả "không có vấn đề") kèm file:dòng |
| T-003 | Secrets & artifact scan + siết `.gitignore` (thêm `*.cer *.ipa *.msix *.zip *.snk *.pfx` đã có, `ShellExtension/*.pfx`) | @security + @tester | Chạy gitleaks/trufflehog không ra secret; `git status` không còn artifact lạ |
| T-004 | Bổ sung smoke test cho tính năng mới: LocalSendServer loopback, InboxStore, ImageCompat (JPEG sampling lỗi), SendTo IPC | @tester | `dotnet run -c Release --project Tests/Smoke.csproj` pass; `--ui` pass trên máy có WebView2 |

**Checkpoint 0:** build + cả 2 chế độ smoke pass; security báo cáo không còn finding mức High; working tree sạch.

### Phase 1 — Nền open-source

| Thẻ | Việc | Agent | Acceptance |
|---|---|---|---|
| T-005 | Thêm `LICENSE` (theo quyết định §7) + `NOTICE` (QRCoder, Sqlite, Lucide, WebView2, ffmpeg ngoài) + dòng license vào header csproj/README | @dev | GitHub nhận diện được license ở sidebar repo |
| T-006 | README: badge (build, release, license), bản tóm tắt tiếng Anh ~30 dòng, mục "Download & chạy" + "Build từ mã nguồn" lên đầu, giữ bản VI đầy đủ phía dưới; thêm mục lục | @uiux + @dev | Người không biết tiếng Việt vẫn tải/build được theo README |
| T-007 | `CONTRIBUTING.md` (cách build, chạy test, quy ước commit `type(scope):`, quy trình PR + review), `SECURITY.md` (cách báo lỗ hổng qua GitHub Private Vulnerability Reporting), `CODE_OF_CONDUCT.md` (Contributor Covenant), `CHANGELOG.md` (gom ghi chú v2.1.0/v2.2.0, mở mục Unreleased), `.github/ISSUE_TEMPLATE/{bug,feature}.md` + `pull_request_template.md` | @dev | Đủ 6 file; link từ README |
| T-008 | `.editorconfig` + `.gitattributes` (CRLF cho `.cs/.ps1/.bat`, LF cho `.js/.css/.md`), tạo `iSyncDrop.sln` gồm app + Tests (ShellExtension C ghi chú build riêng) | @dev | Clone mới mở `.sln` build chạy; không còn warning LF/CRLF |

**Checkpoint 1:** một người lạ clone theo README build được EXE chạy.

### Phase 2 — CI/CD & Release tự động

| Thẻ | Việc | Agent | Acceptance |
|---|---|---|---|
| T-009 | GitHub Actions `ci.yml` trên `windows-latest`: restore → build Release → smoke test (không `--ui`) → publish single-file làm artifact 14 ngày; chạy với mọi PR | @dev | PR thử nghiệm xanh; thời gian < ~10 phút |
| T-010 | Workflow `release.yml` khi push tag `v*`: publish `-r win-x64 --self-contained PublishSingleFile`, tạo `SHA256SUMS.txt`, zip `iSyncDrop-<version>-win-x64.zip`, tạo GitHub Release với notes lấy từ CHANGELOG; (tuỳ chọn) đính kèm gói iOS source `.zip`, **không** đính IPA ký sẵn | @dev | Tag thử `v2.3.0-rc.1` tự sinh Release + checksum tải được |
| T-011 | Dependabot (nuget + github-actions, hàng tuần) + bước `dotnet list package --vulnerable` trong CI | @dev | PR Dependabot đầu tiên xuất hiện; CI fail nếu có lỗ hổng High |

**Checkpoint 2:** push tag là có bản Release tải ngay, không build tay; CI xanh trên PR.

### Phase 3 — Cứng hoá chất lượng & bảo mật lõi

| Thẻ | Việc | Agent | Acceptance |
|---|---|---|---|
| T-012 | Review bảo mật lõi hiện hữu: SecretKey lưu plaintext trong `config.json` (cân nhắc DPAPI tuỳ chọn/cảnh báo UI), so sánh khoá hằng-thời-gian, phiên Kết nối nhanh QR không khóa (timeout + chỉ LAN), FirewallHelper xin UAC đúng phạm vi cổng, LocalApiServer bind/Kestrel. Áp dụng findings sửa được ngay | @security → @dev | Báo cáo + commit sửa; smoke vẫn pass |
| T-013 | Chốt ký số: MVP unsigned + trang hướng dẫn SmartScreen; đánh giá Azure Trusted Signing cho EXE/MSIX (chi phí ~10 USD/tháng) làm Phase sau nếu cộng đồng lớn | @director quyết, @dev làm | Có quyết định ghi vào docs; nếu ký: EXE có chữ ký sau publish |
| T-014 | Cổng kiểm tra i18n trong CI: đủ 215 khoá × 10 ngôn ngữ (backend `be.*` + `wwwroot/i18n.js`), placeholder `{0}`/`{name}` khớp; rà accessibility cơ bản (tab order, aria) cho web UI | @tester + @uiux | CI fail khi thiếu khoá dịch; test hiện có bao phủ kiểm tra này |

**Checkpoint 3:** security review không còn High/Medium mở; chữ ký số có quyết định rõ ràng.

### Phase 4 — Trải nghiệm người mới & tài liệu

| Thẻ | Việc | Agent | Acceptance |
|---|---|---|---|
| T-015 | Onboarding lần đầu chạy: thiếu WebView2/ffmpeg hiện hướng dẫn tải trong app (một số đã có — rà soát lại), FAQ WebView2/ffmpeg/Firewall/DHCP-đổi-IP vẽ thành mục docs ngắn kèm ảnh chụp hiện có | @uiux + @dev | Người mới chạy được luồng gửi đầu tiên không cần đọc README dài |
| T-016 | Tách tài liệu: giữ README làm trang giới thiệu ngắn; chuyển phần hướng dẫn chi tiết (Shortcuts HYDB, QR, phím tắt 1/2) sang `docs/vi/huong-dan.md`, thêm `docs/en/README.md` bản rút gọn tương đương | @dev | Link từ README sang docs mới hoạt động; nội dung không mất |

### Phase 5 — Phát hành cộng đồng bản OSS đầu tiên

| Thẻ | Việc | Agent | Acceptance |
|---|---|---|---|
| T-017 | Chuẩn bị cộng đồng: bật GitHub Discussions (Q&A, Show-and-tell), nhãn `good first issue`/`help wanted`, Projects board "Roadmap" công khai, soạn thảo release announcement | @director | Discussions + board bật; 3–5 issue mẫu "good first issue" |
| T-018 | Release candidate: clone sạch trên Windows 10/11 trắng, test iPhone thật (LAN + Tailscale + QR + Shortcut + LocalSend interop Android/Windows), kiểm tra checksum | @qa | Checklist RC ký duyệt; không lỗi chặn phát hành |
| T-019 | **Public launch:** chuyển repo public (nếu giữ private Phase 0–4), tag `v2.3.0`, Release notes, ghim discussion giới thiệu, thông báo | @director + @qa | Link Release tải được; README hiển thị đúng |

**Checkpoint cuối:** người lạ từ GitHub tải EXE chạy được, link vấn đề/báo lỗi hoạt động, có Release `v2.3.0` kèm checksum.

## 5. Đường ngắn nhất tới bản OSS công khai đầu tiên (MVP)

Nếu muốn sớm: **T-001 → T-002/T-003 (song song) → T-004 → T-005 → T-007 → T-009 → T-010 → T-018 → T-019**, hoãn T-015/T-016/T-017 sang sau khi đã có người dùng thật. ShellExtension (T-001c) có thể để nhánh `experimental` nếu audit MSIX tốn thời gian — không chặn bản chính.

## 6. Rủi ro & giảm thiểu

| Rủi ro | Mức | Giảm thiểu |
|---|---|---|
| Public khi working tree v2.3.0 chưa test → bản đầu tiên lỗi, mất uy tín | **Cao** | Phase 0 đóng băng, commit theo tính năng, RC ở T-018; không public trước Checkpoint 0 |
| Lọt secret/cert/`.cer` của ShellExtension vào git | Cao | T-003 scan + gitignore siết; cert ký MSIX chỉ nằm máy ký/Secret CI |
| EXE unsigned bị SmartScreen doạ người tải | Trung bình | Hướng dẫn rõ trong README + checksum (T-010); lộ trình Trusted Signing (T-013) |
| LocalSendServer nhận file độc từ LAN (path traversal, tràn đĩa) | Cao | T-002 audit: sanitize tên file, giới hạn size/count đã có sẵn, session TTL; chỉ bind LAN/Tailscale |
| Phá vỡ tương thích protocol LocalSend khi sửa v2 | Trung bình | Test interop RC với LocalSend thật (iOS/Android/Windows) ở T-018 |
| Giấy phép lib bên thứ ba (Lucide/ffmpeg) không rõ | Thấp | NOTICE ở T-005; ffmpeg không đóng kèm |
| iOS IPA hết hạn cert làm người dùng tưởng app "chết" | Thấp | Chỉ phát hành source + hướng dẫn build IPA (T-010/T-016) |

## 7. Câu hỏi mở cần bạn quyết (trả lời để bắt đầu Phase 0)

1. Giấy phép: **MIT** (đề xuất) hay GPL-3.0?
2. Ký số EXE/MSIX ngay (Azure Trusted Signing) hay unsigned trước?
3. Public ngay sau Phase 0 hay giữ private đến hết Phase 2?
4. ShellExtension vào v2.3.0 OSS đầu tiên hay để experimental?
5. Có đóng kèm ffmpeg không? (đề xuất: không)
6. Tên hiển thị tổ chức/repo giữ nguyên `kukenitc2-lang/iSyncDrop` + thương hiệu "by HYDB", hay đổi tên hiển thị?

## 8. Bước tiếp theo sau khi bạn duyệt

@director giao Phase 0 theo BOARD.md (T-001 @dev trước, T-002 @security song song), cập nhật BOARD sau mỗi thẻ, test fail gắn lại @dev kèm log, @qa nghiệm thu từng checkpoint. Không commit/push/public cho tới khi qua Checkpoint 0 và bạn duyệt từng đợt.
