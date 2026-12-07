# ADR-21: Chia sẻ hoạt động theo phiên học (tùy chọn)

- **Status:** Accepted
- **Date:** 2026-12-07
- **Issue:** —
- **Related:** [ADR-20](./ADR-20-optional-cloud-relay.md), [privacy-notice.md](../privacy-notice.md) bản 2.3, [dpia.md](../dpia.md) bản 2.3, [cloud-backend.md](../cloud-backend.md)

## Context

Cloud relay hiện chỉ gửi **sự kiện tổng hợp** (tóm tắt ngày, cảnh báo xao nhãng/vắng mặt, bảo vệ bị
tắt, cảnh báo đổi giờ, truy cập bị chặn). Phụ huynh vẫn không biết trong một phiên học con đã dùng
ứng dụng hay website nào. Yêu cầu mới cần:

- báo cho phụ huynh ngay khi phiên học ghi nhận một ứng dụng/website mới (một lần mỗi tên/phiên);
- gửi báo cáo chi tiết theo phiên khi phiên kết thúc hoặc bảo vệ tắt, để phụ huynh xem trên điện
  thoại;
- vẫn giữ nguyên tắc least-data: **không gửi URL, tiêu đề cửa sổ, nội dung trang hay mẫu thô**.

Đây là bước nhạy cảm hơn sự kiện tổng hợp: tên ứng dụng/website có thể gợi ý sở thích, sức khỏe,
tôn giáo hoặc các chủ đề riêng tư của trẻ. Vì vậy tính năng vẫn là **công tắc riêng**, tách khỏi
đồng ý cloud hiện có, bật mặc định khi ghép nối và có thể tắt; phải được nêu rõ trong thông báo
quyền riêng tư/DPIA.

## Decision

Thêm **chia sẻ hoạt động theo phiên** như một phần của cloud relay, **bật mặc định** khi hoàn tất
ghép nối; hoạt động khi đồng thời:

1. desktop đã ghép nối cloud và đồng ý cloud relay;
2. công tắc **Chia sẻ hoạt động theo phiên** trong Parent Mode không bị phụ huynh tắt;
3. phiên học đang/đã chạy và có dữ liệu hoạt động hợp lệ.

Liên kết đã tồn tại trước thay đổi này giữ nguyên giá trị đã lưu (NULL = tắt) để không tự động chia
sẻ dữ liệu cũ; chỉ liên kết hoàn tất sau khi nâng cấp mới bật mặc định.

### Dữ liệu gửi đi

Hai loại sự kiện mới, chỉ chứa tên đã làm sạch và thời lượng:

- `activity_event` (realtime): `sessionId`, `localDate`, `kind` (`app`/`website`), `name`,
  `category` (`study`/`distraction`/`neutral`/`unknown`), `observedAtUtc`.
- `session_activity_report` (kết thúc phiên): `sessionId`, `localDate`, `startedAtUtc`,
  `endedAtUtc`, `status` (`completed`/`aborted`/`interrupted`), `trigger`
  (`manual`/`schedule`/`recovery`), `trackedSeconds`, `apps[]`, `websites[]` với
  `{ name, seconds }`, cờ `appsTruncated`/`websitesTruncated`.

Giới hạn: tên tối đa **128 ký tự** sau khi làm sạch; tối đa **100 app + 100 website**; payload tối đa
**32 KB**; chỉ lấy mục có `DurationSeconds > IdleSeconds`; sắp xếp giây giảm dần rồi theo tên. Nếu
vượt 32 KB, producer giảm một nửa danh sách và bật cờ truncated.

**Không gửi:** URL đầy đủ, query/fragment, tiêu đề cửa sổ, nội dung trang, tên tiến trình, mẫu hoạt
động thô, dữ liệu camera, PIN/recovery code hay ghi chú phụ huynh.

### Realtime

- Desktop chỉ phát một `activity_event` cho mỗi **tên khác nhau** trong một phiên (không phân biệt
  app/website); tên được chuẩn hoá lowercase để chống trùng. Event id xác định
  `act:{sessionId:N}:{kind[0]}:{sha256(kind:name)[..12]}` để retry idempotent.
- Server tạo notification `activity_alert`, dedupe tối đa **một thông báo/phút/gia đình** và tôn
  trọng preference/quiet hours. Nếu tên không còn trong outbox (mất mạng), producer quên khoá để
  lần sample sau thử lại.

### Báo cáo phiên

- Khi phiên kết thúc (hoàn tất, hủy hoặc bị ngắt), producer tổng hợp từ `ActivitySamples`, upsert
  theo `(familyId, desktopDeviceId, sessionId)`; bản mới hơn thắng nếu `updatedAtUtc >= endedAtUtc`.
- Event id xác định `session-report:{sessionId:N}`; outbox kiểm tra `ExistsAsync` trước khi enqueue
  nên retry/khởi động lại không tạo bản trùng.
- Catch-up lúc khởi động: session kết thúc trong **24 giờ** gần nhất, tối đa **50 phiên**.
- Report rỗng (không app/website) vẫn được lưu nhưng **không tạo push**; notification chỉ sinh khi
  có ít nhất một mục.
- Server trả notification `session_activity_report` với `referenceId` là **Id của report** (không
  phải sessionId). App mobile tải danh sách report 31 ngày, tìm `Id` tương ứng rồi mở chi tiết bằng
  `sessionId`.

### API và lưu trữ

- `GET /v1/reports/sessions?from=&to=` (tối đa 31 ngày) trả tóm tắt report.
- `GET /v1/reports/sessions/{sessionId}` trả chi tiết app/website.
- `DELETE /v1/reports/sessions/{sessionId}` xóa report + activity con, ghi audit
  `SessionReportDeleted`; dùng scope `prefs`.
- `GET /v1/notifications/{id}` trả `referenceId` để app điều hướng.
- Preference `ActivityAlert`/`SessionActivityReport` mặc định bật; retention cloud **30 ngày**.
- Push vẫn chỉ gồm ba khoá `{ type, date, notificationId }`; chi tiết chỉ tải qua API khi phụ huynh
  mở app.

## Consequences

- Phụ huynh có thêm ngữ cảnh hữu ích nhưng dữ liệu cloud nhạy cảm hơn; cần cập nhật privacy
  notice/DPIA, nêu rõ bật mặc định khi ghép nối và cho phép tắt/xóa.
- Tên app/domain có thể trùng hoặc gây hiểu nhầm (ví dụ cùng tên app và website); dedupe theo tên
  giảm nhiễu nhưng có thể bỏ qua một nguồn khác trong cùng phiên.
- Không thể tái tạo URL hay nội dung từ report; đây là chủ ý.
- Mobile phải xử lý `notificationId` → tải notification → `referenceId` → report; nếu report đã bị
  xóa hoặc hết retention, UI hiển thị thông báo không còn dữ liệu thay vì lỗi.
- Tính năng không ảnh hưởng bảo vệ cục bộ: tắt chia sẻ hoạt động chỉ dừng gửi loại dữ liệu này,
  không tắt chặn hay giám sát.

## Alternatives considered

1. **Chỉ gửi báo cáo cuối phiên, không realtime.** Ít dữ liệu rời máy hơn nhưng phụ huynh không biết
   kịp thời khi con mở ứng dụng/website đáng chú ý.
2. **Gửi URL/tiêu đề đầy đủ.** Bị loại vì vượt nguyên tắc least-data và làm tăng mạnh rủi ro.
3. **Gộp chung đồng ý với cloud relay.** Bị loại vì thay đổi mục đích đáng kể; vẫn giữ công tắc riêng
   để phụ huynh tắt mà không phải ngắt cloud.
4. **Chỉ lưu report trên desktop.** Không đáp ứng yêu cầu xem từ xa trên điện thoại.
