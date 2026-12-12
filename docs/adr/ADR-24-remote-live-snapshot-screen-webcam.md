# ADR-24: Chụp màn hình và ảnh Webcam học sinh theo yêu cầu từ ứng dụng phụ huynh (On-Demand E2EE Live Snapshot)

- **Status:** Proposed (Phase 9 — Ready for Implementation)
- **Date:** 2026-12-11
- **Issues:** [#180](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/180) (Epic), [#191](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/191), [#192](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/192), [#193](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/193)
- **Related:** [ADR-20](./ADR-20-optional-cloud-relay.md), [ADR-22](./ADR-22-remote-protection-control.md), [ADR-25](./ADR-25-subscription-licensing-b2c-b2b-school.md), [phase9-capability-and-roadmap.md](../phase9-capability-and-roadmap.md)

## 1. Bối cảnh & Thay đổi Chính sách Kiến trúc

Trong các giai đoạn trước (Phase 1–8, [ADR-20](./ADR-20-optional-cloud-relay.md) và [ADR-22](./ADR-22-remote-protection-control.md)), EduFocus giới hạn ứng dụng di động `EduFocus Phụ huynh` ở dữ liệu thống kê tổng hợp và bật/tắt bảo vệ từ xa, không hỗ trợ xem màn hình hay webcam.

Tuy nhiên, khảo sát nhu cầu thực tế từ phụ huynh khi mua gói dịch vụ trả phí cho thấy: khi nhận được cảnh báo *"Con xao nhãng kéo dài"* hoặc muốn kiểm tra nhanh lúc vắng nhà xem con đang thực sự mở bài giảng hay đang xem nội dung ngoài phạm vi học (ví dụ video giải trí nhúng trên nền tảng không nằm trong blocklist), phụ huynh cần quyền **yêu cầu chụp nhanh trạng thái hiện tại (1 ảnh màn hình máy tính và/hoặc 1 ảnh webcam tại thời điểm bấm)**.

> **Ghi nhận thay đổi bất biến kiến trúc (Superseding Clause):**
> ADR-24 **cập nhật có điều kiện** nguyên tắc "0 byte ảnh rời máy tính" của ADR-03/ADR-20:
> - Ở cấu hình **mặc định** và gói miễn phí, hệ thống vẫn **không bao giờ** chụp màn hình hay xuất ảnh webcam khỏi RAM.
> - Tính năng **Xem nhanh hiện tại (On-Demand Live Snapshot)** chỉ hoạt động khi phụ huynh có gói thuê bao hợp lệ ([ADR-25](./ADR-25-subscription-licensing-b2c-b2b-school.md)), chủ động bật công tắc đồng thuận riêng bằng mã PIN trên máy tính học sinh, xác thực sinh trắc học trên điện thoại mỗi lần chụp, **mã hóa đầu-cuối (Zero-Knowledge E2EE)** để máy chủ Cloud không thể đọc ảnh, và **luôn thông báo công khai tức thì trên màn hình học sinh** (không cho phép chụp lén kiểu spyware).

---

## 2. Mô hình Đe dọa (Threat Model) & Nguyên tắc Bảo vệ Trẻ em

| Mã | Kịch bản rủi ro | Biện pháp kỹ thuật bắt buộc |
|---|---|---|
| **S1** | Máy chủ Cloud Relay bị tấn công hoặc quản trị viên server xem trộm ảnh màn hình / ảnh webcam trẻ em | **Mã hóa Đầu-Cuối (E2EE) bắt buộc** bằng `X25519 + HKDF-SHA256 + AES-256-GCM`. Máy tính mã hóa ảnh bằng khóa công khai của đúng chiếc điện thoại yêu cầu; server chỉ nhận ciphertext mù, **xóa ngay sau lần tải đầu tiên (Burn-on-Read)** hoặc tự hủy sau **5 phút**. |
| **S2** | Giám sát lén (Stealth Spyware) vi phạm đạo đức gia đình & quy định bảo vệ dữ liệu trẻ em | **Cấm chế độ chụp ẩn:** Mỗi lần chụp đều phát Toast/Banner nổi minh bạch trên màn hình học sinh (*"Phụ huynh vừa xem ảnh nhanh trạng thái học tập lúc HH:mm"*), đổi trạng thái khay hệ thống 15 giây và ghi nhật ký `AuditLogs` cục bộ cho học sinh xem được trong mục *Nhật ký minh bạch*. |
| **S3** | Lạm dụng chụp liên tục biến thành quay lén thời gian thực hoặc lộ điện thoại phụ huynh | Bắt buộc xác thực **`BiometricPrompt`** trên Android mỗi lần bấm chụp; giới hạn tần suất cứng (**cooldown 60 giây/lần**, tối đa **6 lần/giờ/gia đình**); chỉ cho phép chụp khi **Chế độ Bảo vệ đang BẬT (`Protection == ON`)** trong giờ học! Khi hết giờ học (`Protection == OFF`), máy tính từ chối tuyệt đối mọi lệnh chụp (`403 protection_inactive`) để bảo vệ không gian sinh hoạt riêng tư của con. |
| **S4** | Ảnh chụp trẻ em bị lưu tràn lan vào thư viện ảnh điện thoại hoặc bị ứng dụng khác đọc/chụp lại | Ứng dụng Android chỉ giải mã ảnh trong bộ nhớ RAM (không ghi vào MediaStore/Gallery/Cache đĩa), bật cờ cửa sổ **`WindowManagerFlags.Secure`** (`FLAG_SECURE`) chặn chụp màn hình trên trang xem ảnh, và tự xóa bitmap khỏi RAM sau **120 giây** hoặc ngay khi rời màn hình. |
| **S5** | Quản trị viên Nhà trường (gói Tập thể B2B) cố truy cập ảnh màn hình / webcam tại nhà của học sinh | **Cách ly quyền tuyệt đối:** Khóa công khai nhận ảnh chỉ được ký ghép nối trực tiếp bằng mã PIN phụ huynh tại máy tính gia đình. Tài khoản Nhà trường chỉ cấp ghế bản quyền (Seat License), hoàn toàn **không** có API hay khóa mật mã để yêu cầu hoặc giải mã snapshot của học sinh. |

---

## 3. Kiến trúc Kỹ thuật Chi tiết

```mermaid
sequenceDiagram
    participant Phone as App Phụ huynh (Android Keystore X25519)
    participant Cloud as Cloud Relay API (Zero-Knowledge Blob Store)
    participant Desktop as EduFocus Desktop (CloudCommandWorker)
    participant ScreenCam as ScreenCapture + CameraSession (RAM Only)
    participant StudentUI as Màn hình Học sinh (Transparency Toast)

    Note over Phone,Desktop: 1. Lúc ghép nối QR: Trao đổi & ghim Mobile X25519 Public Key vào SQLCipher
    Phone->>Phone: Xác thực Vân tay / Khuôn mặt (BiometricPrompt)
    Phone->>Cloud: POST /v1/commands (kind="capture_snapshot", mode="both", targetDeviceId, recipientDeviceId, TTL=60s)
    Cloud-->>Desktop: Long-poll GET /v1/commands/pending -> CommandDto
    Desktop->>Desktop: Kiểm tra: Protection==ON && LiveSnapshotConsent && ValidLicense && TrustedKey(recipientDeviceId)
    Desktop->>StudentUI: Hiển thị Banner/Toast công khai + ghi AuditLog (không lưu ảnh xuống đĩa)
    Desktop->>ScreenCam: Chụp Desktop (<=1280x720 JPEG/WebP) + 1 Frame Webcam (<=640x480) trên RAM
    Desktop->>Desktop: Mã hóa E2EE (Ephemeral X25519 + AES-256-GCM) + ZeroMemory(rawBytes)
    Desktop->>Cloud: POST /v1/snapshots/{commandId}/blob (ciphertext <= 512 KB, TTL=5m)
    Desktop->>Cloud: POST /v1/commands/{commandId}/result (status="succeeded")
    Cloud-->>Phone: WSS Push "command_completed" / Poll Command Status
    Phone->>Cloud: GET /v1/snapshots/{commandId}/blob
    Cloud->>Cloud: Xóa cứng ciphertext ngay lập tức (Burn-on-Read)
    Phone->>Phone: Giải mã AES-256-GCM trong RAM -> Hiển thị trên View có FLAG_SECURE (tự hủy sau 120s)
```

### 3.1. Giao thức Trao đổi Khóa Mật mã Đầu-Cuối (X25519 E2EE)

1. **Sinh và lưu khóa trên Android (`ISnapshotKeyProvider`):**
   - Khi ghép nối gia đình (`POST /v1/pairing/claim`) hoặc thông qua endpoint cập nhật khóa thiết bị `PUT /v1/devices/me/public-key`, ứng dụng Android sinh một cặp khóa bất đối xứng **X25519** (32-byte public key, 32-byte private key; bọc khóa riêng bằng khóa AES phần cứng trong `AndroidKeyStore` không xuất ra ngoài được).
   - Gửi `SnapshotPublicKeyBase64` (32 bytes) và `KeyAlgorithm = "X25519-HKDF-SHA256-AES256GCM"` lên Cloud lưu vào bảng `Devices`.
2. **Xác thực & Ghim khóa trên Desktop (`CloudLinkTrustedDevice`):**
   - Desktop tải danh sách thiết bị di động thuộc gia đình cùng `SnapshotPublicKeyBase64` và ghim (TOFU / PIN-approved key pinning) vào bảng cục bộ `CloudTrustedDevices` trong SQLCipher. Nếu khóa công khai của một `DeviceId` bị thay đổi bất thường trên server mà không phải thiết bị ghép nối mới, Desktop từ chối mã hóa cho thiết bị đó (`untrusted_recipient_key`) để chống tấn công Man-in-the-Middle từ phía máy chủ Cloud bị xâm nhập!
3. **Định dạng Gói Mã hóa (`EncryptedSnapshotEnvelope v1`):**
   - Với mỗi lệnh chụp `CommandId`, Desktop sinh một cặp khóa tạm thời dùng một lần (`EphemeralDesktopPrivateKey`, `EphemeralDesktopPublicKey` — Forward Secrecy!).
   - Tính `SharedSecret = X25519(EphemeralDesktopPrivateKey, RecipientMobilePublicKey)`.
   - Dẫn xuất khóa đối xứng 32 byte bằng `HKDF-SHA256`:
     - `salt = CommandId.ToByteArray()` (16 bytes)
     - `info = UTF8("EduFocus.Snapshot.v1|" + FamilyId + "|" + DesktopDeviceId + "|" + RecipientDeviceId)`
   - Nén JSON manifest nội bộ gồm:
     - `capturedAtUtc`, `captureMode` (`screen` | `webcam` | `both`),
     - `screenJpegBase64` (nullable), `screenWidth`, `screenHeight`, `activeProcessCategory` (đã làm sạch, không lộ mật khẩu),
     - `webcamJpegBase64` (nullable), `webcamStatus` (`ok` | `camera_busy_online_class` | `no_camera_hardware` | `disabled_by_consent`).
   - Mã hóa payload bằng `AES-256-GCM` với `Nonce` ngẫu nhiên 12 byte và `AssociatedData (AAD) = UTF8(CommandId + "|" + ExpiresAtUtc.ToUnixTimeSeconds())`.
   - Gói nhị phân đẩy lên Cloud: `[Version: 1B = 0x01][EphemeralPubKey: 32B][Nonce: 12B][Tag: 16B][Ciphertext: N Bytes]` (tổng kích thước giới hạn cứng **`≤ 512 KB`**).

### 3.2. Thu nhận Hình ảnh An toàn trên Windows (`ISnapshotCapturePort`)

1. **Chụp màn hình (`WindowsScreenSnapshotCapturer`):**
   - Chạy trong tiến trình phiên người dùng `EduFocus.WPF` (vì Windows Service chạy ở Session 0 không truy cập trực tiếp desktop của Session 1+ mà không impersonate phức tạp).
   - Chụp màn hình chính (hoặc ghép tỉ lệ khung nhìn Virtual Screen tối đa 2 màn hình), thu nhỏ bằng nội suy Bilinear về chiều ngang tối đa **`1280 px`** (giữ tỷ lệ khung hình), làm mờ tùy chọn vùng thanh thông báo hệ thống nếu cấu hình, nén JPEG/WebP chất lượng `70` ngay trên `MemoryStream` (`~90–160 KB`).
   - Nếu màn hình đang khóa (`WorkstationLocked`) hoặc ở UAC Secure Desktop, trả mã trạng thái `screenStatus = "desktop_locked"` thay vì lỗi crash.
2. **Chụp ảnh Webcam đơn lẻ (`ICameraSessionUseCase.CaptureSingleFrameAsync`):**
   - Nếu `CameraSessionService` đang mở sẵn luồng theo dõi tập trung: mượn bản sao khung hình gần nhất (`<= 1.5s`) trong RAM mà **không đóng/mở lại thiết bị phần cứng** (độ trễ ~0 ms!).
   - Nếu theo dõi tập trung đang tắt nhưng phụ huynh đã cấp quyền `LiveSnapshotWebcamConsent`: mở nhanh DirectShow 1 khung `640×480` (bỏ 3 khung đầu để cân bằng sáng tự động AEC/AWB, timeout 3 giây) rồi đóng thiết bị ngay.
   - **Xử lý thông minh khi học lớp Online:** Nếu Google Meet / Zoom / Teams đang giữ độc quyền webcam (`CameraFailureKind.InUseByAnotherApp`), **không** ép chiếm webcam; vẫn gửi thành công ảnh chụp màn hình kèm `webcamStatus = "camera_busy_online_class"` để ứng dụng phụ huynh hiển thị nhãn rõ ràng: *"Webcam đang được sử dụng bởi lớp học trực tuyến"*.

### 3.3. Hợp đồng API Cloud Relay (`EduFocus.Cloud.Api` & `Contracts`)

| Method | Endpoint | Auth & Scope | Mô tả |
|---|---|---|---|
| `PUT` | `/v1/devices/me/snapshot-key` | `efm_` + `control` | Đăng ký khóa công khai X25519 (32-byte Base64) của điện thoại phụ huynh |
| `GET` | `/v1/devices/snapshot-keys` | `efd_` + `control` | Desktop lấy danh sách khóa công khai X25519 của các điện thoại trong gia đình |
| `POST` | `/v1/commands` | `efm_` + `control` | Mở rộng `RemoteCommandKind.CaptureSnapshot` (`capture_snapshot`), thêm `SnapshotMode` (`screen` \| `webcam` \| `both`), TTL cứng **60 giây** |
| `PUT` | `/v1/snapshots/{commandId}/blob` | `efd_` + `control` | Desktop tải gói mã hóa E2EE (`application/octet-stream`, tối đa `512 KB`) gắn với `commandId` đang `Delivered` |
| `GET` | `/v1/snapshots/{commandId}/blob` | `efm_` + `control` | Chỉ đúng `RequestedByDeviceId` của lệnh đó được tải 1 lần duy nhất; server **xóa ngay lập tức** sau khi trả `200 OK` |

- **Rate Limit & Kiểm tra Bản quyền trên Server:**
  - Server kiểm tra gia đình phải có gói thuê bao đang hoạt động với quyền `Entitlements.LiveSnapshot` (nếu không trả `402 payment_required` kèm mã `upgrade_required_live_snapshot`).
  - Giới hạn tần suất riêng `SnapshotRateLimiter`: tối đa **1 yêu cầu / 60 giây** và **6 yêu cầu / giờ / gia đình** (vượt ngưỡng trả `429 rate_limited` kèm `Retry-After`).
- **Lưu trữ tạm trên Cloud (`EncryptedSnapshots` table):**
  - Lưu trong SQLite `BLOB` (vì kích thước `<= 512 KB`, tối đa 1 blob đang chờ/desktop, tự hủy trong ≤ 5 phút nên DB không bao giờ phình dung lượng!). Khi xóa gia đình (`DELETE /v1/family`), cascade xóa tức thì.

---

## 4. Trải nghiệm Giao diện & Đồng thuận Hai Phía

1. **Trên Desktop (`ParentModeWindow` → Tab Cloud & Quyền riêng tư):**
   - Hai công tắc độc lập, mặc định **TẮT**, yêu cầu nhập PIN phụ huynh + tích ô xác nhận đã thông báo cho học sinh:
     - `[ ] Cho phép phụ huynh xem ảnh chụp màn hình nhanh trong giờ bảo vệ`
     - `[ ] Cho phép phụ huynh xem ảnh webcam nhanh trong giờ bảo vệ`
   - Trên **Không gian Học sinh (`MainWindow`)**: hiển thị rõ huy hiệu minh bạch *"Quyền xem ảnh nhanh khi đang bảo vệ: Đang bật (Màn hình / Webcam)"* và danh sách lịch sử thời điểm phụ huynh đã xem trong ngày.
2. **Trên Ứng dụng Di động (`EduFocus Phụ huynh` — Màn hình Tổng quan & `LiveSnapshotModalPage`):**
   - Nút **"Xem nhanh hiện tại"** trên thẻ thiết bị máy tính:
     - Cho phép chọn: *Màn hình*, *Webcam*, hoặc *Cả hai*.
     - Nếu tài khoản chưa mua gói Pro / chưa nhập Mã trường học → mở màn hình nâng cấp gói thuê bao ([ADR-25](./ADR-25-subscription-licensing-b2c-b2b-school.md)).
     - Nếu hợp lệ → mở `BiometricPrompt` → hiển thị tiến trình *"Đang yêu cầu máy tính chụp và mã hóa đầu-cuối (tối đa 60 giây)..."* → mở trang xem có `FLAG_SECURE`, phóng to thu nhỏ (pinch-to-zoom) ảnh màn hình để đọc rõ nội dung học tập, kèm đồng hồ đếm ngược tự đóng sau `120 giây`.
