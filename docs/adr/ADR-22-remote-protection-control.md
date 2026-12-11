# ADR-22: Điều khiển bật/tắt bảo vệ từ xa từ ứng dụng phụ huynh

- **Status:** Accepted
- **Date:** 2026-12-11
- **Issue:** [#146](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/146), [#147](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/147), [#148](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/148), [#149](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/149), [#150](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/150)
- **Related:** [ADR-20](./ADR-20-optional-cloud-relay.md), [ADR-21](./ADR-21-session-activity-sharing.md), [privacy-notice.md](../privacy-notice.md) bản 2.4, [dpia.md](../dpia.md) bản 2.4, [cloud-backend.md](../cloud-backend.md), [use_cases.md](../use_cases.md) (UC19–UC20)

## Context

Ở giai đoạn đầu của Phase 8 ([ADR-20](./ADR-20-optional-cloud-relay.md)), ứng dụng `EduFocus Phụ huynh`
trên Android chỉ đọc báo cáo tóm tắt và nhận thông báo đẩy. Trong thực tế sử dụng, phụ huynh thường
cần bật bảo vệ từ xa khi con bắt đầu giờ tự học lúc phụ huynh không ở nhà, hoặc tạm tắt bảo vệ khi
con học xong sớm / cần tra cứu tài liệu ngoài danh sách cho phép mà không phải đọc mã PIN cho con.

Tính năng điều khiển từ xa phải thỏa mãn đồng thời bốn ràng buộc cốt lõi của EduFocus:

1. **Tùy chọn & local-first:** chỉ hoạt động khi phụ huynh đã chủ động bật Cloud Relay và ghép nối
   điện thoại; khi cloud tắt, desktop không mở bất kỳ kết nối mạng nào.
2. **Không truyền hay lưu PIN trên cloud:** mã PIN phụ huynh và mã khôi phục vẫn chỉ tồn tại dưới
   dạng hash PBKDF2 trên máy tính gia đình.
3. **Không thực thi lệnh trễ hoặc lặp:** lệnh gửi lúc máy tính mất mạng không được bất ngờ tắt/bật
   bảo vệ hàng giờ sau đó khi máy online trở lại.
4. **Minh bạch với học sinh:** mọi thay đổi trạng thái từ xa phải được thông báo rõ trên màn hình máy
   tính học sinh, tránh giám sát hoặc can thiệp âm thầm.

## Threat model

| Mã | Kịch bản đe dọa | Mục tiêu bảo vệ |
|---|---|---|
| **T1** | Điện thoại phụ huynh để quên khi đang mở khóa, hoặc học sinh cầm tạm điện thoại đã ghép nối; hoặc lộ token `efm_` | Chặn tắt bảo vệ trái phép bằng xác thực sinh trắc học/khóa màn hình bắt buộc mỗi lần tắt; đẩy thông báo `protection_off` tới mọi điện thoại đã ghép nối; cho phép thu hồi thiết bị ngay trên desktop hoặc điện thoại khác |
| **T2** | Tiến trình cục bộ không tin cậy trên máy học sinh cố giả mạo lệnh điều khiển từ xa qua IPC tới Windows Service `EduFocusProtection` | Named pipe giữ nguyên ACL chỉ `SYSTEM` + `Administrators`, xác minh ảnh nhị phân hai chiều (`EduFocus.exe` ↔ `EduFocus.Service.exe`), yêu cầu `(commandId, requestedByDeviceId)` hợp lệ trong scope ủy quyền ngắn hạn |
| **T3** | Máy chủ Cloud Relay bị xâm nhập hoặc quản trị viên máy chủ lạm quyền | Cloud không bao giờ giữ PIN/mã khôi phục/khóa DB cục bộ; phạm vi lệnh chỉ giới hạn ở `enable_protection` / `disable_protection` (không đọc tệp, không xem màn hình, không sửa blocklist, không chạy lệnh hệ thống); desktop hiển thị banner/tray minh bạch và ghi audit cục bộ; phụ huynh có thể tự host hoặc ngắt liên kết bất kỳ lúc nào |
| **T4** | Máy tính offline kéo dài hoặc học sinh chỉnh lùi đồng hồ hệ thống để hợp thức hóa lệnh tắt cũ | Lệnh có TTL cứng **5 phút** trên server; desktop kiểm tra hạn dùng bằng đồng hồ đơn điệu (`IMonotonicClockPort`) neo theo `serverTimeUtc` và bảng chống trùng `CloudExecutedCommands` |

## Decision

Bổ sung cơ chế **điều khiển bật/tắt bảo vệ từ xa** qua Cloud Relay với các quyết định kiến trúc sau:

### 1. Ủy quyền bằng token `efm_` và xác thực sinh trắc học cục bộ khi tắt

- Khi phụ huynh xác thực PIN trong Parent Mode trên máy tính để ghép nối điện thoại, token thiết bị
  di động `efm_` được cấp scope `control` (bên cạnh `read`, `prefs`, `family:admin`), đại diện cho
  quyền điều khiển bảo vệ được phụ huynh ủy quyền cho thiết bị đó. Liên kết cũ chỉ có scope đọc có thể
  ghép nối lại để nhận scope `control` (API trả `403 insufficient_scope` kèm hướng dẫn rõ).
- **Tắt bảo vệ (`disable_protection`):** ứng dụng Android **bắt buộc** gọi xác thực hệ điều hành mới
  mỗi lần thông qua `AndroidX.Biometric.BiometricPrompt` (`BIOMETRIC_STRONG | BIOMETRIC_WEAK | DEVICE_CREDENTIAL`,
  tức vân tay/khuôn mặt hoặc PIN/mẫu hình/mật khẩu khóa màn hình của điện thoại). Nếu thiết bị chưa
  thiết lập khóa màn hình hoặc người dùng hủy xác thực, thao tác bị chặn ngay tại client và **không có
  request nào được gửi lên cloud**. Dữ liệu sinh trắc học hoàn toàn do Android OS xử lý cục bộ; ứng
  dụng và cloud không bao giờ tiếp nhận dữ liệu sinh trắc học hay mã khóa máy.
- **Bật bảo vệ (`enable_protection`):** thao tác theo hướng an toàn nên không yêu cầu sinh trắc học,
  giúp phụ huynh bật nhanh với một chạm.
- Giới hạn tần suất riêng trên endpoint `POST /v1/commands`: tối đa **10 lệnh/giờ/thiết bị mobile**
  (ngoài hạn mức chung 120 request/phút/token).

### 2. Hàng đợi một lệnh chờ, TTL 5 phút và không bao giờ áp dụng trễ

- Mỗi lệnh có `ExpiresAtUtc = CreatedAtUtc + 5 phút`.
- Bảng `Commands` trên cloud đặt unique partial index trên `(DesktopDeviceId)` với điều kiện
  `Status IN ('Pending', 'Delivered')`, đảm bảo tại một thời điểm mỗi máy tính chỉ có tối đa **một**
  lệnh chưa hoàn tất:
  - Nếu lệnh hiện có đang ở trạng thái `Pending` (desktop chưa nhận) và `replacePending = true`
    (mặc định), server chuyển lệnh cũ sang `Cancelled` (`ResultCode = superseded`) rồi tạo lệnh mới,
    phản ánh đúng ý định mới nhất của phụ huynh (kể cả khi gia đình có hai điện thoại).
  - Nếu lệnh hiện có đang ở trạng thái `Delivered` (desktop đã nhận và đang xử lý) hoặc
    `replacePending = false`, server từ chối với `409 command_pending`.
- Lệnh đã quá `ExpiresAtUtc` tự động chuyển sang `Expired` khi desktop poll, khi mobile truy vấn trạng
  thái hoặc khi `CloudMaintenanceWorker` quét định kỳ; server **không bao giờ** giao lệnh quá hạn.
- Trên desktop, `CloudCommandWorker` neo mốc thời gian máy chủ (`serverTimeUtc`) vào đồng hồ đơn điệu
  (`IMonotonicClockPort`) để tính thời gian hiệu lực tối thiểu (`max(wallClockUtc, serverBaseline + elapsedMonotonic)`).
  Nhờ đó lệnh giao sát nút hoặc máy bị chỉnh lùi đồng hồ đều bị từ chối với trạng thái `expired`.

### 3. Kênh nhận lệnh downlink, thực thi idempotent và tương tác lịch học

- Desktop chạy `CloudCommandWorker` gọi long-poll `GET /v1/commands/pending?wait=25` bằng token
  `efd_` (scope `control`). Khi server trả `204 No Content`, worker mở lại chu kỳ long-poll ngay; khi
  lỗi mạng/5xx, worker backoff `2s → 5s → 10s`; khi gặp `429`, worker chờ theo `Retry-After` (tối đa
  60 phút); khi gặp `401`/`403`, worker tạm dừng, ghi trạng thái `"Cần ghép nối lại"` vào `CloudLink`
  và ghi audit `CloudSyncFailed`.
- Để đảm bảo **idempotency tuyệt đối**, `CloudCommandWorker` kiểm tra bảng SQLite cục bộ
  `CloudExecutedCommands` theo `CommandId` trước khi chạy, và **lưu kết quả cục bộ trước khi gọi**
  `POST /v1/commands/{id}/result` (`succeeded` / `failed` / `expired` kèm `code`). Nếu tiến trình
  crash hoặc mất mạng ngay lúc gửi kết quả, lần gặp lại cùng `CommandId` chỉ gửi lại kết quả đã lưu mà
  không bật/tắt bảo vệ lần hai. Endpoint `/result` phía server cũng xử lý idempotent theo
  `(familyId, commandId)`.
- Thực thi đi qua scope ủy quyền ngắn hạn `IParentAuthorizer.BeginRemoteCommand(commandId, requestedByDeviceId)`:
  - **Chế độ Windows Service (`EduFocusProtection`):** `CloudCommandWorker` trong phiên UI gọi
    `ServiceMonitoredProtectionUseCase`, gửi lệnh IPC `remote-enable` hoặc `remote-disable` kèm
    `(commandId, requestedByDeviceId)` qua named pipe `\\.\pipe\EduFocus.ServiceControl.v1`.
    `ServiceCommandHandler` mở `ServiceRequestAuthorizer.BeginRemoteCommand(...)` chỉ trong phạm vi
    request đó.
  - **Chế độ Standalone:** `CloudCommandWorker` gọi trực tiếp `ProtectionService` trong cùng tiến trình.
- Tương tác với lịch bảo vệ (`ScheduleService`):
  - **Bật từ xa (`enable_protection`):** đặt `ProtectionSource = Remote` và xóa
    `ScheduleOverrideUntilUtc`. Vì `ScheduleService` chỉ tự tắt phiên có `ProtectionSource == Schedule`,
    bảo vệ do phụ huynh bật từ xa được giữ nguyên cho tới khi phụ huynh tắt (từ xa hoặc bằng PIN).
  - **Tắt từ xa (`disable_protection`):** tạo `ScheduleOverrideUntilUtc` tới cuối khung giờ lịch đang
    hoạt động (giống hệt tắt thủ công bằng PIN trên máy tính), giúp lịch không tự động bật lại ngay ở
    nhịp đánh giá 30 giây kế tiếp; khi sang khung giờ lịch mới sau thời điểm override, lịch vẫn tự bật
    bình thường.

### 4. Đồng bộ trạng thái bảo vệ, thông báo đẩy và minh bạch với học sinh

- Bổ sung loại sự kiện đồng bộ thứ 8 `protection_state` (`enabled`, `source`: `none`/`manual`/`schedule`/`remote`,
  `scheduleOverrideUntilUtc`, `changedAtUtc`, `localDate`). Server upsert vào bảng
  `DeviceProtectionStates` theo nguyên tắc **latest-wins** dựa trên `changedAtUtc` và phục vụ qua
  `GET /v1/protection/state` (không phát push notification cho sự kiện trạng thái này).
- Khi bảo vệ bị tắt từ xa, desktop đồng thời phát sự kiện `protection_off` với `source: "remote"`, tạo
  thông báo đẩy tới **tất cả** điện thoại phụ huynh đã ghép nối trong gia đình — giúp phụ huynh thứ hai
  (hoặc chủ máy trong trường hợp lộ token) phát hiện ngay thao tác tắt bất thường.
- Trên máy tính học sinh, ngay khi lệnh từ xa thay đổi trạng thái bảo vệ, `MainWindow` hiển thị banner
  minh bạch nêu rõ bảo vệ vừa được phụ huynh bật/tắt từ xa kèm thông báo ở khay hệ thống (tray).

### 5. Audit và thời hạn lưu trữ

- **Desktop (`AuditLogs`, lưu 365 ngày):** ghi `RemoteProtectionCommand` kèm JSON metadata
  `{ commandId, requestedByDeviceId, action, changed, source: "remote" }`, song song với bản ghi
  `ProtectionOn` / `ProtectionOff`. Bảng chống trùng `CloudExecutedCommands` được dọn tự động sau
  **30 ngày**.
- **Cloud (`CloudAuditLogs`, lưu 365 ngày; `Commands`, lưu 30 ngày):** ghi `CommandCreated`,
  `CommandDelivered`, `CommandCompleted`, `CommandExpired` không chứa token hay thông tin cá nhân nhạy
  cảm. `CloudMaintenanceWorker` xóa bản ghi `Commands` cũ hơn `Jobs:CommandDays` (mặc định **30 ngày**).
  Thao tác xóa gia đình (`DELETE /v1/family` với xác nhận `XÓA`) xóa cứng tức thì cả `Commands` và
  `DeviceProtectionStates` theo cascade.

## Consequences

- Phụ huynh có thể bật/tắt bảo vệ từ xa trong vài giây khi máy tính đang mở và có mạng, đồng thời xem
  rõ trạng thái bảo vệ hiện tại (`Đang bật`/`Đang tắt`, nguồn `Thủ công`/`Theo lịch`/`Từ xa`, thời điểm
  override lịch và lần đồng bộ cuối) trên tab **Tổng quan** của ứng dụng di động.
- Bề mặt dữ liệu cloud chỉ tăng thêm **metadata lệnh điều khiển** (`Commands`) và **trạng thái bảo vệ
  tổng hợp** (`DeviceProtectionStates`); hoàn toàn không phát sinh dữ liệu nhạy cảm mới, không có PIN,
  không có dữ liệu sinh trắc học hay nội dung màn hình. Cần cập nhật Thông báo quyền riêng tư và DPIA
  lên **phiên bản 2.4**.
- Trong chế độ Windows Service hiện tại, `CloudCommandWorker` chạy trong tiến trình `EduFocus.exe` của
  phiên người dùng đang đăng nhập. Nếu máy tính tắt nguồn, ngủ, mất mạng hoặc ứng dụng UI chưa chạy,
  lệnh sẽ hết hạn sau 5 phút và ứng dụng di động báo rõ máy tính chưa nhận lệnh thay vì xếp hàng vô
  thời hạn.

## Alternatives considered

1. **Yêu cầu nhập mã PIN phụ huynh trên điện thoại rồi gửi lên cloud để desktop kiểm tra.** Bị loại vì
   phá vỡ bất biến bảo mật quan trọng nhất: mã PIN phụ huynh không bao giờ được rời khỏi máy tính hay
   đi qua máy chủ trung gian.
2. **Thách thức mật mã không tin cậy máy chủ (Zero-trust PIN-challenge / chữ ký khóa riêng mở bằng PIN).**
   Chống được cả kịch bản máy chủ Cloud Relay bị chiếm quyền và tự chèn lệnh giả, nhưng làm phức tạp
   đáng kể luồng đổi PIN / khôi phục PIN khi điện thoại đang ngoại tuyến. Được ghi nhận làm hướng mở
   rộng **post-MVP** nếu triển khai dịch vụ cloud tập trung quy mô lớn; ở kiến trúc hiện tại, rủi ro T3
   đã được giới hạn chặt vì phạm vi lệnh chỉ là bật/tắt bảo vệ, có minh bạch tức thì cho học sinh, có
   push `protection_off` tới mọi thiết bị phụ huynh và hỗ trợ tự host hoàn toàn.
3. **Dùng kết nối WebSocket hai chiều từ desktop tới cloud thay cho HTTP long-poll.** HTTP long-poll
   `GET /v1/commands/pending?wait=25` tương thích tốt hơn với proxy/NAT, tái sử dụng trọn vẹn chính
   sách xác thực/rate-limit/retry của `CloudSyncClient` và vẫn đạt độ trễ phản hồi ~1 giây khi có lệnh.
4. **Cho phép xếp hàng nhiều lệnh điều khiển liên tiếp.** Bị loại vì dễ gây nhấp nháy trạng thái ngoài ý
   muốn khi mạng chập chờn; giữ tối đa một lệnh đang chờ kèm cơ chế `replacePending` phản ánh chính xác
   ý định cuối cùng của phụ huynh.
