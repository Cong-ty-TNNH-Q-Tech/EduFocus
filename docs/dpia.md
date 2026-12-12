# EduFocus — Đánh giá tác động xử lý dữ liệu cá nhân (DPIA)

| Trường | Giá trị |
|---|---|
| Phiên bản hồ sơ | 3.0 |
| Ngày lập | 2026-11-17 · cập nhật 2026-12-12 |
| Issue | [#44](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/44), Phase 8 [#77](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/77), điều khiển từ xa [#146](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/146)/[#150](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/150), Phase 9 [#179](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/179)–[#194](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/194) |
| Người chịu trách nhiệm | Nguyễn Thành Trung — Product/Release owner |
| Tư vấn pháp lý | Luật sư/DPO bên ngoài — **cần chỉ định và ký duyệt trước phát hành thương mại** |
| Trạng thái | Hoàn chỉnh về kỹ thuật cho Phase 9 (AI Ánh mắt/Ngáp trên RAM, Xem nhanh E2EE Burn-on-Read & Bản quyền B2C/B2B Nhà trường); sẵn sàng cho rà soát pháp lý |
| Tài liệu liên quan | [privacy-notice.md](./privacy-notice.md), [cloud-backend.md](./cloud-backend.md), [phase9-capability-and-roadmap.md](./phase9-capability-and-roadmap.md), [phase9-e2e-checklist.md](./phase9-e2e-checklist.md), [ADR-20](./adr/ADR-20-optional-cloud-relay.md), [ADR-21](./adr/ADR-21-session-activity-sharing.md), [ADR-22](./adr/ADR-22-remote-protection-control.md), [ADR-23](./adr/ADR-23-eye-gaze-and-yawn-attention.md), [ADR-24](./adr/ADR-24-remote-live-snapshot-screen-webcam.md), [ADR-25](./adr/ADR-25-subscription-licensing-b2c-b2b-school.md) |

> Tài liệu này là đánh giá kỹ thuật phục vụ tuân thủ, **không phải tư vấn pháp lý** và không thay
> thế hồ sơ nộp cơ quan có thẩm quyền. Trước khi phát hành thương mại, luật sư/DPO phải rà soát,
> xác nhận vai trò pháp lý, mẫu hồ sơ và thời hạn thông báo hiện hành.

---

## 1. Phạm vi và mô tả xử lý

EduFocus là ứng dụng desktop Windows (WPF, .NET 10) giúp phụ huynh theo dõi hoạt động học tập
trên máy của con. Sản phẩm gồm:

- **Onboarding và Parent Mode:** phụ huynh tạo PIN, nhận recovery code, cấu hình giám sát/bảo vệ.
- **Bảo vệ:** chặn domain/app qua hosts + block page loopback và theo dõi tiến trình.
- **Phiên học và hoạt động:** ghi nhận ứng dụng/domain foreground, idle, lớp trực tuyến.
- **Attention (tùy chọn):** camera được mở trong phiên để ước lượng trạng thái tập trung; không lưu
  ảnh/video/landmark/embedding.
- **Báo cáo và dữ liệu:** dashboard, báo cáo ngày/tuần/tháng, xuất CSV, retention và xóa dữ liệu.
- **Cloud relay tùy chọn (Phase 8):** khi phụ huynh chủ động ghép nối điện thoại, desktop gửi tám
  loại sự kiện tổng hợp qua HTTPS tới backend ASP.NET Core/SQLite và nhận lệnh bật/tắt bảo vệ từ xa
  có TTL 5 phút qua long-poll `GET /v1/commands/pending`; backend đẩy thông báo trực tiếp qua kết nối
  **WebSocket bảo mật (`WSS /v1/push/stream`)** tới app .NET MAUI Android của phụ huynh (hoặc gửi Web Push
  qua UnifiedPush distributor như ntfy khi bật kênh dự phòng `Push__Enabled`). Trong tám loại sự kiện, hai loại
  liên quan tên ứng dụng/website (`activity_event`, `session_activity_report`) được gửi mặc định
  sau khi ghép nối; phụ huynh có thể tắt **Chia sẻ hoạt động theo phiên** trong Parent Mode. Tắt bảo vệ
  từ xa bắt buộc xác thực sinh trắc học hoặc khóa màn hình cục bộ trên Android mỗi lần (không truyền hay lưu
  dữ liệu sinh trắc học hoặc mã PIN lên cloud). Cloud mặc định tắt.

**Luồng dữ liệu:** camera/foreground/hệ thống → xử lý trong tiến trình trên máy → SQLite
`%ProgramData%\EduFocus` → UI/báo cáo/CSV do phụ huynh mở. Khi cloud bật: outbox SQLite ↔ HTTPS ↔
SQLite của backend → WSS `/v1/push/stream` trực tiếp (hoặc Web Push/UnifiedPush dự phòng) → app mobile.
Khi cloud tắt (mặc định) **không có máy chủ EduFocus**, không telemetry, không upload dữ liệu học tập.

**Ngoài phạm vi:** web dashboard cho phụ huynh, analytics/quảng cáo, chia sẻ dữ liệu giữa các gia
đình, nhận diện danh tính, chống gian lận thi cử.

---

## 2. Vai trò và trách nhiệm

| Vai trò | Đơn vị/cá nhân | Trách nhiệm |
|---|---|---|
| Nhà phát hành / bên cung cấp công cụ | ThanhTrunggDEV | Thiết kế privacy-by-design, phát hành, xử lý sự cố sản phẩm, duy trì hồ sơ DPIA/thông báo |
| Bên kiểm soát dữ liệu trên thiết bị | Phụ huynh/người giám hộ | Quyết định bật giám sát, cấu hình retention, xóa dữ liệu, thông báo cho trẻ |
| Bên kiểm soát/xử lý dữ liệu cloud | Nhà phát hành (backend mặc định) hoặc tổ chức tự host | Vận hành backend, bảo mật, retention cloud, xử lý yêu cầu xóa; vai trò chính xác chờ tư vấn pháp lý |
| Nhà cung cấp vận chuyển push (chỉ khi dùng fallback) | Mặc định không có bên thứ ba (WSS kết nối trực tiếp tới backend); nếu bật dự phòng thì là UnifiedPush distributor (ví dụ ntfy) do người dùng/tổ chức chọn | Với fallback Web Push: giao payload đã mã hóa RFC8291 tới thiết bị Android, xử lý endpoint/IP/metadata giao nhận |
| Người chịu trách nhiệm DPIA | Nguyễn Thành Trung (Product/Release owner) | Duy trì hồ sơ, điều phối rà soát pháp lý và sự cố |
| Tư vấn pháp lý/DPO | Cần chỉ định | Xác nhận vai trò pháp lý, mẫu hồ sơ, thời hạn thông báo, ký duyệt |
| Đầu mối an toàn thông tin | Kênh bảo mật GitHub của repo | Tiếp nhận báo cáo riêng tư/bảo mật, phối hợp điều tra |

**Câu hỏi pháp lý còn mở (cần luật sư xác nhận):**

1. Khi phần mềm cài cục bộ và nhà phát hành không truy cập dữ liệu, ai là bên kiểm soát/bên xử lý
   theo Luật 91/2025/QH15?
2. Hồ sơ DPIA do nhà phát hành lập hay từng phụ huynh lập; có cần nộp thay mặt người dùng không?
3. Mẫu thông báo/DPIA áp dụng (tham chiếu Mẫu 02a/02b và Mẫu 10 theo hướng dẫn hiện hành) và thời
   hạn nộp 60 ngày kể từ khi bắt đầu xử lý có áp dụng cho sản phẩm cài cục bộ không?
4. Yêu cầu đồng ý của trẻ từ đủ 7 tuổi được thực hiện trong gia đình như thế nào để đủ bằng chứng?
5. Khi bật cloud relay, nhà phát hành là bên kiểm soát hay bên xử lý dữ liệu cloud; cơ sở chuyển dữ
   liệu qua distributor UnifiedPush/ntfy ra ngoài Việt Nam và nghĩa vụ đánh giá chuyển dữ liệu xuyên
   biên giới?
6. Trách nhiệm pháp lý của phụ huynh/tổ chức khi tự host backend (họ trở thành bên kiểm soát)?

Cho tới khi được xác nhận, sản phẩm áp dụng cách tiếp cận thận trọng: minh bạch đầy đủ, xin đồng ý
của phụ huynh, nhắc phụ huynh thông báo cho trẻ, không hỗ trợ giám sát che giấu.

---

## 3. Data map

| Nhóm dữ liệu | Ví dụ trường | Nguồn | Mục đích | Nơi lưu | Thời hạn | Truy cập | Chia sẻ | Mức nhạy cảm |
|---|---|---|---|---|---|---|---|---|
| Cấu hình | bật bảo vệ/giám sát, ngưỡng, retention, camera, update check | Phụ huynh | Vận hành đúng lựa chọn | `AppSettings` | Theo vòng đời cài đặt | Parent Mode (PIN) | Không | Trung bình |
| Xác thực | hash PIN/recovery, salt, số lần sai, lockout | Phụ huynh | Chống truy cập trái phép | `ParentCredentials` | Theo vòng đời cài đặt | Tiến trình app | Không | Cao (bảo mật) |
| Phiên học | start/end, heartbeat, counters, confidence, blocked count, note | App/service | Báo cáo thời gian học | `StudySessions` | 365 ngày (cấu hình) | Parent Mode | Không | Trung bình |
| Mẫu hoạt động | app, process, window title đã làm sạch, domain/URL đã làm sạch, category, idle, online class | Hệ điều hành/UIA | Phân loại và báo cáo | `ActivitySamples` | 30 ngày (cấu hình) | Parent Mode/CSV | Không | **Cao** (title có thể chứa tên tài liệu) |
| Sự kiện tập trung & chỉ số Ánh mắt/Ngáp (Phase 9) | state, `ReasonCode` (`gaze_off_screen`/`drowsy_eyes`/`frequent_yawning`), chỉ số vô hướng `MeanEar`, `PeakMar`, `GazeOffsetRatio`, `YawnCount`, `GazeDistractedSeconds`, `DrowsySeconds`, confidence | Camera ONNX 2 tầng trong RAM + activity | Ước lượng tập trung & nhắc nghỉ mỏi mắt | `AttentionEvents`, `StudySessions` | 90/365 ngày (cấu hình) | Parent Mode/CSV/Báo cáo tổng hợp | Tổng hợp ngày/phiên qua Cloud nếu bật; không lưu frame/landmark | **Cao** (dữ liệu trẻ em) |
| Lần truy cập bị chặn | target type/value, domain/URL đã làm sạch, process, window title, observed via | Block page/watcher/browser extension | Minh bạch nỗ lực truy cập | `BlockedAttempts` | 90 ngày (cấu hình) | Parent Mode | Không | **Cao** |
| URL điều hướng (tạm thời) | URL đã bỏ query/fragment/credentials, tối đa 2048 ký tự | Browser extension | So khớp rule chặn cục bộ | RAM trình duyệt; chỉ URL khớp rule mới đi qua native messaging tới app | Không lưu ở extension | Không | Không | **Cao** khi khớp rule |
| Audit | actor, event type, description, correlation id | App/service | Truy vết thay đổi nhạy cảm | `AuditLogs` | 365 ngày | Hỗ trợ/điều tra | Không | Trung bình |
| Log kỹ thuật | timestamp, level, category, correlation id, message đã redact | App + service | Chẩn đoán lỗi | `%LocalAppData%\EduFocus\logs` (UI), `%ProgramData%\EduFocus\logs` (service) | 14 ngày, 10 MB/tệp | Người dùng máy/Administrators | Không | Trung bình |
| Backup/khôi phục | bản sao DB (mã hóa SQLCipher), bản sao hosts, journal | App/service | Chống mất dữ liệu/khôi phục chặn | `%ProgramData%\EduFocus\backups`, `hosts-backup`, `runtime` | 3 bản backup; hosts xóa sau restore | SYSTEM/Administrators | Không | Trung bình |
| Khóa mã hóa DB | 32 byte ngẫu nhiên trong blob DPAPI `LocalMachine` (`EDUFKEY1`) | App/service | Giải mã DB/backup trên máy | `%ProgramData%\EduFocus\edufocus.key` | Theo vòng đời dữ liệu; xóa cùng thư mục khi uninstall chọn xóa dữ liệu | SYSTEM/Administrators (giải mã bởi tiến trình EduFocus) | Không | **Cao** (bảo mật) |
| Chứng chỉ cục bộ | khóa riêng CA (`EDUCA1` + DPAPI), public root, leaf ngắn hạn theo domain | App/service | Hiển thị trang chặn HTTPS | `%ProgramData%\EduFocus\certificates\block-root-ca.edufocus`; `LocalMachine\Root`; key store của tiến trình | CA theo vòng đời dữ liệu; root gỡ khi bảo vệ OFF/uninstall; leaf bị xóa khi chứng chỉ dispose | SYSTEM/Administrators (khóa CA); tiến trình EduFocus (leaf) | Không | **Cao** (khóa riêng CA) |
| Bản xuất CSV | tổng hợp phiên, app/domain, sự kiện | Phụ huynh | Chia sẻ nội bộ do phụ huynh chọn | `%LocalAppData%\EduFocus\exports` | Đến khi phụ huynh xóa | Phụ huynh | Phụ huynh quyết định | **Cao** |
| Yêu cầu cập nhật | IP, User-Agent | GitHub (khi bật) | Kiểm tra phiên bản | Không lưu cục bộ | Không áp dụng | GitHub | GitHub | Thấp |
| Cloud — ghép nối và thiết bị | tên thiết bị, nền tảng, hash token `efd_`/`efm_`, scope, hash pairing code | Desktop/mobile khi phụ huynh bật | Xác thực thiết bị, thu hồi | SQLite (`Families`, `Devices`, `DeviceTokens`, `PairingSessions`) | Pairing 24 giờ; token tới khi thu hồi/xóa | Backend (hash), phụ huynh qua app | Không (distributor chỉ nhận endpoint/khóa công khai) | **Cao** (bảo mật) |
| Cloud — tóm tắt ngày | localDate, phút học/tập trung, số lần xao nhãng/bị chặn, coverage camera, phút lớp trực tuyến | Desktop (tổng hợp) | Báo cáo tóm tắt trên điện thoại | SQLite (`DailySummaries`) | 180 ngày | Backend, app phụ huynh đã ghép nối | Không | Trung bình (dữ liệu trẻ em, đã tổng hợp) |
| Cloud — cảnh báo | loại `attention_alert`/`protection_off`/`security_alert`/`blocked_attempt`/`activity_alert`, thời điểm, thời lượng, lý do, ngày địa phương | Desktop (sự kiện) | Push và danh sách cảnh báo | SQLite (`SyncEvents`, `Notifications`) | Sync event 7 ngày; notification 30 ngày | Backend, app phụ huynh | Mặc định không chia sẻ bên thứ ba (WSS trực tiếp); nếu dùng fallback Web Push thì UnifiedPush/ntfy nhận metadata + payload mã hóa `{type,date,notificationId}` | Trung bình |
| Cloud — hoạt động phiên (công tắc riêng, bật mặc định khi ghép nối) | tên ứng dụng/website đã làm sạch, số giây, phân loại, ngày/thời gian phiên, trạng thái/nguồn phiên, cờ truncated | Desktop (tổng hợp từ `ActivitySamples`) | Báo cáo hoạt động trên điện thoại và cảnh báo hoạt động mới | SQLite (`SyncEvents`, `SessionReports`, `SessionReportActivities`, `Notifications`) | Sync event 7 ngày; báo cáo 30 ngày; notification 30 ngày | Backend, app phụ huynh đã ghép nối | Mặc định không chia sẻ bên thứ ba (WSS trực tiếp); nếu dùng fallback Web Push thì UnifiedPush/ntfy chỉ nhận payload mã hóa câu chung | **Cao** (tên app/website có thể gợi ý chủ đề riêng tư) |
| Cloud — push WSS và preference (kèm fallback Web Push) | kết nối WSS trong RAM (xác thực `efm_`, IP kết nối, heartbeat); nếu dùng fallback thì lưu thêm UnifiedPush endpoint + khóa công khai Web Push; quiet hours, loại thông báo bật/tắt, log gửi | Mobile/desktop | Đẩy thông báo kịp thời, tôn trọng quiet hours | RAM server (phiên WSS) + SQLite (`PushRegistrations`, `NotificationPreferences`, `Notifications`) | Phiên WSS chỉ trong RAM khi đang kết nối; registration theo thiết bị; log 30 ngày | Backend, app phụ huynh | Không (WSS) / UnifiedPush distributor khi bật fallback | Trung bình |
| Cloud — điều khiển bảo vệ từ xa và trạng thái | `kind` (`enable_protection`/`disable_protection`), `targetDeviceId`, `requestedByDeviceId`, timestamps tạo/giao/hoàn tất/hết hạn 5 phút, mã kết quả; trạng thái bảo vệ `enabled`, `source`, `scheduleOverrideUntilUtc`, `changedAtUtc` | App phụ huynh (lệnh) và desktop (trạng thái + kết quả) | Bật/tắt bảo vệ từ xa không cần gửi PIN, đồng bộ trạng thái lên điện thoại | SQLite cloud (`Commands`, `DeviceProtectionStates`) và SQLite cục bộ (`CloudExecutedCommands`) | Lệnh 30 ngày; trạng thái theo vòng đời thiết bị/gia đình | Backend, desktop và app phụ huynh cùng gia đình | Không | Trung bình (chỉ metadata điều khiển, không chứa PIN hay sinh trắc học) |
| Cloud — khóa công khai X25519 & gói Xem nhanh E2EE (tùy chọn, mặc định tắt) | khóa công khai `X25519` (32B Base64), dấu vân tay `SHA-256`; bản mã `X25519 + HKDF-SHA256 + AES-256-GCM` (`<= 512 KB`, AAD gắn `CommandId|ExpiresUnix`) | Mobile đăng ký khóa (`AndroidKeyStore`); Desktop chụp RAM & mã hóa khi đủ 4 cổng kiểm soát | Phụ huynh xem nhanh trạng thái học tập trong khung giờ đang bật Bảo vệ mà máy chủ không thể đọc | SQLite cục bộ (`CloudTrustedDevices`), SQLite cloud (`DeviceSnapshotKeys`, `EncryptedSnapshots`), RAM điện thoại (`FLAG_SECURE` ≤ 120s) | Khóa công khai theo vòng đời thiết bị; bản mã E2EE tối đa **5 phút** và xóa nguyên tử ngay sau **1 lần tải (`Burn-on-Read`)**; RAM điện thoại tự ghi đè `0` sau ≤ 120s hoặc khi ẩn app | Chỉ điện thoại phụ huynh giữ khóa riêng trong `AndroidKeyStore` (sau khi qua `BiometricPrompt`); máy chủ Cloud hoàn toàn mù nội dung | Không | **Rất cao** (ảnh màn hình/webcam tạm thời, được bảo vệ Zero-Knowledge E2EE) |
| Cloud & Desktop — thuê bao B2C, mã Nhà trường B2B & chứng chỉ `Ed25519` | `PlanCode`, trạng thái gói, mã đơn VietQR/PayOS (không lưu thẻ/tài khoản ngân hàng), mã `EDU-SCH-*` (hash/code), nhãn lớp (`11B5`), chứng chỉ ngoại tuyến `Ed25519` (`LicenseLeases`) | Cổng thanh toán HMAC / Google Play / Quản trị trường học | Mở khóa ứng dụng di động & tính năng Pro, xác minh bản quyền ngoại tuyến 7 ngày + 72h ân hạn | SQLite cloud (`FamilySubscriptions`, `PaymentTransactions`, `SchoolOrganizations`, `SchoolVouchers`, `SchoolSeatAllocations`) & SQLCipher desktop (`LicenseLeases`) | Giao dịch/phân bổ ghế 365 ngày; chứng chỉ cục bộ xóa ngay khi ngắt kết nối; xóa gia đình (`XÓA`) giải phóng ghế & xóa dữ liệu gia đình | Gia đình xem gói của mình; Quản trị trường học **chỉ** xem thống kê số ghế theo lớp (`INV-B2B-01`, bị chặn 401/403 khỏi mọi API dữ liệu gia đình) | Cổng thanh toán chỉ nhận mã đơn & số tiền khi phụ huynh chủ động mua B2C | Trung bình |
| Cloud — audit | actor, action, thời điểm, metadata không chứa token/PIN | Backend | Truy vết ghép nối/thu hồi/xóa/lệnh điều khiển từ xa/thuê bao/vòng đời blob E2EE | SQLite (`CloudAuditLogs`) | 365 ngày | Backend/điều tra | Không | Thấp–trung bình |

**Không có trong data map:** frame/ảnh/video/audio, landmark/embedding khuôn mặt, clipboard, nội dung
trang, lịch sử duyệt đầy đủ, vị trí, danh bạ, email, dữ liệu sinh trắc học. Cloud **không** nhận URL
đầy đủ, query/fragment, tiêu đề cửa sổ, nội dung trang, tên tiến trình, mẫu hoạt động thô, dữ liệu
camera, PIN hay recovery code. Tên ứng dụng/website được gửi mặc định sau khi ghép nối; phụ huynh
có thể tắt chia sẻ hoạt động theo phiên.

**Xử lý trong service:** bản cài MSI chạy `EduFocusProtection` (LocalSystem) để giữ bảo vệ khi UI
đóng. Service chỉ xử lý các nhóm dữ liệu đã có trong bảng trên (cấu hình, phiên học, blocked attempt,
audit, log, backup, chứng chỉ cục bộ cho block page) và không thu thêm nhóm dữ liệu mới;
camera/attention vẫn chạy trong phiên người dùng. IPC giữa UI và service là named pipe cục bộ có ACL,
không gửi dữ liệu ra mạng và không có lệnh cấp chứng chỉ.

**Xử lý trên cloud:** backend chỉ nhận các nhóm "Cloud —" trong bảng trên khi phụ huynh đã ghép nối;
riêng nhóm hoạt động phiên đi kèm công tắc chia sẻ hoạt động (bật mặc định khi ghép nối, có thể
tắt). Token truy cập lưu dạng hash,
endpoint/khóa Web Push lưu để gửi push và bị vô hiệu khi xóa thiết bị/gia đình. Backend không có
quyền truy cập DB cục bộ trên máy tính và không nhận dữ liệu thô.

---

## 4. Đồng ý và minh bạch

- Onboarding bắt buộc hiển thị tóm tắt quyền riêng tư, liên kết mở **toàn văn thông báo** trong ứng
  dụng và hai checkbox: đã đọc thông báo; đã thông báo cho học sinh và nhận đồng ý trong gia đình.
- Bước privacy đứng **trước** bước bật giám sát; nút xem lại thông báo cũng có ngay cạnh tùy chọn
  giám sát và trong Parent Mode.
- Timestamp `PrivacyAcceptedAtUtc`/`GuardianAcknowledgedAtUtc` được lưu bền vững; domain từ chối
  hoàn tất onboarding nếu thiếu consent. Không có đường bỏ qua từ UI.
- Thông báo được cài kèm (`docs/privacy-notice.md` trong thư mục cài đặt), hiển thị trong app và
  liên kết từ README/installer.
- Rút lại đồng ý: tắt giám sát (dừng camera), tắt bảo vệ, hoặc gỡ cài đặt và xóa dữ liệu. Với cloud:
  ngắt kết nối trên desktop (dừng outbox, thu hồi token) hoặc xóa gia đình trên app mobile.
- Kiểm tra cập nhật mặc định tắt; khi bật, UI nêu rõ GitHub thấy IP và không có dữ liệu học tập
  được gửi.
- **Cloud là consent riêng:** màn hình ghép nối nêu rõ tám loại dữ liệu có thể gửi đi, khả năng bật/tắt
  bảo vệ từ xa, cơ chế vận chuyển thông báo đẩy, retention cloud và cách ngắt/xóa; phụ huynh phải xác nhận đã đọc
  privacy notice bản 3.0 và xác thực PIN. Không có đường bật cloud từ onboarding hoặc mặc định.
- **Chia sẻ hoạt động là công tắc riêng thứ hai:** bật mặc định khi ghép nối và đồng ý cloud; UI nêu
  rõ tên ứng dụng/website (không URL/tiêu đề) sẽ được gửi và lưu 30 ngày. Tắt công tắc hoặc ngắt kết
  nối dừng gửi ngay; có thể xóa từng báo cáo hoặc toàn bộ gia đình.
- **Xem nhanh Màn hình & Webcam E2EE là công tắc riêng thứ ba và thứ tư (mặc định tắt):** yêu cầu nhập
  PIN trong Parent Mode trên máy tính để bật độc lập cho *Màn hình* và/hoặc *Webcam*. Không gian Học sinh
  hiển thị công khai trạng thái công tắc này, số lượt xem nhanh trong ngày và luôn bật banner + thông báo tray
  minh bạch mỗi khi ảnh được chụp.
- **Cam kết ranh giới dữ liệu Nhà trường (B2B):** trước khi đổi mã `EDU-SCH-XXXX-XXXX`, ứng dụng hiển thị hộp
  thoại bắt buộc nêu rõ những gì Nhà trường thấy (chỉ số ghế/lớp) và tuyệt đối không thấy (ảnh, web/app, báo cáo tại nhà).

---

## 5. Nguyên tắc tối thiểu hóa và biện pháp kỹ thuật

| Nguyên tắc | Cách thực hiện |
|---|---|
| Tối thiểu hóa dữ liệu | Chỉ lưu app/process/domain/category và sự kiện trạng thái; cloud chỉ nhận tên app/website đã làm sạch + số giây trong report, không URL/title; không lưu frame, landmark, nội dung trang, clipboard |
| Giới hạn mục đích | Dữ liệu chỉ dùng cho báo cáo học tập và vận hành bảo vệ; không quảng cáo, không bán |
| Lưu trữ hạn chế | Retention 30/90/365 ngày + audit 365 + log 14 ngày; retention job hằng ngày |
| Minh bạch | Thông báo đầy đủ trong app/installer; nhãn camera, trạng thái giám sát; báo cáo nêu coverage thấp |
| Bảo vệ dữ liệu | ACL Administrators/SYSTEM, **mã hóa SQLCipher cho DB/WAL/backup**, khóa DPAPI `LocalMachine` không nằm plaintext cạnh DB, hash PBKDF2, redaction log, không log domain/title, không secret trong audit; khóa CA cục bộ cũng dùng DPAPI + ACL và public root bị gỡ khi tắt bảo vệ/gỡ cài đặt |
| Xóa được | Xóa toàn bộ trong Parent Mode (PIN + `XÓA`), uninstall `DELETEUSERDATA=1`, CSV do phụ huynh xóa |
| Không chuyển dữ liệu | Mặc định không cloud/telemetry; update check opt-in chỉ tới GitHub khi phụ huynh bật. Cloud relay chỉ bật khi phụ huynh chủ động ghép nối; tên app/website rời máy mặc định khi đã ghép nối, trừ khi phụ huynh tắt chia sẻ hoạt động |
| Kiểm soát cloud | Token đục 32 byte + hash SHA-256 phía server, scope tối thiểu, thu hồi/xoay vòng; pairing code 8 ký tự hash + hết hạn 10 phút; HTTPS bắt buộc; rate limit + giới hạn batch; Web Push mã hóa, nội dung chung; audit ghép nối/thu hồi/xóa |
| Xóa cloud | Ngắt kết nối (dừng outbox, thu hồi token) hoặc xóa gia đình bằng `XÓA` (cascade); retention cloud 24 giờ–365 ngày |
| Kiểm soát truy cập | Parent Mode khóa sau 5 phút idle, lockout 5 lần/15 phút, PIN không lưu bản rõ |
| An toàn camera | Frame trong RAM, dispose trước khi phát event; không ghi disk/network; camera chỉ mở trong phiên |

**Ghi chú window title:** đây là dữ liệu nhạy cảm tiềm tàng (tên tài liệu). Hiện title được làm sạch,
cắt ngắn, chỉ dùng để phân loại và **không xuất** trong báo cáo/CSV. Thông báo quyền riêng tư nêu rõ
điều này (finding F-42-01). Phương án bỏ lưu title được cân nhắc ở bản sau nếu không cần cho mục
đích học tập; khi đó cần đo lại độ chính xác phân loại.

---

## 6. Đánh giá rủi ro

Thang điểm: Khả năng (L) và Tác động (I) 1–5; mức = L×I (1–6 thấp, 8–12 trung bình, 15–25 cao).

| # | Rủi ro | L | I | Mức | Biện pháp hiện có | Mức còn lại |
|---|---|---|---|---|---|---|
| R1 | Học sinh/người dùng cùng tài khoản Windows đọc dữ liệu nhạy cảm | 3 | 4 | 12 | ACL Administrators/SYSTEM; cảnh báo trong SECURITY; Parent Mode PIN | Trung bình — phụ thuộc tài khoản Windows |
| R2 | CSV xuất ra ngoài bị lộ (email, USB, cloud cá nhân) | 3 | 4 | 12 | Chỉ phụ huynh chủ động xuất; cảnh báo bảo vệ tệp; không auto-upload; escape formula | Trung bình |
| R3 | Window title trong DB chứa tên tài liệu nhạy cảm | 3 | 3 | 9 | Làm sạch/cắt ngắn; không xuất báo cáo/CSV; retention 30/90 ngày; thông báo rõ | Thấp–trung bình |
| R4 | Camera/attention bị hiểu sai hoặc dùng để gán nhãn trẻ | 3 | 3 | 9 | Chỉ ước lượng, hiển thị coverage/confidence, cảnh báo dữ liệu chưa đủ tin cậy; không nhận diện danh tính | Trung bình |
| R5 | Giám sát che giấu/không đồng ý trong gia đình | 2 | 5 | 10 | Onboarding yêu cầu xác nhận đã thông báo cho trẻ; privacy notice hiển thị trước khi bật monitoring và trong MSI; tài liệu nhấn mạnh không hỗ trợ che giấu | Trung bình |
| R6 | Lộ dữ liệu qua log kỹ thuật | 2 | 4 | 8 | Redaction PIN/recovery/token/URL; không log domain/title; log cục bộ 14 ngày | Thấp |
| R7 | Mất máy/ổ đĩa bị truy cập vật lý | 2 | 4 | 8 | ACL; SQLCipher mã hóa DB/WAL/backup; khóa DPAPI `LocalMachine` gắn máy, không có trong backup; BitLocker ngoài phạm vi nhưng vẫn khuyến nghị | Thấp–trung bình — admin/SYSTEM và ổ đĩa đang mở khóa vẫn đọc được |
| R8 | Admin Windows tắt/gỡ/bypass giám sát | 4 | 2 | 8 | Ghi nhận là giới hạn đã biết; service do SCM restart khi crash, watchdog chỉ chống crash ở bản standalone | Trung bình — chấp nhận |
| R9 | Retention/xóa thất bại, dữ liệu sống quá hạn | 2 | 3 | 6 | Batch 500, báo lỗi từng bảng, audit `RetentionApplied`, test tự động | Thấp |
| R10 | Cấu hình sai làm camera bật ngoài phiên | 2 | 4 | 8 | Pipeline chỉ start khi bảo vệ + phiên + monitoring bật; test vòng đời | Thấp |
| R11 | Update check tiết lộ IP cho GitHub | 2 | 1 | 2 | Mặc định tắt; UI giải thích; không gửi dữ liệu học tập | Thấp |
| R12 | Thư viện bên thứ ba có license không phù hợp phát hành thương mại | 2 | 4 | 8 | Inventory tại [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md) + hạ FluentAssertions về 7.2.0 Apache-2.0; rà soát mỗi release | Thấp |
| R13 | Sự cố không được phát hiện/kéo dài | 2 | 5 | 10 | Kênh báo cáo riêng tư; quy trình §8; audit cục bộ | Trung bình — cần diễn tập |
| R14 | Browser extension thu thập/lộ URL ngoài phạm vi rule | 2 | 3 | 6 | Chỉ xử lý URL trong RAM; bỏ query/fragment/credentials; chỉ URL khớp rule đi qua named pipe cục bộ; không storage/telemetry/content script; test quyền và DOM sink mỗi CI | Thấp |
| R15 | Mất file khóa/đổi máy làm dữ liệu không thể khôi phục | 2 | 2 | 4 | Khóa DPAPI gắn máy; fail-closed, không tự tạo khóa đè DB; hướng dẫn giữ `edufocus.key` cùng backup và khôi phục trên cùng máy trong thông báo/SECURITY/schema §18 | Thấp — ảnh hưởng tính sẵn sàng, không rò dữ liệu |
| R17 | Lộ token cloud hoặc endpoint/khóa push | 2 | 5 | 10 | Token đục + hash phía server, so sánh constant-time, không log; endpoint allowlist; scope tối thiểu; thu hồi/xoay vòng; rate limit; audit bất thường | Trung bình — cần thu hồi kịp thời |
| R18 | Backend/VPS bị xâm nhập | 2 | 5 | 10 | Không có dữ liệu thô/URL/camera; SQLite không public; TLS; VAPID private key ngoài repo/image; backup/restore; audit; self-host được | Trung bình |
| R19 | Distributor UnifiedPush/ntfy xử lý metadata giao nhận ngoài Việt Nam (khi bật kênh dự phòng Web Push) | 2 | 3 | 6 | Mặc định dùng WSS trực tiếp tới backend (`Push__WebSocketEnabled=true`), không đi qua bên thứ ba; khi bật fallback Web Push thì payload mã hóa RFC8291 chỉ gồm 3 khóa tối thiểu, cho phép self-host ntfy, nêu rõ trong privacy notice/DPIA | Thấp–trung bình — chỉ phát sinh nếu bật fallback qua dịch vụ bên thứ ba |
| R20 | Lạm dụng ingest/DoS hoặc spam thông báo | 3 | 3 | 9 | Batch ≤ 50/64 KB, rate limit theo token/IP, dedupe và quiet hours, cảnh báo bất thường; tắt thông báo không ảnh hưởng bảo vệ cục bộ | Thấp–trung bình |
| R21 | Phụ huynh hiểu nhầm thông báo là bằng chứng tuyệt đối | 3 | 3 | 9 | Nội dung "ước lượng", hiển thị coverage/độ tin cậy, không kết luận thay phụ huynh | Trung bình |
| R22 | Tên ứng dụng/website trong report cloud tiết lộ chủ đề riêng tư của trẻ | 3 | 4 | 12 | Công tắc riêng bật mặc định khi ghép nối và có thể tắt; chỉ gửi tên đã làm sạch/truncate, không URL/title; lưu 30 ngày; xóa từng report/gia đình; push chỉ có câu chung; nêu rõ trong privacy notice/DPIA | Trung bình — phụ thuộc lựa chọn của phụ huynh |
| R23 | Điện thoại phụ huynh để quên khi đang mở khóa hoặc lộ token `efm_` dẫn đến tắt bảo vệ từ xa trái phép | 2 | 4 | 8 | Tắt bảo vệ bắt buộc xác thực hệ điều hành (`BiometricPrompt` / khóa màn hình Android) mới mỗi lần, không lưu PIN trên điện thoại/cloud; TTL lệnh 5 phút + chống chỉnh đồng hồ bằng monotonic clock; giới hạn 10 lệnh/giờ/thiết bị; banner + thông báo tray minh bạch cho học sinh trên máy tính; phát push `protection_off` tới tất cả điện thoại đã ghép nối; thu hồi thiết bị tức thì | Thấp–trung bình |
| R16 | Lạm dụng root CA cục bộ để mạo danh website trên máy | 1 | 4 | 4 | Khóa riêng CA bảo vệ bằng DPAPI `LocalMachine` + ACL Administrators/SYSTEM; chỉ cài public root khi bảo vệ ON; gỡ trust khi OFF/uninstall; leaf chỉ phát cho domain đang bị chặn, không có IPC ký tùy ý; ghi rõ giới hạn admin/SYSTEM trong SECURITY | Thấp — cần quyền admin/SYSTEM hoặc đọc được file khóa |
| R24 | Lạm dụng tính năng Xem nhanh màn hình/webcam ngoài giờ học hoặc giám sát lén học sinh | 2 | 5 | 10 | Mặc định TẮT; thực thi 4 cổng `INV-SNAP-01` trên desktop (`Protection.IsEnabled == true` + bản quyền `live_snapshot` + đồng thuận PIN cục bộ + khóa `X25519` đã ghim); giới hạn 60s cooldown & tối đa 6 lần/giờ; xác thực `BiometricPrompt` mỗi lần chụp trên điện thoại; bắt buộc hiển thị Toast + Banner minh bạch & nhật ký truy cập cho học sinh; cửa sổ `FLAG_SECURE` chặn chụp màn hình và tự xóa RAM sau 120s | Thấp–trung bình |
| R25 | Máy chủ Cloud Relay bị xâm nhập hoặc tấn công MITM thay khóa khi trung chuyển ảnh Xem nhanh | 2 | 5 | 10 | Mã hóa đầu-cuối Zero-Knowledge `X25519` tạm thời (Forward Secrecy) + `HKDF-SHA256` + `AES-256-GCM` (`INV-SNAP-02`); ghim dấu vân tay khóa `SHA-256` cục bộ trong SQLCipher (`CloudTrustedDevices`) — từ chối cứng nếu máy chủ đổi khóa chưa được phụ huynh duyệt bằng PIN; TTL tối đa 5 phút + xóa nguyên tử ngay lần tải đầu (`Burn-on-Read`) | Thấp |
| R26 | Quản trị viên Nhà trường (gói B2B) truy cập trái phép báo cáo học tập hoặc ảnh chụp tại nhà của học sinh | 2 | 5 | 10 | Cách ly kiến trúc & mật mã `INV-B2B-01`: `SchoolAdminKey` dùng scheme xác thực riêng, bị từ chối cứng (`401`/`403`) trên toàn bộ API dữ liệu gia đình (`/v1/reports/*`, `/v1/snapshots/*`, `/v1/commands/*`, `/v1/notifications/*`) và không có khóa riêng `X25519` của điện thoại phụ huynh; kiểm thử tự động E2E mỗi bản build | Thấp |
| R27 | Màn hình Paywall khi hết hạn gói cản trở quyền xóa dữ liệu cá nhân của gia đình | 2 | 4 | 8 | Bất biến `INV-PRIV-01`: `SubscriptionPaywallPage` luôn cung cấp lối thoát miễn phí để xem Thông báo quyền riêng tư, Ngắt ghép nối thiết bị và Xóa vĩnh viễn dữ liệu gia đình (`XÓA`) mà không cần thanh toán trước | Thấp |

Rủi ro cao nhất còn lại là R1/R2/R5 (truy cập gia đình, CSV, đồng thuận), R19 (distributor
UnifiedPush/ntfy xuyên biên giới) và R22 (tên app/website trong report cloud). Các biện pháp bổ
sung: khuyến nghị BitLocker, hướng dẫn phụ huynh
dùng tài khoản Windows riêng cho trẻ, nhắc không gửi CSV qua kênh công khai, duy trì thông báo rõ ràng
trong mọi bản phát hành và hoàn tất đánh giá chuyển dữ liệu xuyên biên giới trước khi bật cloud cho
bản thương mại.

---

## 7. Quy trình yêu cầu chủ thể dữ liệu

1. **Tiếp nhận:** qua GitHub Security Advisory (riêng tư) hoặc kênh liên hệ trong thông báo; không
   nhận dữ liệu nhạy cảm trong issue công khai.
2. **Xác minh:** xác nhận người gửi có liên quan tới thiết bị/gia đình; không yêu cầu PIN/recovery
   code.
3. **Thực hiện:** hướng dẫn thao tác trong app (xóa dữ liệu, tắt giám sát, xuất CSV) hoặc hỗ trợ
   gỡ cài đặt; nhà phát triển không truy cập dữ liệu trên máy nên không thể xóa thay và không thể
   giải mã DB hộ (khóa gắn máy). Nếu người dùng mất `edufocus.key`, hướng dẫn khôi phục bản sao khóa
   trên cùng máy; nếu không còn, dữ liệu 2.0 không thể khôi phục và người dùng có thể xóa/khởi tạo lại.
   Với dữ liệu cloud, hướng dẫn xóa gia đình trong app mobile hoặc thực hiện xóa qua backend (nếu
   nhà phát triển vận hành backend đó) sau khi xác minh chủ gia đình; nêu rõ dữ liệu đã xóa không
   thể khôi phục.
4. **Thời hạn:** xác nhận tiếp nhận trong **72 giờ làm việc**; hướng dẫn/hoàn tất trong **30 ngày**
   kể từ khi xác minh, trừ khi pháp luật yêu cầu khác.
5. **Ghi nhận:** lưu biên nhận tối thiểu (thời điểm, loại yêu cầu, kết quả) **không kèm** dữ liệu
   học tập, PIN hay nội dung nhạy cảm; lưu tối đa 24 tháng.
6. **Từ chối:** nêu lý do hợp pháp và quyền khiếu nại tới cơ quan có thẩm quyền.

---

## 8. Quy trình xử lý sự cố dữ liệu

| Bước | Nội dung | Thời hạn mục tiêu |
|---|---|---|
| Phát hiện | Nhận báo cáo qua kênh riêng tư, log/audit cục bộ, hoặc rà soát phát hành | Ngay khi nhận |
| Phân loại | Xác định loại dữ liệu, số người ảnh hưởng, nguyên nhân, mức rủi ro | ≤ 24 giờ |
| Ngăn chặn | Vô hiệu hóa bản phát hành/tính năng lỗi, hướng dẫn người dùng tắt giám sát/xóa dữ liệu, thu hồi artifact; với cloud: thu hồi token bị ảnh hưởng, vô hiệu push registration, tạm dừng job thông báo nếu cần | ≤ 72 giờ |
| Khắc phục | Vá lỗi, phát hành bản sửa, kiểm thử hồi quy và test bảo mật | Theo mức độ |
| Thông báo | Thông báo cho người bị ảnh hưởng và cơ quan có thẩm quyền theo thời hạn luật định (dự kiến 72 giờ kể từ khi xác nhận; luật sư xác nhận mẫu và thời hạn) | ≤ 72 giờ |
| Hậu kiểm | Ghi biên bản, cập nhật DPIA/risk register, bổ sung test/checklist | ≤ 30 ngày |

**Đầu mối sự cố:** Nguyễn Thành Trung (Product/Release owner) phối hợp với tư vấn pháp lý và đầu mối
an toàn thông tin. Mọi bằng chứng được lưu riêng tư, không chứa PIN/recovery code/dữ liệu học tập
trong báo cáo công khai.

---

## 9. Retention và xóa dữ liệu — ánh xạ triển khai

| Bảng/tệp | Cơ chế | Mặc định | Ghi chú |
|---|---|---|---|
| `ActivitySamples` | `RetentionService` theo `ActivityRetentionDays` | 30 ngày | Không xóa sample của phiên `Active` |
| `AttentionEvents` | `EventRetentionDays` | 90 ngày | Không xóa event còn mở |
| `BlockedAttempts` | `EventRetentionDays` | 90 ngày | `SessionId` chuyển NULL khi session bị xóa |
| `StudySessions` | `SessionRetentionDays` | 365 ngày | Chi tiết xóa trước, session sau |
| `AuditLogs` | Cố định 365 ngày | 365 ngày | Không chứa secret |
| Log kỹ thuật | `FileLogger` (UI + service) rotation | 14 ngày / 10 MB | Redaction trước khi ghi |
| Backup DB | `SqliteBackupStore` | 3 bản | Mã hóa cùng khóa SQLCipher; tạo trước migration; không chứa file khóa |
| Khóa mã hóa DB | `DatabaseKeyStore` (DPAPI `LocalMachine`) | Theo dữ liệu | `%ProgramData%\EduFocus\edufocus.key`; không plaintext; xóa cùng dữ liệu khi uninstall `DELETEUSERDATA=1` |
| Hosts backup | `HostsFileBlocker` | Xóa sau restore/self-heal | Chỉ trong thư mục backup |
| Cloud pairing | Job retention backend | 24 giờ | `PairingSessions` hết hạn/bị claim |
| Cloud sync event | Job retention backend | 7 ngày | Chỉ để chống trùng `ClientEventId` |
| Cloud notification | Job retention backend | 30 ngày | Log gửi, gồm suppressed |
| Cloud command & local dedupe | Job retention backend (`Jobs:CommandDays`) & `CloudCommandWorker` | 30 ngày | `Commands` (cloud) và `CloudExecutedCommands` (desktop); xóa cascade khi xóa gia đình |
| Cloud protection state | Upsert latest-wins theo thiết bị | Theo vòng đời liên kết | `DeviceProtectionStates`; xóa cascade khi thu hồi thiết bị hoặc xóa gia đình |
| Cloud session report | Job retention backend | 30 ngày | `SessionReports` + `SessionReportActivities`; xóa theo cascade; xóa riêng qua API |
| Cloud daily summary | Job retention backend | 180 ngày | Upsert latest-wins theo ngày (gồm tổng số lần ngáp & giây lệch ánh mắt/buồn ngủ) |
| Cloud encrypted snapshot | Atomic Burn-on-Read & `CloudMaintenanceService` | Tối đa 5 phút (xóa ngay sau 1 lần đọc) | `EncryptedSnapshots`; không bao giờ chứa ảnh gốc plaintext |
| Cloud & local license / billing | Job retention & Unlink cleanup | 365 ngày (cloud) / xóa ngay khi Unlink (desktop) | `LicenseLeases` (desktop SQLCipher), `FamilySubscriptions` & `SchoolSeatAllocations` (xóa/thu hồi cascade khi xóa gia đình `XÓA`) |
| Cloud audit | Job retention backend | 365 ngày | Không chứa token/PIN/ảnh |
| CSV | Người dùng | Không tự xóa | Nằm ngoài DB; UI nhắc bảo vệ tệp |

Xóa toàn bộ dữ liệu trong Parent Mode xóa sample → event → blocked attempt → session không `Active`
theo batch 500, giữ settings/PIN/audit và dữ liệu phiên đang chạy, chạy `VACUUM` best-effort và ghi
audit `DataDeleted`. Lỗi từng bảng được báo rõ, không báo thành công giả.

**Xóa dữ liệu cloud:** `DELETE /v1/family` với body `{"confirmation":"XÓA"}` xóa cascade gia đình, thiết bị, token,
push registration, tóm tắt, báo cáo hoạt động phiên, lệnh điều khiển từ xa (`Commands`), trạng thái bảo vệ (`DeviceProtectionStates`), notification và sync event, sau đó thu hồi mọi token còn lại; desktop
nhận `401` ở lần sync kế tiếp và tự tắt cloud. Ngắt kết nối chỉ dừng gửi/thu hồi token desktop, không
xóa dữ liệu cloud — UI phải phân biệt rõ hai thao tác.

---

## 10. Rà soát và ký duyệt

- Rà soát lại DPIA **trước mỗi bản phát hành lớn**, khi thêm nhóm dữ liệu/tính năng mới, khi đổi
  retention/chia sẻ, hoặc khi có sự cố; tối thiểu **mỗi 12 tháng**.
- Kết quả rà soát được ghi vào [release-checklist.md](./release-checklist.md) §2.2/§2.7.
- Kết quả kiểm thử E2E và kiểm tra dữ liệu/quyền riêng tư được ghi vào
  [phase8-e2e-checklist.md](./phase8-e2e-checklist.md) và
  [phase9-e2e-checklist.md](./phase9-e2e-checklist.md) trước mỗi bản phát hành cloud/thương mại.
- Hồ sơ cần được luật sư/DPO ký duyệt và lưu cùng tài liệu phát hành tối thiểu 365 ngày.

| Vai trò | Tên | Ngày | Kết luận |
|---|---|---|---|
| Product/Release owner | Nguyễn Thành Trung | 2026-12-12 | Hoàn chỉnh về kỹ thuật cho Phase 8 & Phase 9 (ADR-23 AI Ánh mắt/Ngáp RAM, ADR-24 Xem nhanh E2EE Burn-on-Read, ADR-25 Bản quyền B2C/B2B Nhà trường), chờ rà soát pháp lý |
| Kỹ thuật bảo mật | | | |
| Tư vấn pháp lý/DPO | | | |
| Quản lý phát hành | | | |

---

## 11. Kết luận

EduFocus xử lý dữ liệu nhạy cảm của trẻ nhưng áp dụng kiến trúc local-first, không lưu frame/video,
không nhận diện danh tính, không upload mặc định, có retention/xóa và ACL. Cloud relay tùy chọn gửi
tám loại sự kiện tổng hợp và hỗ trợ bật/tắt bảo vệ từ xa có TTL 5 phút (xác thực sinh trắc học cục bộ
khi tắt, không truyền PIN); tên ứng dụng/website rời máy mặc định sau khi ghép nối (có thể tắt), thông
báo đẩy mặc định đi qua WSS trực tiếp tới backend (không qua bên thứ ba, chỉ dùng UnifiedPush/ntfy khi
bật fallback), có token hash/thu hồi và xóa cascade — bề mặt backend cùng trường hợp bật fallback xuyên
biên giới cần được tư vấn pháp lý và kiểm thử bảo mật xác nhận trước khi phát hành thương mại.
xác nhận trước phát hành. Các rủi ro chính còn lại liên quan tới môi trường gia đình (tài khoản Windows
dùng chung, CSV do phụ huynh chia sẻ), đồng thuận trong gia đình, tên app/website trong báo cáo
hoạt động và xử lý xuyên biên giới qua distributor; các biện pháp giảm thiểu đã được ghi trong
thông báo và hướng dẫn.

Hồ sơ đã đủ để chuyển tư vấn pháp lý. **Không phát hành thương mại** cho tới khi:
luật sư/DPO xác nhận vai trò pháp lý và mẫu hồ sơ; thông báo quyền riêng tư được duyệt; danh sách
license bên thứ ba được rà soát; và các finding P0/P1 của checklist phát hành được đóng.
