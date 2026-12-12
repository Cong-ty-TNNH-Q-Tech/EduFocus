# Đặc tả Tổng thể Phase 9 (SRS & Construction Blueprint): AI Ánh mắt/Ngáp, Xem nhanh Màn hình/Webcam E2EE & Thương mại hóa B2C/B2B

- **Phiên bản tài liệu:** 1.0 (Phase 9 Blueprint)
- **Ngày lập:** 2026-12-11
- **Tài liệu kiến trúc thành phần:**
  - [ADR-23: Nhận dạng Ánh mắt (Iris Gaze) & Ngáp (Yawn Detection)](./adr/ADR-23-eye-gaze-and-yawn-attention.md)
  - [ADR-24: Chụp màn hình & Webcam theo yêu cầu có Mã hóa Đầu-Cuối (E2EE Live Snapshot)](./adr/ADR-24-remote-live-snapshot-screen-webcam.md)
  - [ADR-25: Hệ thống Gói Thuê bao Phụ huynh Cá nhân (B2C) & Tập thể Nhà trường (B2B)](./adr/ADR-25-subscription-licensing-b2c-b2b-school.md)

---

## 1. Tuyên bố Năng lực Sản phẩm (Capability Statement)

**CAPABILITY:**
Nâng cấp hệ sinh thái EduFocus từ bản MVP miễn phí sang nền tảng giáo dục số hoàn chỉnh sẵn sàng thương mại hóa cho **Phụ huynh cá nhân (B2C)** và **Nhà trường phổ thông (B2B)**:
1. Trên máy tính Windows 11, hệ thống nhận diện chính xác hơn trạng thái mất tập trung và mệt mỏi nhờ phân tích **hướng nhìn mống mắt (Iris Gaze)**, **tỷ lệ nhắm mắt (EAR/PERCLOS)** và **hành vi ngáp (Yawn MAR)** hoàn toàn trên RAM.
2. Trên ứng dụng di động `EduFocus Phụ huynh`, phụ huynh có gói bản quyền hợp lệ có thể **yêu cầu xem ảnh chụp màn hình và ảnh webcam tức thời** của máy tính học sinh trong khung giờ bảo vệ thông qua kênh **mã hóa đầu-cuối Zero-Knowledge E2EE** kèm thông báo minh bạch công khai trên màn hình học sinh.
3. Toàn bộ ứng dụng di động và các tính năng nâng cao trên máy tính được vận hành bởi **Hệ thống Cấp phép & Thanh toán Đa mô hình**: mua gói Cá nhân qua VietQR/PayOS/Google Play hoặc kích hoạt hàng loạt bằng **Mã Tập thể Nhà trường (`EDU-SCH-...`)** với chứng chỉ ký số `Ed25519` hoạt động ổn định cả khi ngoại tuyến.

---

## 2. Ràng buộc & Bất biến Hệ thống (System Invariants)

1. **Bất biến Bộ nhớ Thị giác (`INV-VIS-01`):** Pipeline nhận dạng ánh mắt & ngáp (478 điểm Face Mesh/Iris) chạy định kỳ 1.5–2 FPS chỉ xuất các chỉ số vô hướng (`EAR`, `MAR`, `GazeRatio`, `YawnCount`), tuyệt đối không lưu ảnh hay vector khuôn mặt xuống đĩa.
2. **Bất biến Chống Chụp Lén & Ngoài Giờ Học (`INV-SNAP-01`):** Desktop **từ chối cứng** mọi lệnh `capture_snapshot` nếu một trong các điều kiện sau không thỏa: `Protection.IsEnabled == true` **VÀ** `CloudLink.HasLiveSnapshotConsent == true` **VÀ** `License.HasEntitlement("live_snapshot")` **VÀ** `RecipientPublicKey` khớp khóa đã ghim. Mỗi lần chụp bắt buộc hiển thị Toast minh bạch trên màn hình học sinh và ghi `AuditLogs`.
3. **Bất biến Mù Máy chủ (`INV-SNAP-02`):** Máy chủ Cloud Relay không bao giờ nhận được ảnh gốc (plaintext JPEG/PNG/WebP); chỉ lưu gói mã hóa `X25519 + AES-256-GCM` tối đa `512 KB`, TTL tối đa `5 phút` và xóa ngay sau lần tải thành công đầu tiên (`Burn-on-Read`).
4. **Bất biến Cách ly Dữ liệu Nhà trường (`INV-B2B-01`):** Quản trị viên Nhà trường trong gói Tập thể chỉ quản lý số lượng ghế (`Seats`) và mã kích hoạt (`Vouchers`), không có khóa mật mã hay API đọc báo cáo/ảnh chụp tại nhà của học sinh.
5. **Bất biến Quyền Xóa Dữ liệu Miễn phí (`INV-PRIV-01`):** Màn hình Paywall khi hết hạn gói thuê bao trên App Android luôn cho phép phụ huynh thực hiện thao tác ngắt ghép nối hoặc xóa sạch dữ liệu gia đình (`XÓA`) mà không bắt buộc thanh toán trước.

---

## 3. Danh mục Ca sử dụng Mới (Use Cases UC21 – UC26)

| Mã UC | Tên Ca sử dụng | Tác nhân chính | Điều kiện tiên quyết | Luồng chính & Kết quả đầu ra |
|---|---|---|---|---|
| **UC21** | Hiệu chuẩn hướng nhìn 3 giây & Giám sát Ánh mắt + Ngáp | Học sinh & Phụ huynh | Máy tính có webcam, quyền `advanced_attention_ai` | Học sinh nhìn điểm tâm màn hình 3s để lưu offset; trong giờ học hệ thống phát hiện liếc mắt khỏi màn hình, PERCLOS cao hoặc ngáp $\ge 3$ lần/10 phút, nhắc nghỉ ngắn và tổng hợp vào báo cáo phiên. |
| **UC22** | Cấp quyền đồng thuận Xem nhanh Màn hình / Webcam trên PC | Phụ huynh & Học sinh | Đã ghép nối Cloud Relay, nhập đúng mã PIN phụ huynh | Phụ huynh bật riêng từng công tắc *Màn hình* / *Webcam* trong Parent Mode và tích xác nhận đã trao đổi với con; Không gian Học sinh hiển thị trạng thái công khai. |
| **UC23** | Yêu cầu Xem nhanh Màn hình & Webcam E2EE từ App Điện thoại | Phụ huynh (App Android) | Gói thuê bao có `live_snapshot`, máy tính đang bật Bảo vệ | Phụ huynh chọn chế độ chụp → xác thực Vân tay/Khuôn mặt → Desktop chụp trên RAM, hiện Toast cho học sinh, mã hóa X25519+AES-GCM đẩy lên Cloud → App tải 1 lần, xóa trên Cloud và mở trên màn hình `FLAG_SECURE` tự đóng sau 120s. |
| **UC24** | Mua & Gia hạn Gói Cá nhân trên App Phụ huynh | Phụ huynh (App Android) | Đã ghép nối gia đình | Phụ huynh chọn Gói Tháng / Gói Năm → tạo mã thanh toán VietQR/PayOS (hoặc Google Play) → Webhook xác thực HMAC → mở khóa tức thì qua WSS và cấp chứng chỉ `Ed25519` mới cho PC. |
| **UC25** | Nhà trường Khởi tạo Hợp đồng Tập thể & Phát hành Mã Ghế | Quản trị viên Nhà trường | Hợp đồng B2B được tạo trên Cloud | Hệ thống tạo `SchoolOrganization` với hạn ngạch $N$ ghế → xuất lô mã `EDU-SCH-XXXX-XXXX` theo danh sách lớp (CSV) để phát cho phụ huynh/học sinh. |
| **UC26** | Phụ huynh Kích hoạt Bản quyền bằng Mã Tập thể Nhà trường | Phụ huynh (App Android / PC) | Có mã `EDU-SCH-...` còn hiệu lực và còn ghế trống | Phụ huynh xem rõ hộp thoại cam kết ranh giới dữ liệu trường học → nhập mã → hệ thống trừ 1 ghế nguyên tử, kích hoạt đầy đủ tính năng tới hết năm học của trường. |

---

## 4. Thiết kế Lược đồ Cơ sở Dữ liệu & Migration

### 4.1. Desktop SQLite (`src/EduFocus.SqliteDataAccess`)

1. **Migration `AddGazeAndYawnAttentionMetrics`:**
   - `AttentionEvents`: thêm `ReasonCode TEXT NULL`, `MeanEar REAL NULL`, `PeakMar REAL NULL`, `GazeOffsetRatio REAL NULL`.
   - `SessionSummaries`: thêm `YawnCount INTEGER NOT NULL DEFAULT 0`, `GazeDistractedSeconds INTEGER NOT NULL DEFAULT 0`, `DrowsySeconds INTEGER NOT NULL DEFAULT 0`.
   - `AppSettings`: thêm `EnableEyeGazeTracking INTEGER NOT NULL DEFAULT 1`, `EnableYawnDetection INTEGER NOT NULL DEFAULT 1`, `AllowNoteTakingDownGaze INTEGER NOT NULL DEFAULT 0`, `GazeCalibrationOffsetX REAL NOT NULL DEFAULT 0`, `GazeCalibrationOffsetY REAL NOT NULL DEFAULT 0`.
2. **Migration `AddSnapshotConsentAndTrustedKeys`:**
   - `CloudLinks`: thêm `ScreenSnapshotConsentAtUtc INTEGER NULL`, `WebcamSnapshotConsentAtUtc INTEGER NULL`.
   - Bảng mới `CloudTrustedDevices`: `DeviceId TEXT PK`, `FamilyId TEXT NOT NULL`, `DeviceName TEXT NOT NULL`, `SnapshotPublicKeyBase64 TEXT NOT NULL`, `KeyFingerprintSha256 TEXT NOT NULL`, `PinnedAtUtc INTEGER NOT NULL`, `RevokedAtUtc INTEGER NULL`.
3. **Migration `AddLocalLicenseLease`:**
   - Bảng mới `LicenseLeases`: `Id TEXT PK`, `SignedToken TEXT NOT NULL`, `PlanCode TEXT NOT NULL`, `OrganizationName TEXT NULL`, `EntitlementsCsv TEXT NOT NULL`, `SubscriptionExpiresAtUtc INTEGER NOT NULL`, `LeaseExpiresAtUtc INTEGER NOT NULL`, `GraceExpiresAtUtc INTEGER NOT NULL`, `VerifiedAtUtc INTEGER NOT NULL`.

### 4.2. Cloud Backend Database (`cloud/EduFocus.Cloud.Data`)

1. **Migration `AddGazeYawnReportColumns`:**
   - `DailySummaries` & `SessionReports`: thêm `YawnCount INTEGER NOT NULL DEFAULT 0`, `DrowsySeconds INTEGER NOT NULL DEFAULT 0`, `GazeDistractedSeconds INTEGER NOT NULL DEFAULT 0`.
2. **Migration `AddDeviceSnapshotKeysAndEncryptedBlobs`:**
   - `Devices`: thêm `SnapshotPublicKeyBase64 TEXT NULL`, `SnapshotKeyUpdatedAtUtc INTEGER NULL`.
   - `Commands`: thêm `SnapshotMode TEXT NULL`, `PayloadReadyAtUtc INTEGER NULL`.
   - Bảng mới `EncryptedSnapshots`: `CommandId TEXT PK`, `FamilyId TEXT NOT NULL`, `DesktopDeviceId TEXT NOT NULL`, `RecipientDeviceId TEXT NOT NULL`, `Ciphertext BLOB NOT NULL`, `ByteLength INTEGER NOT NULL`, `CreatedAtUtc INTEGER NOT NULL`, `ExpiresAtUtc INTEGER NOT NULL` (Index trên `ExpiresAtUtc` cho `CloudMaintenanceService`).
3. **Migration `AddSubscriptionsAndSchoolLicensing`:**
   - Các bảng mới: `SubscriptionPlans`, `FamilySubscriptions`, `PaymentTransactions`, `SchoolOrganizations`, `SchoolVouchers`, `SchoolSeatAllocations` (chi tiết cột theo [ADR-25 §3.1](./adr/ADR-25-subscription-licensing-b2c-b2b-school.md)).

---

## 5. Tổng hợp Hợp đồng REST & WSS API Mới (`v1`)

| Nhóm | Method & Path | Auth | Chức năng |
|---|---|---|---|
| **Snapshot Key** | `PUT /v1/devices/me/snapshot-key` | `efm_` + `control` | Mobile đăng ký khóa công khai X25519 (32B) |
| **Snapshot Key** | `GET /v1/devices/snapshot-keys` | `efd_` + `control` | Desktop đồng bộ khóa công khai các điện thoại trong gia đình |
| **Snapshot Command** | `POST /v1/commands` (`kind="capture_snapshot"`) | `efm_` + `control` | Yêu cầu chụp nhanh (`mode: screen\|webcam\|both`, TTL 60s, kiểm tra entitlement + rate limit 6/giờ) |
| **Snapshot Blob** | `PUT /v1/snapshots/{commandId}/blob` | `efd_` + `control` | Desktop đẩy gói mã hóa E2EE (`<= 512 KB`) |
| **Snapshot Blob** | `GET /v1/snapshots/{commandId}/blob` | `efm_` + `control` | Điện thoại yêu cầu tải 1 lần duy nhất (xóa ngay sau khi đọc) |
| **Billing Plans** | `GET /v1/billing/plans` | Public / `efm_` | Lấy danh sách gói Cá nhân (Tháng/Năm) và quyền lợi |
| **Subscription Status** | `GET /v1/billing/subscription` | `efm_` / `efd_` | Lấy trạng thái gói hiện tại của gia đình, ngày hết hạn, thông tin ghế trường học (nếu có) |
| **License Lease** | `GET /v1/license/lease` | `efd_` + `sync` | Cấp chứng chỉ bản quyền ký số `Ed25519` cho Desktop lưu ngoại tuyến |
| **B2C Checkout** | `POST /v1/billing/checkout` | `efm_` + `family:admin` | Khởi tạo đơn mua gói Cá nhân, trả về mã VietQR / Checkout URL |
| **Payment Webhook** | `POST /v1/billing/webhooks/{provider}` | HMAC Signature | Nhận xác nhận thanh toán tự động từ PayOS/VietQR/Stripe (idempotent) |
| **Play Store Verify** | `POST /v1/billing/google-play/verify` | `efm_` + `family:admin` | Xác thực giao dịch in-app Google Play Billing |
| **School Voucher** | `POST /v1/billing/redeem-voucher` | `efm_` + `family:admin` | Nhập mã `EDU-SCH-XXXX-XXXX` để nhận suất bản quyền tập thể nhà trường |
| **School Admin** | `POST /v1/school-admin/organizations` | `PlatformAdminKey` | Khởi tạo hợp đồng trường học và hạn ngạch ghế |
| **School Admin** | `POST /v1/school-admin/vouchers/batch` | `SchoolAdminKey` | Phát hành lô mã kích hoạt cho các lớp và xuất danh sách CSV |
| **School Admin** | `GET /v1/school-admin/seats/summary` | `SchoolAdminKey` | Thống kê tỷ lệ ghế đã kích hoạt theo lớp (không lộ dữ liệu học tập cá nhân) |

---

## 6. Đồ thị Phụ thuộc Thực thi cho AI Agent (16-Issue Execution Blueprint)

Để các AI Coding Agent có thể lập trình tuần tự hoặc song song theo từng PR độc lập, toàn bộ Phase 9 được phân rã thành **3 Epic** và **13 Implementation Issues** tự chứa đầy đủ ngữ cảnh (Cold-Start Ready):

```mermaid
flowchart TD
    subgraph TrackA["Track A: AI Ánh mắt & Ngáp (Epic A)"]
        A1["A1: Domain EAR/PERCLOS, Iris Gaze & YawnBoutDetector"]
        A2["A2: FaceMesh + Iris ONNX 2-Stage Adapter in RAM"]
        A3["A3: Desktop SQLite Migration, 3s Calibration UI & Reports"]
        A4["A4: Cloud & Mobile Sync cho chỉ số Ngáp / Ánh mắt"]
        A1 --> A2 --> A3 --> A4
    end

    subgraph TrackC["Track C: Gói Cá nhân B2C & Tập thể Nhà trường B2B (Epic C)"]
        C1["C1: Cloud Licensing Schema, Plans, Entitlements & Ed25519 Signer"]
        C2["C2: B2C Checkout (VietQR/PayOS/Sandbox) & Webhook Idempotency"]
        C3["C3: B2B School Organization, Bulk Seat Vouchers & Admin API"]
        C4["C4: Desktop Ed25519 Offline License Lease & Feature Gating"]
        C5["C5: Mobile Android Paywall, Plan Purchase & School Code Redemption UI"]
        C1 --> C2
        C1 --> C3
        C1 --> C4
        C2 --> C5
        C3 --> C5
    end

    subgraph TrackB["Track B: Xem nhanh Màn hình & Webcam E2EE (Epic B)"]
        B1["B1: X25519 + AES-256-GCM E2EE Envelope & Cloud Ephemeral Blob API"]
        B2["B2: Desktop Consent PIN Gate, Screen/Webcam RAM Capture & Student Toast"]
        B3["B3: Mobile Biometric Live Snapshot Viewer (FLAG_SECURE + Auto-Purge)"]
        C1 --> B1
        B1 --> B2
        B1 --> B3
    end

    D1["D1: Cập nhật Privacy Notice v3.0, DPIA v3.0 & E2E Regression Suite"]
    A4 --> D1
    B2 --> D1
    B3 --> D1
    C4 --> D1
    C5 --> D1
```

### Bảng ánh xạ mã Issue GitHub chính thức (`#179` – `#194`)

| Mã kế hoạch | GitHub Issue | Phân hệ | Phụ thuộc trực tiếp |
|---|---|---|---|
| **Epic A** | [#179](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/179) | Epic: Nhận dạng Ánh mắt (Iris Gaze) & Ngáp (Yawn MAR) trên RAM | — |
| **Epic B** | [#180](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/180) | Epic: Xem nhanh Màn hình & Webcam E2EE từ App Phụ huynh | — |
| **Epic C** | [#181](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/181) | Epic: Gói Cá nhân Phụ huynh (B2C) & Tập thể Nhà trường (B2B) | — |
| **A1** | [#182](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/182) | `EduFocus.Domain`: EAR/PERCLOS-60s, Iris Gaze Fusion & `YawnBoutDetector` | — (Code ngay) |
| **A2** | [#183](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/183) | `EduFocus.Infrastructure.Attention`: ONNX 2 tầng FaceMesh+Iris (478 điểm) trên RAM | `#182` |
| **A3** | [#184](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/184) | `EduFocus.SqliteDataAccess` + `WPF`: Migration, Hiệu chuẩn 3s & Báo cáo phiên | `#182`, `#183` |
| **A4** | [#185](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/185) | `Cloud` + `Mobile`: Đồng bộ chỉ số Ngáp/Ánh mắt & Thông báo đẩy chi tiết | `#184` |
| **C1** | [#186](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/186) | `Cloud`: Schema Thuê bao, bộ máy Entitlements & Ký số `Ed25519 License Lease` | — (Code ngay) |
| **C2** | [#187](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/187) | `Cloud`: Cổng thanh toán B2C (VietQR/PayOS, Google Play, Sandbox) & Webhook HMAC | `#186` |
| **C3** | [#188](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/188) | `Cloud`: Gói Tập thể Nhà trường B2B, lô mã `EDU-SCH-*`, đổi mã nguyên tử & CSV | `#186` |
| **C4** | [#189](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/189) | `Desktop`: Xác minh `Ed25519` ngoại tuyến trong SQLCipher & Mở khóa tính năng Pro | `#186` |
| **C5** | [#190](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/190) | `Mobile`: Cổng Paywall tuân thủ quyền xóa dữ liệu, Mua gói VietQR & Nhập mã Trường | `#186`, `#187`, `#188` |
| **B1** | [#191](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/191) | `Contracts` + `Cloud`: Mật mã E2EE `X25519 + AES-256-GCM` & Kho Blob `Burn-on-Read` | `#186` |
| **B2** | [#192](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/192) | `Desktop`: Đồng thuận PIN, ghim khóa, chụp RAM Màn hình/Webcam & Toast minh bạch | `#189`, `#191` |
| **B3** | [#193](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/193) | `Mobile`: Khóa `AndroidKeyStore`, Sinh trắc học chụp nhanh & Trình xem `FLAG_SECURE` | `#190`, `#191` |
| **D1** | [#194](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/194) | `Docs/Privacy/E2E`: Privacy Notice v3.0, DPIA v3.0 & Kiểm thử tích hợp bảo mật E2E | `#185`, `#189`, `#190`, `#192`, `#193` |

### Thứ tự thực thi khuyến nghị cho AI Agent
1. **Đợt 1 (Nền tảng song song — không đụng file nhau):**
   - `A1` (`EduFocus.Domain.Attention` — thuần thuật toán C# EAR/MAR/Gaze)
   - `C1` (`EduFocus.Cloud.Data` + `EduFocus.Cloud.Contracts` — lõi Subscription, Entitlements & chữ ký `Ed25519`)
2. **Đợt 2 (Mở rộng hạ tầng song song):**
   - `A2` (`EduFocus.Infrastructure.Attention` — ONNX FaceMesh + Iris tầng 2)
   - `C2` (Cổng thanh toán B2C VietQR/PayOS + Webhook) & `C3` (Quản lý Ghế Tập thể Nhà trường B2B & Mã `EDU-SCH-*`)
   - `C4` (Xác minh `Ed25519` ngoại tuyến trên Desktop)
   - `B1` (Giao thức mật mã đầu-cuối `X25519 + AES-256-GCM` & API Blob tự hủy `Burn-on-Read` trên Cloud)
3. **Đợt 3 (Tích hợp UI & Luồng đầu-cuối):**
   - `A3` + `A4` (UI Hiệu chuẩn 3s, Báo cáo Ngáp/Ánh mắt trên WPF & Android)
   - `B2` + `B3` (Chụp RAM + Toast Minh bạch trên Desktop & Trình xem `FLAG_SECURE` trên Android)
   - `C5` (Màn hình Paywall, Thanh toán QR & Nhập Mã Trường trên Android)
4. **Đợt 4 (Pháp lý & Kiểm định phát hành):**
   - `D1` (Cập nhật `docs/privacy-notice.md` v3.0, `docs/dpia.md` v3.0, kiểm thử tích hợp bảo mật E2E toàn hệ thống).
