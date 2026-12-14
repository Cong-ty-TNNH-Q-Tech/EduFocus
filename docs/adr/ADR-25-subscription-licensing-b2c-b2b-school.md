# ADR-25: Hệ thống Thương mại hóa, Gói Thuê bao Phụ huynh Cá nhân (B2C) và Gói Tập thể Nhà trường (B2B Institutional)

- **Status:** Proposed (Phase 9 — Ready for Implementation)
- **Date:** 2026-12-11
- **Issues:** [#181](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/181) (Epic), [#186](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/186), [#187](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/187), [#188](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/188), [#189](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/189), [#190](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/190), [#194](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/194)
- **Related:** [ADR-20](./ADR-20-optional-cloud-relay.md), [ADR-23](./ADR-23-eye-gaze-and-yawn-attention.md), [ADR-24](./ADR-24-remote-live-snapshot-screen-webcam.md), [phase9-capability-and-roadmap.md](../phase9-capability-and-roadmap.md)

## 1. Bối cảnh & Mục tiêu Kinh doanh – Kỹ thuật

Để đưa EduFocus vận hành thực tế bền vững cho khách hàng hộ gia đình và các trường phổ thông (THCS / THPT / Trung tâm giáo dục), ứng dụng di động `EduFocus Phụ huynh` và hệ thống Cloud/Desktop cần cơ chế quản lý bản quyền & thanh toán hỗ trợ hai mô hình thương mại chính:

1. **Gói Cá nhân / Gia đình (`Individual / Family Plan` — B2C):** Phụ huynh tự đăng ký và thanh toán trực tiếp ngay từ ứng dụng điện thoại theo chu kỳ **Tháng** hoặc **Năm** (có thể kèm **Dùng thử 14 ngày** cho gia đình ghép nối lần đầu).
2. **Gói Tập thể Nhà trường (`School / Institutional Seat Plan` — B2B2C):** Nhà trường hoặc tổ chức giáo dục ký hợp đồng mua theo lô số lượng học sinh (**Seat Pool**, ví dụ 200 / 500 / 2.000 suất theo học kỳ hoặc năm học). Nhà trường phát **Mã kích hoạt trường/lớp (`EDU-SCH-XXXX-XXXX`)** cho phụ huynh; phụ huynh chỉ cần nhập mã trên ứng dụng điện thoại để mở khóa toàn bộ tính năng mà không phải tự thanh toán lẻ.

Đồng thời, kiến trúc cấp phép phải giải quyết 3 bài toán kỹ thuật khó:
- **Chống sửa file bản quyền cục bộ** trên máy tính Windows (học sinh không thể sửa SQLite/JSON để giả mạo gói Pro).
- **Hoạt động ngoại tuyến bền bỉ (Offline-Resilient Lease):** Khi máy tính gia đình mất mạng vài ngày, các tính năng đã mua (như lịch học, AI nhận diện ánh mắt & ngáp cục bộ) vẫn tiếp tục hoạt động trơn tru trong thời hạn thuê bao hợp lệ.
- **Ranh giới quyền riêng tư tuyệt đối giữa Nhà trường và Gia đình:** Nhà trường trả tiền gói tập thể nhưng **không bao giờ** có quyền xem ảnh chụp màn hình/webcam hay nhật ký sinh hoạt tại nhà của học sinh.

---

## 2. Cấu trúc Gói Sản phẩm & Ma trận Quyền lợi (Entitlement Matrix)

Hệ thống kiểm tra quyền tính năng dựa trên tập cờ quyền (`EntitlementFlags`) thay vì hardcode tên gói trong code giao diện, giúp dễ dàng điều chỉnh gói cước về sau.

| Quyền tính năng (`EntitlementCode`) | Dùng thử 14 ngày (`trial_family`) | Hết hạn / Chưa mua (`expired_unlicensed`) | Gói Cá nhân Gia đình (`b2c_family_monthly` / `yearly`) | Gói Tập thể Nhà trường (`b2b_school_seat`) |
|---|---|---|---|---|
| **Chặn Chatbot AI & Lịch bảo vệ cục bộ trên PC** | ✅ Đầy đủ | ✅ Duy trì bảo vệ cơ bản đã cài trên PC | ✅ Đầy đủ | ✅ Đầy đủ |
| **Truy cập App Phụ huynh Android (`mobile_app_access`)** | ✅ Đầy đủ | 🔒 Khóa màn hình Paywall (chỉ cho phép Xem gói / Nhập mã trường / Xóa dữ liệu `XÓA`) | ✅ Đầy đủ (tối đa 3 PC + 3 Điện thoại) | ✅ Đầy đủ (1–2 PC học sinh + 2 Điện thoại phụ huynh / 1 suất ghế) |
| **Thông báo đẩy WSS & Điều khiển bật/tắt từ xa (`remote_control`)** | ✅ Đầy đủ | 🔒 Yêu cầu kích hoạt gói | ✅ Đầy đủ | ✅ Đầy đủ |
| **AI Ánh mắt (Iris Gaze) & Nhận dạng Ngáp (`advanced_attention_ai`)** | ✅ Đầy đủ | 🔒 Tự lùi về Head-Pose cơ bản | ✅ Đầy đủ | ✅ Đầy đủ |
| **Xem nhanh Màn hình & Webcam E2EE (`live_snapshot`)** | ✅ (Giới hạn 30 lần/ngày) | 🔒 Yêu cầu kích hoạt gói | ✅ Đầy đủ (6 lần/giờ, E2EE) | ✅ Theo chính sách gói trường (chỉ Phụ huynh đã ghép nối được xem!) |
| **Báo cáo 30–365 ngày & Xuất CSV (`extended_reports`)** | ✅ Đầy đủ | 🔒 Chỉ xem tóm tắt ngày hôm nay trên PC | ✅ Đầy đủ | ✅ Đầy đủ |

> **Chính sách tuân thủ quyền dữ liệu khi hết hạn gói (`GDPR / NĐ 13/2023 Compliance`):**
> Ngay cả khi gói thuê bao trên ứng dụng điện thoại đã hết hạn (`expired_unlicensed`) và màn hình chính của App chuyển sang giao diện **Paywall yêu cầu gia hạn hoặc nhập mã trường**, người dùng **luôn luôn** truy cập được nút **Ngắt kết nối / Xóa toàn bộ dữ liệu gia đình (`XÓA`)** và tải Thông báo quyền riêng tư mà không bao giờ bị giam dữ liệu sau bức tường thu phí!

---

## 3. Kiến trúc Cấp phép & Thanh toán Xuyên Nền Tảng

```mermaid
flowchart TB
    subgraph Providers["Cổng Thanh toán & Quản trị Trường học"]
        P1["VietQR / PayOS / SePay Webhook (VN)"]
        P2["Google Play Billing RTDN (Android Store)"]
        P3["School Admin API / Bulk Seat Manager"]
    end

    subgraph Cloud["EduFocus Cloud API (.NET 10)"]
        SUB["Subscription & Entitlement Engine"]
        SEAT["School Organization & Seat Voucher Service"]
        SIGN["Ed25519 License Lease Signer (Private Key)"]
    end

    subgraph Clients["Thiết bị Gia đình"]
        MOB["App Phụ huynh Android (Paywall + Voucher + Billing UI)"]
        DESK["Desktop WPF + Service (Ed25519 Public Key Verifier)"]
    end

    P1 -- "HMAC-SHA256 Verified Webhook" --> SUB
    P2 -- "PurchaseToken Server Verification" --> SUB
    P3 -- "Issue Seat Batch EDU-SCH-*" --> SEAT
    MOB -- "1. Mua gói Cá nhân / Nhập Mã Trường" --> SUB
    SEAT --> SUB
    SUB --> SIGN
    SIGN -- "2. Signed LicenseLeaseToken (JWT EdDSA, 7d lease + 72h grace)" --> MOB
    SIGN -- "3. Piggyback / GET /v1/license/lease" --> DESK
```

### 3.1. Mô hình Thực thể Cơ sở Dữ liệu trên Cloud (`EduFocus.Cloud.Data`)

1. **`SubscriptionPlans`** (Danh mục gói chuẩn):
   - `Code` (`PK`, ví dụ `b2c_family_monthly`, `b2c_family_yearly`, `b2b_school_standard`), `DisplayNameVi`, `DisplayNameEn`, `BillingCycle` (`monthly` | `yearly` | `academic_year`), `PriceVnd`, `Currency`, `MaxDesktopDevices`, `MaxMobileDevices`, `EntitlementsJson`, `IsActive`.
2. **`FamilySubscriptions`** (Trạng thái thuê bao hiện tại của từng `FamilyId`):
   - `Id`, `FamilyId` (unique index cho gói active), `PlanCode`, `Source` (`trial` | `vietqr_payos` | `google_play` | `school_voucher` | `manual_grant`), `Status` (`trialing` | `active` | `past_due` | `grace_period` | `expired` | `cancelled`), `StartedAtUtc`, `CurrentPeriodEndUtc`, `GraceUntilUtc`, `ExternalSubscriptionRef`, `SchoolSeatAllocationId` (nullable), `UpdatedAtUtc`.
3. **`PaymentTransactions`** (Sổ cái giao dịch bất biến & chống xử lý trùng Webhook):
   - `Id`, `FamilyId`, `Provider` (`payos` | `google_play` | `stripe`), `ProviderTransactionId` (unique index đảm bảo idempotency tuyệt đối khi cổng thanh toán bắn lặp webhook!), `OrderCode`, `PlanCode`, `AmountVnd`, `Currency`, `Status` (`pending` | `paid` | `failed` | `refunded`), `CreatedAtUtc`, `PaidAtUtc`, `RawWebhookHashSha256`.
4. **`SchoolOrganizations`** (Hợp đồng Tập thể Nhà trường):
   - `Id`, `SchoolCode` (unique, ví dụ `THPT-CHUYEN-TN`), `SchoolName`, `Province`, `ContactEmail`, `PlanCode`, `TotalPurchasedSeats`, `ActivatedSeatsCount`, `ContractStartsAtUtc`, `ContractExpiresAtUtc`, `AllowLiveSnapshotFeature` (cho phép trường bật/tắt tính năng snapshot trong gói trường), `AdminApiKeyHash`, `Status` (`active` | `suspended` | `expired`).
5. **`SchoolVouchers` & `SchoolSeatAllocations`** (Mã kích hoạt Tập thể):
   - Hỗ trợ **2 chế độ cấp mã linh hoạt** cho nhà trường:
     - **Chế độ A — Mã riêng từng học sinh (`Single-Use Voucher`):** Trường xuất file CSV gồm $N$ mã độc lập `EDU-SCH-8F3K-92MA` (mỗi mã dùng 1 lần cho 1 `FamilyId`, gắn nhãn khối/lớp tùy chọn như `11B5`, `10C1` để thống kê số lượng kích hoạt theo lớp).
     - **Chế độ B — Mã chung theo Lớp kèm hạn mức ghế (`Class Pool Code`):** Giáo viên chủ nhiệm nhận mã lớp có `MaxRedemptions = 45` và hạn nhập mã 14 ngày.
   - Ràng buộc an toàn (`Concurrency Guard`): Khi đổi mã (`POST /v1/billing/redeem-voucher`), sử dụng giao dịch nguyên tử kiểm tra `ActivatedSeatsCount < TotalPurchasedSeats` và `CurrentPeriodEndUtc = SchoolOrganization.ContractExpiresAtUtc`.

### 3.2. Trừu tượng hóa Cổng Thanh toán Gói Cá nhân (`IBillingGateway`)

Thiết kế theo mẫu **Ports & Adapters** trong `EduFocus.Cloud.Api/Billing/` để dễ dàng bật cổng thanh toán phù hợp môi trường triển khai:
- **`VietQrPayOsBillingGateway` (Ưu tiên triển khai mặc định tại Việt Nam):**
  - Phụ huynh chọn gói Cá nhân (ví dụ *Gói Gia đình Tháng* hoặc *Gói Gia đình Năm tiết kiệm 30%*) trên App Android → API `POST /v1/billing/checkout` tạo đơn hàng có `OrderCode` duy nhất và trả về **`QrPayload` (chuẩn EMVCo VietQR Napas247) + `CheckoutUrl`**.
  - App Android hiển thị ngay mã QR ngân hàng kèm nút *"Mở ứng dụng Ngân hàng"* hoặc sao chép nội dung chuyển khoản tự động.
  - Ngay khi phụ huynh quét thanh toán thành công (2–5 giây), Webhook `POST /v1/billing/webhooks/payos` xác minh chữ ký **HMAC-SHA256**, kích hoạt `FamilySubscriptions` (`Status = active`), và bắn sự kiện đẩy tức thì `subscription_updated` qua kênh **`WSS /v1/push/stream`** để màn hình điện thoại tự động mở khóa ngay lập tức!
- **`GooglePlayBillingVerifier` (Cho bản phân phối qua Google Play Store):**
  - Endpoint `POST /v1/billing/google-play/verify` xác minh `purchaseToken` và `productId` với Google Play Developer API, gắn `obfuscatedAccountId = SHA256(FamilyId)` chống dùng 1 giao dịch kích hoạt cho nhiều gia đình.
- **`SandboxBillingGateway` (Cho môi trường Demo trước Hội đồng chấm điểm & Kiểm thử CI/E2E):**
  - Chỉ cho phép bật khi cấu hình tường minh `Billing:Provider = "Sandbox"` (bị chặn bởi `ValidateOnStart` nếu `Environment == Production` và `AllowSandboxInProduction == false`); hỗ trợ mô phỏng thanh toán VietQR thành công sau 1 chạm để trình diễn trực tiếp trước Hội đồng giám khảo!

### 3.3. Chứng chỉ Bản quyền Ký Số Ngoại tuyến (`Ed25519 License Lease`)

Để Desktop (`EduFocus.WPF` + `EduFocus.Service`) biết chính xác quyền tính năng (`advanced_attention_ai`, `live_snapshot`, `extended_reports`) mà không thể bị can thiệp cục bộ:
1. Cloud API giữ khóa bí mật `Billing:LicenseSigningPrivateKeyPem` (**Ed25519**); Desktop nhúng khóa công khai tương ứng `LicenseSigningPublicKey`.
2. Endpoint `GET /v1/license/lease` (gọi định kỳ 24 giờ/lần bởi `CloudSyncWorker` hoặc ngay khi nhận tín hiệu thay đổi gói) trả về chuỗi token gọn nhẹ `eflic_v1.<payloadBase64Url>.<ed25519SignatureBase64Url>`:
   ```json
   {
     "ver": 1,
     "fam": "family-guid",
     "dev": "desktop-device-guid",
     "plan": "b2b_school_standard",
     "org": "Trường THPT ...",
     "ent": ["mobile_app_access", "remote_control", "advanced_attention_ai", "live_snapshot", "extended_reports"],
     "iat": 1796980000,
     "subExp": 1828516000,
     "leaseExp": 1797584800,
     "graceExp": 1797844000
   }
   ```
3. Desktop xác minh chữ ký `Ed25519` và khớp `DesktopDeviceId` + đồng hồ đơn điệu (`IMonotonicClockPort`), sau đó lưu vào bảng `LicenseLeases` trong SQLCipher.
   - Nếu máy tính mất mạng 5 ngày: vì `now <= leaseExp` (7 ngày) + `graceExp` (+72 giờ), toàn bộ tính năng AI Ánh mắt & Ngáp vẫn hoạt động 100% không gián đoạn.
   - Nếu người dùng sửa dữ liệu cột trong file DB hoặc thay token của máy khác: chữ ký `Ed25519` hoặc `DesktopDeviceId` không khớp → `ILicenseEntitlementService` từ chối ngay lập tức!

---

## 4. Ranh giới Quyền Riêng tư Giữa Nhà trường và Gia đình (Bất biến Bắt buộc)

Khi gia đình kích hoạt bằng **Mã Tập thể Nhà trường (`EDU-SCH-...`)**:
1. Màn hình nhập mã hiển thị hộp thoại minh bạch rõ ràng trước khi xác nhận:
   - **Những gì Nhà trường thấy:** Trạng thái mã ghế đã được kích hoạt, lớp học gắn với mã (ví dụ `11B5`) và ngày hết hạn năm học.
   - **Những gì Nhà trường TUYỆT ĐỐI KHÔNG thấy:** Ảnh chụp màn hình, ảnh webcam, danh sách trang web/ứng dụng con dùng ở nhà, thời điểm bật/tắt bảo vệ và mọi thông báo riêng của gia đình.
2. Trong `EduFocus.Cloud.Api`, các endpoint Quản trị Nhà trường (`/v1/school-admin/*`) sử dụng scheme xác thực hoàn toàn tách biệt (`SchoolAdminApiKey` / `SchoolAdminBearer`) và **chỉ truy vấn được bảng `SchoolOrganizations`, `SchoolVouchers`, `SchoolSeatAllocations`** — không có bất kỳ khóa ngoại hay quyền truy vấn nào đọc sang `EncryptedSnapshots`, `SessionReports`, `DailySummaries` hay `Notifications` của gia đình!
