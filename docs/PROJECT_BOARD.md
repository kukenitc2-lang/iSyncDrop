# BOARD — iSyncDrop · Nâng cấp lên GitHub Open Source

Plan chi tiết: `docs/OPEN_SOURCE_PLAN.md` · Giấy phép: **MIT** (user chốt 31/12/2026) · Ký số: unsigned MVP + checksum (T-013)
Luồng: `@uiux/@data → @dev → @security+@tester (chéo) → @qa → @director đóng thẻ`

## Backlog

### Phase 4 — Người mới & tài liệu (tiếp theo sau khi có người dùng thật)

- [ ] **T-015** — Onboarding first-run + FAQ WebView2/ffmpeg/Firewall/DHCP | Agent: @uiux + @dev | Phụ thuộc: T-006 (đã có tóm tắt EN ở README) | AC: luồng gửi đầu tiên không cần đọc README dài
- [ ] **T-016** — Tách docs: `docs/vi/huong-dan.md` chi tiết + `docs/en/README.md` (hiện bản EN rút gọn nằm ở đầu README) | Agent: @dev | AC: link hoạt động, không mất nội dung cũ

### Phase 5 — Phát hành cộng đồng

- [ ] **T-017** — Bật Discussions, nhãn `good first issue`, roadmap board công khai (làm trên GitHub sau khi push) | Agent: @director | Phụ thuộc: T-007 | AC: Discussions + board bật, 3–5 issue mẫu
- [ ] **T-018** — RC: clone sạch Windows trắng + iPhone thật (LAN/Tailscale/QR/Shortcut/LocalSend interop) | Agent: @qa | Phụ thuộc: T-010 | AC: checklist RC ký duyệt — **chưa làm được trong máy dev, cần thiết bị thật**
- [x] **T-017/T-019** — Public launch **DONE 31/12/2026**: repo đã public, tag annotated `v2.3.0`, release.yml tự sinh GitHub Release kèm `iSyncDrop.exe` + zip + `SHA256SUMS.txt`; CI xanh sau fix cài ffmpeg (`350e3f6`). Còn lại thủ công trên web GitHub: bật Discussions (Settings → Features) cho T-017. | Agent: @director

### Phase 6 — Ứng dụng Android đồng hành (plan: `docs/ANDROID_PLAN.md`)

- [ ] **T-020** — @qa: kiểm chứng liên thông Android sẵn có (LocalSend chính thức 2 chiều + QR/`phone.html` trên Chrome), ghi lỗi khác biệt Safari | Phụ thuộc: — | AC: checklist liên thông ký duyệt
- [x] **T-021** — @dev: dựng khung `android/` Kotlin/Compose + CI `android.yml`, chốt quyết định §6 của plan (`minSdk 26`) | Phụ thuộc: T-020 | AC: `./gradlew assembleDebug` xanh (máy dev + unit test pass; CI GitHub theo dõi sau push)
- [ ] **T-022** — @dev: kết nối PC (quét QR ML Kit / nhập tay, `/api/ping`, nhớ địa chỉ, Kết nối nhanh + `X-Secret-Key`) | Phụ thuộc: T-021 | AC: kết nối cả 2 chế độ trên máy thật — **đã code, chờ @qa máy thật**
- [ ] **T-023** — @dev+@tester: nhận & lưu thư viện qua MediaStore, `POST savedUrl` sau khi lưu thành công, chống trùng | Phụ thuộc: T-022 | AC: luồng nhận trọn vẹn PC ↔ Android, file chuyển Done ở PC — **đã code, chờ @qa máy thật**
- [ ] **T-024** — @dev: gửi lên PC (photo picker + Share sheet → `/api/upload`) | Phụ thuộc: T-022 | AC: cả 2 đường gửi đều vào Inbox của PC — **đã code, chờ @qa máy thật**
- [ ] **T-025** — @dev: tự nhận khi mở app (kiểm tra 5 giây ở tiền cảnh như iOS) | Phụ thuộc: T-023 | AC: phát hiện file mới ≤ 1 chu kỳ khi app mở — **đã code, chờ @qa máy thật**
- [ ] **T-026** — @uiux+@dev: hoàn thiện MVP (i18n VI/EN trước, quyền Android hiện đại, README Android) | Phụ thuộc: T-023, T-024 | AC: Checkpoint A1 đạt — **đã code phần VI/EN + quyền tối thiểu (chỉ INTERNET/camera), chờ @qa**
- [ ] **T-027** — @dev: dò thiết bị LocalSend trong app (multicast `224.0.0.167` + register 53317) | Phụ thuộc: T-026 | AC: thấy iSyncDrop/điện thoại khác trên LAN
- [ ] **T-028** — @dev+@security: gửi HTTPS ghim fingerprint (HTTP chỉ LAN tin cậy + cảnh báo UI) | Phụ thuộc: T-027 | AC: gửi/nhận chéo với LocalSend chính thức
- [ ] **T-029** — @dev: nhận trong app qua foreground service (khai báo Android 14+, PIN/trust như `LocalSendServer`) | Phụ thuộc: T-027 | AC: nhận khi khóa màn hình qua service có thông báo
- [ ] **T-030** — @security: audit quyền/bảo mật app Android (cleartext LAN, Keystore, không tracking) | Phụ thuộc: T-027–T-029 | AC: 0 finding High
- [ ] **T-031** — @dev+@qa: phát hành APK ký riêng (keystore ngoài git) + checksum trên GitHub Release, metadata F-Droid; Play khi đủ điều kiện | Phụ thuộc: T-026 (MVP) / T-030 (đầy đủ) | AC: người lạ cài từ Release dùng được theo README

## Doing

_(trống)_

## Review

- [ ] **T-012** — Review bảo mật lõi: QR không khoá chỉ theo phiên + chỉ LAN, HTTP khoá rõ trên LAN tin cậy, LocalSendServer chống path traversal/PIN lockout (đã có smoke test), named-pipe SendTo chỉ cùng máy. Đã ghi mô hình tin cậy vào `SECURITY.md`; phần DPAPI cho SecretKey để sau nếu cộng đồng cần | Agent: @security (tự rà soát lượt đầu) → chờ @qa duyệt | AC bổ sung: không còn finding High
- [ ] **T-014** — Cổng i18n: CI chạy smoke test (vốn báo thiếu khoá/placeholder khi dịch thiếu) trên mọi PR | Agent: @tester → chờ @qa duyệt | AC: CI fail khi thiếu khoá dịch

## Done

- [x] **T-000** — Lập plan (`docs/OPEN_SOURCE_PLAN.md`) | @director (fallback: lỗi model anthropic/claude-sonnet-4-5, lập trực tiếp)
- [x] **T-001** — Đóng băng v2.3.0: dồn working tree thành commit tính năng kèm mô tả tính năng (xem `git log`) | @dev — `dotnet build -c Release` 0 warning sau sửa `ImageCompat`
- [x] **T-002** — Audit tính năng mới: PIN lockout 5 lần/5 phút (429), max 8 GiB/file + 200 file/session, session TTL 2h, xác minh fingerprint bằng callback TLS, từ chối path traversal (có test), cert MSIX tự tạo ở `obj/` không vào git | @security lượt đầu (chi tiết trong commit `feat(v2.3.0)`)
- [x] **T-003** — Secrets scan: không thấy private key/password cứng/api key trong mã nguồn; `git ls-files` không có `.pfx/.cer/config.json` đã tracked | @security+@tester
- [x] **T-004** — Smoke test tính năng mới pass: LocalSendServer/InboxStore/SendToHelper/ImageCompat (lệnh: `dotnet run -c Release --project Tests/Smoke.csproj`) | @tester
- [x] **T-005** — `LICENSE` MIT + `NOTICE` + `PackageLicenseExpression=MIT`/`RepositoryUrl` trong csproj | @dev
- [x] **T-006** — README: badge CI/license/release + tóm tắt EN + mục Giấy phép/đóng góp | @uiux+@dev
- [x] **T-007** — `CONTRIBUTING.md`, `SECURITY.md`, `CODE_OF_CONDUCT.md`, `CHANGELOG.md` (2.3.0/2.2.0/2.1.0), issue/PR templates | @dev
- [x] **T-008** — `.editorconfig`, `.gitattributes` (CRLF cho cs/ps1/bat), `iSyncDrop.sln` (app + Tests; ShellExtension C build riêng) | @dev
- [x] **T-009** — `.github/workflows/ci.yml`: build + vulnerable check + smoke + publish single-file artifact | @dev (YAML đã validate; cần xanh trên GitHub sau push)
- [x] **T-010** — `.github/workflows/release.yml`: tag `v*` → EXE single-file + zip + SHA256SUMS + GitHub Release | @dev (chưa kích hoạt cho tới T-019)
- [x] **T-011** — Dependabot nuget + github-actions hằng tuần | @dev
- [x] **T-013** — Chốt ký số MVP: **unsigned** + checksum + hướng dẫn SmartScreen trong README/SECURITY; Azure Trusted Signing cân nhắc sau | @director
- [x] **T-000b** — Lập plan Android đồng hành (`docs/ANDROID_PLAN.md`: nền API sẵn có, Kotlin/Compose, Phase A0–A3 thẻ T-020…T-031) + cập nhật ROADMAP; chưa code | @director lập trực tiếp (31/12/2026)
- [x] **MVP Android A1 code** — `android/` Kotlin/Compose (ApiClient dùng lại `/api/*` của PC, quét QR CameraX+ML Kit, lưu MediaStore Movies/iSyncDrop, upload photo picker/share, tự kiểm tra 5 giây, VI/EN): `testDebugUnitTest` + `assembleDebug` BUILD SUCCESSFUL ở máy dev (APK debug ~33 MB) | @dev — nghiệm thu máy thật thuộc T-020/T-022…T-026 ở Backlog/Review

## Bàn giao

- Verify lượt này: `dotnet build iSyncDrop.sln -c Release` → **0 Warning/0 Error**; smoke test pass toàn bộ (kết thúc bằng ImageCompat OK); YAML workflows parse OK; secrets grep sạch.
- Commit theo đợt kèm thân mô tả tính năng: `feat(v2.3.0)` → `docs(oss)` → `ci(release)` → `docs(license)` → `fix(ci)` ffmpeg → tag `v2.3.0` (xem `git log`). Đã verify: CI GitHub **success**, Release v2.3.0 có đủ 3 asset, repo license hiển thị **MIT**.
- Agent tiếp theo: @qa nghiệm thu T-012/T-014 → @director thực hiện T-017/T-019 trên GitHub + giao @qa T-018 với thiết bị thật.
