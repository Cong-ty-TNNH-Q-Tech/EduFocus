# Danh mục Kiểm thử Tích hợp, Bảo mật & Quyền riêng tư Đầu-Cuối — Phase 9

- **Phiên bản:** 3.0 (Phase 9 Commercial & Privacy Verification)
- **Ngày cập nhật:** 2026-12-12
- **Tham chiếu kiến trúc:**
  - [Đặc tả tổng thể Phase 9](./phase9-capability-and-roadmap.md)
  - [ADR-23: Nhận dạng Ánh mắt & Ngáp trên RAM](./adr/ADR-23-eye-gaze-and-yawn-attention.md)
  - [ADR-24: Xem nhanh Màn hình & Webcam E2EE Burn-on-Read](./adr/ADR-24-remote-live-snapshot-screen-webcam.md)
  - [ADR-25: Gói Cá nhân B2C & Tập thể Nhà trường B2B](./adr/ADR-25-subscription-licensing-b2c-b2b-school.md)
  - [Thông báo Quyền riêng tư v3.0](./privacy-notice.md) · [DPIA v3.0](./dpia.md)

---

## 1. Năm Bất biến Hệ thống Bắt buộc (`System Invariants`)

| Mã bất biến | Nội dung kiểm chứng | Kiểm thử tự động bảo chứng | Trạng thái |
|---|---|---|---|
| **`INV-VIS-01`** | Pipeline 2 tầng `YuNet` + `FaceMesh/Iris 478` chạy trên RAM ở ~1.5–2 FPS; schema SQLite Desktop & Cloud tuyệt đối **không** có cột `BLOB` hay tên cột chứa `image`/`frame`/`landmark`/`embedding`/`pixel`. | `SchemaTests`, `CloudSchemaTests`, `TwoStageFaceAndGazeDetectorTests` | Đạt |
| **`INV-SNAP-01`** | Desktop chặn cứng lệnh `capture_snapshot` khi `Protection.IsEnabled == false`, thiếu bản quyền `live_snapshot`, tắt công tắc PIN Màn hình/Webcam, hoặc khóa `X25519` trên server khác khóa đã ghim cục bộ; mỗi lần chụp thành công bắt buộc phát Toast + Banner minh bạch cho học sinh và ghi `AuditLogs`. | `LiveSnapshotCommandExecutorTests`, `LiveSnapshotTransparencyAndConsentTests` | Đạt |
| **`INV-SNAP-02`** | Gói ảnh được mã hóa `X25519` tạm thời (Forward Secrecy) + `HKDF-SHA256` + `AES-256-GCM` (`<= 512 KB`); máy chủ Cloud không có khóa giải mã, tự xóa sau tối đa `5 phút` và xóa nguyên tử ngay ở lần tải đầu tiên (`Burn-on-Read`, lần tải thứ 2 trả về `404`); App Android bật `FLAG_SECURE`, không ghi file đệm, tự ghi đè `0` lên RAM sau `120 giây` hoặc khi ẩn ứng dụng. | `SnapshotEnvelopeCryptoTests`, `SnapshotApiAndBurnOnReadTests`, `LiveSnapshotViewModelTests`, `Phase9EndToEndFlowTests` | Đạt |
| **`INV-B2B-01`** | `SchoolAdminApiKey` (`efsa_...`) chỉ truy cập được thống kê số lượng ghế & lô mã `EDU-SCH-*` theo lớp; bị từ chối cứng (`401`/`403`) trên mọi API báo cáo ngày, phiên học, thông báo, lệnh từ xa và gói ảnh E2EE của gia đình. | `SchoolSeatLicensingTests`, `Phase9EndToEndFlowTests` | Đạt |
| **`INV-PRIV-01`** | Khi gói dùng thử/thuê bao hết hạn, màn hình Paywall trên Android vẫn cho phép mở Thông báo quyền riêng tư, Ngắt ghép nối và Xóa vĩnh viễn dữ liệu gia đình (`XÓA`) mà không bắt buộc thanh toán; tính năng chặn Web/Chatbot AI và Lịch học cục bộ trên PC vẫn hoạt động miễn phí 100%. | `SubscriptionPaywallViewModelTests`, `LicenseEntitlementServiceTests`, `Phase9EndToEndFlowTests` | Đạt |

---

## 2. Kịch bản Kiểm thử Đầu-Cuối (E2E Smoke & Regression)

1. **Ghép nối & Gói bản quyền Nhà trường / Cá nhân (`UC24` – `UC26`):**
   - [x] Gia đình hết hạn dùng thử (`TrialDays = 0`) gọi `capture_snapshot` bị trả về `402 upgrade_required_live_snapshot`.
   - [x] Khởi tạo hợp đồng trường học (`POST /v1/school-admin/organizations`), phát hành lô mã `EDU-SCH-XXXX-XXXX` xuất CSV chống CSV-Formula-Injection, đổi mã thành công từ App Phụ huynh và trừ ghế nguyên tử.
   - [x] Hoặc tạo đơn VietQR Napas247 (`POST /v1/billing/checkout`), xác thực chữ ký HMAC webhook PayOS idempotent và đẩy sự kiện `subscription_updated` mở khóa tức thì qua WSS.
   - [x] Desktop tải `GET /v1/license/lease`, xác minh chữ ký `Ed25519` ngoại tuyến, chống chỉnh lùi đồng hồ bằng `IMonotonicClockPort` và chống sửa cột SQLite.
2. **Nhận diện Ánh mắt & Ngáp trên RAM (`UC21`):**
   - [x] Hiệu chuẩn hướng nhìn 3 giây trong Parent Mode lưu offset bù góc camera; chế độ ghi chép vở (`AllowNoteTakingDownGaze`) không báo nhầm xao nhãng khi cúi viết bài.
   - [x] Đồng bộ `YawnCount`, `GazeDistractedSeconds`, `DrowsySeconds` và cảnh báo `drowsy` (`frequent_yawning` / `drowsy_eyes`) lên Cloud & App Android với lời nhắn thân thiện trên màn hình khóa.
3. **Xem nhanh Màn hình & Webcam E2EE tự hủy (`UC22` – `UC23`):**
   - [x] Phụ huynh bật riêng công tắc *Màn hình* / *Webcam* bằng PIN trong Parent Mode; Không gian Học sinh hiển thị công khai trạng thái công tắc và số lượt xem nhanh hôm nay.
   - [x] Điện thoại sinh khóa `X25519` bọc trong `AndroidKeyStore`, đăng ký khóa công khai; Desktop tự động ghim dấu vân tay `SHA-256` (TOFU) và từ chối nếu khóa bị thay đổi chưa duyệt PIN.
   - [x] Khi Zoom/Google Meet đang giữ webcam, chụp chế độ *Cả hai* vẫn gửi ảnh màn hình kèm trạng thái `camera_busy_online_class` mà không làm rớt camera lớp học.
   - [x] Tải ảnh lần 1 giải mã thành công trong RAM; tải lại lần 2 trả về `404` (`Burn-on-Read`); đóng trang hoặc hết 120 giây ghi đè `0` toàn bộ byte JPEG.
4. **Quyền xóa dữ liệu cá nhân (`INV-PRIV-01`):**
   - [x] Gọi `DELETE /v1/family` với xác nhận `XÓA` xóa sạch toàn bộ dữ liệu gia đình, khóa công khai, bản mã, lệnh và thu hồi mọi token thiết bị ngay lập tức.
5. **Kiến trúc Điều hướng 4 Tab, Onboarding Giờ yên tĩnh & Trung tâm Thông báo (`#212`):**
   - [x] Thanh điều hướng chính có đúng 4 tab theo thứ tự: `Tổng quan`, `Báo cáo`, `Điều khiển`, `Cài đặt`; tab `Tổng quan` chỉ hiển thị thống kê học tập kèm nút chuông mở nhanh `Trung tâm thông báo` (có huy hiệu số chưa đọc).
   - [x] Tab `Điều khiển` tách biệt toàn bộ hành động nhạy cảm: bật/tắt bảo vệ (fail-closed sinh trắc học/khóa màn hình, đếm ngược `429`, xử lý `409`/offline) và mở `Xem nhanh màn hình & webcam` qua cổng quyền `live_snapshot`.
   - [x] Sau khi ghép nối QR hoặc mã 8 ký tự thành công và xin quyền thông báo, ứng dụng mở bước `Đặt giờ yên tĩnh` (mặc định `22:00–06:00` theo múi giờ điện thoại, prefill từ server khi ghép nối lại, chặn `start == end`, cho phép `Để sau` hoặc `Tiếp tục` không chặn luồng khi mất mạng, tự xóa cờ khi ngắt kết nối).
   - [x] Mục `Thông báo` trong `Cài đặt` tách rõ 2 lối vào `Trung tâm thông báo` (lịch sử + phân trang + mở báo cáo phiên) và `Tùy chọn thông báo` (7 công tắc + giờ yên tĩnh + giờ tổng kết); nhấn thông báo đẩy (`protection_off`, `security_alert`, `activity_alert`, `session_activity_report`) mở đúng `Trung tâm thông báo` từ mọi tab hoặc khi mở lạnh.
