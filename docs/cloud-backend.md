# Cloud relay (Phase 8 & Phase 9) — kiến trúc, API và vận hành

> **Trạng thái:** Đã triển khai (Phase 8 + Phase 9: AI Ánh mắt/Ngáp, Xem nhanh E2EE Burn-on-Read & Bản quyền B2C/B2B Nhà trường).
> **Ngày:** 2026-11-17 · **Cập nhật:** 2026-12-12 · **Áp dụng cho:** EduFocus 2.6.0–2.7.0 trở đi (cloud tùy chọn)
> **Quyết định kiến trúc:** [ADR-20](./adr/ADR-20-optional-cloud-relay.md),
> [ADR-21](./adr/ADR-21-session-activity-sharing.md),
> [ADR-22](./adr/ADR-22-remote-protection-control.md),
> [ADR-23](./adr/ADR-23-eye-gaze-and-yawn-attention.md),
> [ADR-24](./adr/ADR-24-remote-live-snapshot-screen-webcam.md),
> [ADR-25](./adr/ADR-25-subscription-licensing-b2c-b2b-school.md) ·
> [Đặc tả Phase 9](./phase9-capability-and-roadmap.md)

Cloud relay là thành phần **tùy chọn** giúp phụ huynh nhận thông báo đẩy, xem báo cáo tóm tắt và bật/tắt
bảo vệ từ xa trên điện thoại. Khi phụ huynh không ghép nối điện thoại, EduFocus hoạt động hoàn toàn cục bộ như trước.

---

## 1. Phạm vi và nguyên tắc

- **Opt-in rõ ràng:** cloud mặc định tắt; chỉ bật sau khi phụ huynh xác thực PIN, đọc thông báo cập
  nhật và ghép nối điện thoại thành công.
- **Least data:** chỉ rời máy tám loại sự kiện tổng hợp (xem §3); tên ứng dụng/website được gửi mặc
  định khi đã ghép nối, phụ huynh có thể tắt **Chia sẻ hoạt động theo phiên**. Không gửi URL đầy đủ, query/fragment,
  tiêu đề cửa sổ, nội dung trang, tên tiến trình, mẫu hoạt động thô, dữ liệu camera, PIN hay mã khôi
  phục.
- **Không khóa nhà cung cấp:** backend đóng gói Docker, tự host được; mobile giữ kết nối WSS trực
  tiếp tới backend, không cần ntfy hay Google Play Services. UnifiedPush/Web Push chỉ là fallback tùy
  chọn khi cloud bật `Push__Enabled`.
- **Có thể thu hồi và xóa:** ngắt kết nối, thu hồi token, xóa gia đình trên cloud bất kỳ lúc nào.
- **Không phải bản sao DB:** cloud không chứa đủ dữ liệu để tái tạo báo cáo chi tiết; báo cáo chi
  tiết vẫn chỉ có trên máy tính.

## 2. Thành phần

```text
┌─────────────────────────────┐        HTTPS (JSON)        ┌──────────────────────────────┐
│ EduFocus Desktop (WPF/Svc)  │ ─────────────────────────► │ EduFocus Cloud API           │
│  - CloudLinkService (opt-in)│   Bearer efd_…             │  ASP.NET Core .NET 10        │
│  - SQLite outbox + commands │ ◄───────────────────────── │  SQLite (file)               │
│  - event producers          │   pairing / long-poll      │  - pairing, auth, ingest     │
└─────────────────────────────┘                            │  - preferences, reports      │
                                                           │  - remote commands queue     │
┌─────────────────────────────┐   HTTPS + WSS (Primary)    │  - WSS /v1/push/stream hub   │
│ EduFocus Parent (MAUI)      │ ◄────────────────────────► │  - Web Push sender (opt-in)  │
│  - pairing (QR / mã)        │   Bearer efm_…             └──────────────┬───────────────┘
│  - WSS foreground service   │                                           │ HTTPS (RFC8030, optional)
│  - notifications, reports   │                                           ▼
└──────────────▲──────────────┘                              ┌─────────────────────────┐
               │ UnifiedPush fallback (tùy chọn)             │ ntfy / distributor      │
               └─────────────────────────────────────────────│ (chỉ khi Push__Enabled) │
                                                             └─────────────────────────┘
```

> App phụ huynh kết nối WSS trực tiếp tới API (`/v1/push/stream`); nhánh UnifiedPush/ntfy trong sơ
> đồ chỉ còn là fallback khi cloud bật Web Push.

| Thành phần | Vai trò |
|---|---|
| `EduFocus.Infrastructure.Cloud` | HTTP client, outbox worker, downlink `CloudCommandWorker`, pairing client phía desktop |
| `EduFocus.Cloud.Api` | REST API v1, xác thực token, rate limit, ingest, hàng đợi lệnh điều khiển từ xa |
| `EduFocus.Cloud.Data` | EF Core model + migration SQLite, repository |
| `EduFocus.Cloud.Contracts` | DTO dùng chung giữa server, desktop và mobile |
| Background jobs | tổng hợp daily summary, gửi push theo preference/quiet hours, hết hạn lệnh và retention |
| WSS + Web Push | kênh chính là WebSocket `GET /v1/push/stream`; Web Push/UnifiedPush là fallback |

Backend có solution và CI riêng (`cloud/EduFocus.Cloud.slnx`); thư viện DTO `EduFocus.Cloud.Contracts` được tham chiếu trực tiếp trong `EduFocus.slnx` và `mobile/EduFocus.Parent.slnx`.

## 3. Dữ liệu được đồng bộ

Mỗi sự kiện có `clientEventId` (UUID do desktop sinh) để ingest idempotent.

### 3.1. `daily_summary`

```json
{
  "clientEventId": "uuid",
  "type": "daily_summary",
  "occurredAtUtc": "2026-11-17T13:30:00Z",
  "payload": {
    "localDate": "2026-11-17",
    "timeZoneId": "Asia/Ho_Chi_Minh",
    "generatedAtUtc": "2026-11-17T13:30:00Z",
    "sessionsCount": 3,
    "activeSeconds": 7200, "studySeconds": 6500, "idleSeconds": 700,
    "onlineClassSeconds": 3600, "monitoringEligibleSeconds": 7000,
    "monitoredSeconds": 6300, "focusedSeconds": 5400,
    "distractedSeconds": 600, "absentSeconds": 240, "drowsySeconds": 60,
    "yawnCount": 3, "gazeDistractedSeconds": 180,
    "blockedAttempts": 12,
    "attentionPercent": 85.7, "coveragePercent": 90.0
  }
}
```

- Upsert **latest-wins** theo `(familyId, deviceId, localDate)`; bản có `generatedAtUtc` lớn hơn thay
  bản cũ (`generatedAtUtc` được lưu ở `DailySummaries.UpdatedAtUtc`). Desktop có thể gửi lại nhiều
  lần trong ngày.
- Chỉ nhận cho **7 ngày gần nhất** theo múi giờ gia đình (`Sync__DailySummaryWindowDays`); cũ hơn bị
  từ chối `stale_summary`.
- Không chứa category chi tiết, timeline hay tên ứng dụng/domain.

### 3.2. `attention_alert`

```json
{
  "clientEventId": "5a19…",
  "type": "attention_alert",
  "occurredAtUtc": "2026-11-17T09:12:00Z",
  "payload": {
    "kind": "distracted",
    "localDate": "2026-11-17",
    "startedAtUtc": "2026-11-17T09:05:00Z",
    "durationSeconds": 420
  }
}
```

- Chỉ sinh khi trạng thái kéo dài **≥ 5 phút**; sau đó **mỗi observation (~1 giây)** tạo một alert
  cho đến khi trạng thái đổi hoặc monitoring dừng.
- `kind`: `distracted` | `absent` | `drowsy` (kèm `reason` tùy chọn: `gaze_off_screen`, `drowsy_eyes`, `frequent_yawning`). Server từ chối `durationSeconds < 60` (hoặc theo ngưỡng cảnh báo mỏi mắt/ngáp hợp lệ).

### 3.3. `protection_off`

```json
{
  "clientEventId": "9e02…",
  "type": "protection_off",
  "occurredAtUtc": "2026-11-17T11:02:00Z",
  "payload": { "source": "parent", "localDate": "2026-11-17" }
}
```

- `source`: `parent` (tắt qua PIN) | `exit` (thoát bằng PIN) | `remote` (tắt từ xa từ app phụ huynh). Desktop **không** phát khi lịch tự tắt;
  giá trị `schedule` vẫn được schema chấp nhận để tương thích nhưng không dùng trong bản này.

### 3.4. `security_alert`

```json
{
  "clientEventId": "audit-1234",
  "type": "security_alert",
  "occurredAtUtc": "2026-11-17T02:10:00Z",
  "payload": { "kind": "clock_jump", "localDate": "2026-11-17" }
}
```

- Sinh từ audit `TamperDetected` (lệch wall clock > 2 phút so với monotonic), `clientEventId` dạng
  `audit-{auditId}` để chống trùng.

### 3.5. `blocked_attempt`

```json
{
  "clientEventId": "blocked-1711",
  "type": "blocked_attempt",
  "occurredAtUtc": "2026-11-17T09:12:00Z",
  "payload": { "localDate": "2026-11-17" }
}
```

- Sinh khi desktop ghi nhận lượt truy cập web bị chặn (domain/URL, không gồm chặn ứng dụng); watcher
  poll 5 giây và gửi một sự kiện cho mỗi attempt mới. Payload chỉ có ngày địa phương; **không** gửi
  domain, URL, tiêu đề cửa sổ hay tên ứng dụng.
- Mỗi sự kiện tạo một notification riêng (`blocked_attempt:{clientEventId}`), tôn trọng preference và
  quiet hours; app mở báo cáo ngày khi phụ huynh chạm thông báo.

### 3.6. `activity_event` (công tắc chia sẻ hoạt động, bật mặc định khi ghép nối)

```json
{
  "clientEventId": "act:7c9e6679c9e64f5a8b1e1d0e6f4a2b3c:a:4f2a1c9b7d3e",
  "type": "activity_event",
  "occurredAtUtc": "2026-12-07T09:12:00Z",
  "payload": {
    "sessionId": "7c9e6679-c9e6-4f5a-8b1e-1d0e6f4a2b3c",
    "localDate": "2026-12-07",
    "kind": "app",
    "name": "discord",
    "category": "distraction",
    "observedAtUtc": "2026-12-07T09:12:00Z"
  }
}
```

- Desktop chỉ phát lần đầu mỗi **tên** khác nhau trong một phiên; tên đã làm sạch, cắt 128 ký tự;
  `kind` là `app` hoặc `website`; `category` là `study`/`distraction`/`neutral`/`unknown`.
- Client event id xác định `act:{sessionId:N}:{kind[0]}:{sha256(kind:name)[..12]}`; server tạo
  notification `activity_alert` (dedupe một thông báo/phút/gia đình) và bỏ qua nếu tên rỗng.
- Chỉ gửi khi công tắc chia sẻ hoạt động đang bật (mặc định sau khi ghép nối); tắt công tắc dừng loại
  event này, các cảnh báo khác không đổi.

### 3.7. `session_activity_report` (công tắc chia sẻ hoạt động, bật mặc định khi ghép nối)

```json
{
  "clientEventId": "session-report:7c9e6679c9e64f5a8b1e1d0e6f4a2b3c",
  "type": "session_activity_report",
  "occurredAtUtc": "2026-12-07T10:05:00Z",
  "payload": {
    "sessionId": "7c9e6679-c9e6-4f5a-8b1e-1d0e6f4a2b3c",
    "localDate": "2026-12-07",
    "startedAtUtc": "2026-12-07T09:00:00Z",
    "endedAtUtc": "2026-12-07T10:00:00Z",
    "status": "completed",
    "trigger": "manual",
    "trackedSeconds": 3600,
    "apps": [{ "name": "discord", "seconds": 620 }],
    "websites": [{ "name": "youtube.com", "seconds": 310 }],
    "appsTruncated": false,
    "websitesTruncated": false
  }
}
```

- Sinh khi phiên kết thúc (kể cả aborted/interrupted) hoặc catch-up lúc khởi động cho phiên kết thúc
  trong 24 giờ gần nhất (tối đa 50 phiên).
- Tối đa 100 app + 100 website; payload tối đa 32 KB (producer giảm một nửa danh sách và bật cờ
  truncated); chỉ mục có `DurationSeconds > IdleSeconds`, sắp xếp giây giảm dần.
- Server upsert theo `(familyId, desktopDeviceId, sessionId)`; bản mới hơn thắng nếu
  `updatedAtUtc >= endedAtUtc`. Report rỗng vẫn lưu nhưng không tạo push.
- Notification `session_activity_report` có `dedupeKey = session_report:{sessionId:N}` và
  `referenceId` = Id của report (không phải sessionId).

### 3.8. `protection_state`

```json
{
  "clientEventId": "state-...",
  "type": "protection_state",
  "occurredAtUtc": "2026-12-10T10:05:00Z",
  "payload": {
    "enabled": false,
    "source": "remote",
    "scheduleOverrideUntilUtc": "2026-12-10T11:00:00Z",
    "changedAtUtc": "2026-12-10T10:04:58Z",
    "localDate": "2026-12-10"
  }
}
```

- Đồng bộ trạng thái bảo vệ hiện tại của máy tính để app phụ huynh hiển thị; **không** tạo push notification.
- `source`: `none` (chỉ khi `enabled=false`) | `manual` | `schedule` | `remote`.
- Server upsert vào `DeviceProtectionStates` theo `(familyId, deviceId)` theo nguyên tắc **latest-wins** dựa trên `changedAtUtc`.

## 4. API v1

Base path: `/v1`. Response lỗi dùng JSON `{"error":{"code","message","traceId?"}}` (401/403/404/429 có
`code` ổn định). Xác thực: `Authorization: Bearer <token>`; token desktop `efd_`, mobile `efm_`.

| Method | Path | Auth | Mô tả |
|---|---|---|---|
| `POST` | `/v1/pairing/sessions` | không | Desktop tạo phiên ghép nối, nhận `code` + token desktop (rate limit theo IP) |
| `POST` | `/v1/pairing/claim` | không | Mobile claim bằng `code` (+ `sessionId` tùy chọn), trả token mobile |
| `GET` | `/v1/pairing/sessions/{id}` | `efd_`+`sync` | Desktop poll trạng thái phiên của chính mình (hết hạn 10 phút) |
| `GET` | `/v1/link/status` | `efd_`/`efm_` | Trạng thái ghép nối, thiết bị, lần đồng bộ cuối |
| `DELETE` | `/v1/devices/{id}` | `efm_`+`family:admin` (hoặc tự thu hồi chính mình) | Thu hồi thiết bị, token và push registration (desktop chỉ được tự thu hồi chính nó) |
| `POST` | `/v1/devices/token/rotate` | `efd_`/`efm_` | Xoay token của chính thiết bị đang gọi |
| `POST` | `/v1/sync/events` | `efd_`+`sync` | Ingest batch sự kiện |
| `POST` | `/v1/push/registrations` | `efm_` | Đăng ký/cập nhật UnifiedPush endpoint + khóa Web Push fallback |
| `GET` | `/v1/push/config` | `efm_`+`read` | Trạng thái push, VAPID public key và cờ `webSocketEnabled` |
| `GET` | `/v1/push/stream` | `efm_` | Nâng cấp WebSocket; backend giữ kết nối và đẩy notification |
| `GET` | `/v1/preferences` | `efm_`+`read` | Đọc preference thông báo |
| `PUT` | `/v1/preferences` | `efm_`+`prefs` | Cập nhật quiet hours, bật/tắt loại thông báo |
| `GET` | `/v1/reports/daily?from=&to=` | `efm_`+`read` | Báo cáo tóm tắt theo khoảng ngày |
| `GET` | `/v1/reports/sessions?from=&to=` | `efm_`+`read` | Danh sách báo cáo hoạt động phiên |
| `GET` | `/v1/reports/sessions/{sessionId}` | `efm_`+`read` | Chi tiết app/website của một phiên |
| `DELETE` | `/v1/reports/sessions/{sessionId}` | `efm_`+`prefs` | Xóa một báo cáo hoạt động phiên |
| `GET` | `/v1/notifications?before=&limit=` | `efm_`+`read` | Danh sách thông báo đã phát |
| `GET` | `/v1/notifications/{id}` | `efm_`+`read` | Chi tiết metadata thông báo, gồm `referenceId` |
| `POST` | `/v1/commands` | `efm_`+`control` | Tạo lệnh `enable_protection`/`disable_protection`; tối đa 1 pending/desktop; lệnh mới hủy lệnh pending cũ |
| `GET` | `/v1/commands/pending?wait=0..25` | `efd_`+`control` | Long-poll nhận lệnh cho desktop; trả `CommandDto` (đánh dấu `Delivered`) hoặc `204` |
| `POST` | `/v1/commands/{id}/result` | `efd_`+`control` | Desktop báo kết quả `succeeded`/`failed`/`expired` kèm `code`; idempotent |
| `GET` | `/v1/commands/{id}` | `efm_`+`read` | Đọc trạng thái/kết quả lệnh từ app phụ huynh |
| `GET` | `/v1/protection/state` | `efm_`+`read` | Trạng thái bảo vệ mới nhất của máy tính + `lastSeenAtUtc` + `lastChangedAtUtc` |
| `GET` | `/v1/devices` | `efm_`+`read` | Thiết bị trong gia đình |
| `DELETE` | `/v1/family` | `efm_`+`family:admin` | Xóa toàn bộ dữ liệu cloud (body `{"confirmation":"XÓA"}`) |
| `GET` | `/healthz` | không | Health check cho container/orchestrator |

Rate limit fixed-window hai lớp: pre-auth theo IP (**480/phút/IP** tổng và **30 lỗi Bearer/phút/IP** chặn trước khi hash SHA-256 hay đọc SQLite); post-auth gồm tạo phiên **10/giờ/IP**, claim **20/giờ/IP**, tạo lệnh điều khiển **10/giờ/thiết bị mobile** (dùng chung hạn mức **120/phút/token**), sync **60/phút/token**, chung **120/phút/token**;
vượt → `429` kèm `Retry-After` và `code: rate_limited`.

### 4.1. Ghép nối

1. Desktop `POST /v1/pairing/sessions` với `{ desktopName, platform, appVersion?, timeZoneId? }` →
   `{ sessionId, code, pairingUri, expiresAtUtc, desktopToken, cloudBaseUrl }`. Server tạo gia đình,
   thiết bị desktop và token `efd_…` **một lần**; desktop lưu token và hiển thị QR (chứa
   `pairingUri`) cùng mã 8 ký tự, rồi poll `GET /v1/pairing/sessions/{id}` mỗi 2 giây.
2. Mobile quét QR hoặc nhập mã → `POST /v1/pairing/claim` với `{ code, deviceName, platform,
   appVersion?, sessionId?, timeZoneId? }`. Server tìm phiên chưa claim theo hash mã; `sessionId`
   (từ QR) phải khớp nếu có.
3. Claim thành công: server tạo `Device` mobile, phát token `efm_…` (chỉ trả một lần), đánh dấu
   phiên `Claimed`. Desktop poll thấy `Claimed` kèm tên thiết bị mobile.
4. Cả hai bên hiển thị trạng thái "Đã ghép nối"; desktop bắt đầu outbox worker.

Mã ghép nối: Crockford base32 (32 ký tự, bỏ `I/L/O/U`), 8 ký tự, CSPRNG, hết hạn 10 phút, server chỉ
lưu `CodeHash` (unique trên các phiên chưa claim). Mọi lỗi claim (mã sai, hết hạn, đã dùng, quá số
lần) trả thống nhất `410 pairing_unavailable`; tối đa **5 lần claim sai/phiên**, sau đó phiên bị vô
hiệu. Claim dùng cập nhật nguyên tử để hai điện thoại không thể claim cùng một mã.

### 4.2. Ingest

- Batch ≤ **50** sự kiện, body ≤ **64 KB**; vượt → `400 too_many_events` hoặc `413 payload_too_large`.
- Body: `{ "events": [ { clientEventId, type, occurredAtUtc, payload } ] }`. Mỗi event nhận kết quả
  `applied` | `duplicate` | `rejected` kèm `code` khi bị từ chối; HTTP 200 nếu batch đọc được.
- Payload được validate theo whitelist từng type; **field lạ bị từ chối** (`unknown_field`). Số giây
  0–86400, phần trăm 0–100 hoặc null, `timeZoneId` IANA hợp lệ (đổi múi giờ được ghi audit).
- Idempotent theo `(familyId, clientEventId)`; event đã nhận trả `duplicate`, không tạo notification
  lần hai. Event bị từ chối vẫn lưu `SyncEvents.Status = Rejected` để chống retry lặp.
- `daily_summary` upsert theo `(familyId, deviceId, localDate)`, chỉ ghi đè khi `generatedAtUtc` mới
  hơn. `session_activity_report` upsert theo `(familyId, deviceId, sessionId)`, thay toàn bộ activity
  con khi bản mới hơn. Mỗi alert event tạo một `NotificationRecord` (Pending) riêng, dedupe theo
  `clientEventId` (riêng `activity_alert` dedupe theo phút) để retry không tạo trùng; sau đó chuyển
  `Processed` ngay trong cùng transaction; payload không lưu lại.
- Lỗi DB → `503 store_unavailable` để desktop retry; rate limit desktop **60 request/phút/token**.
- Outbox phía desktop: retry backoff 1 → 60 phút, tối đa 5.000 sự kiện/7 ngày; quá hạn thì bỏ bản
  ghi cũ nhất và ghi audit cục bộ.

### 4.3. Push

- `POST /v1/push/registrations` (chỉ thiết bị mobile) upsert token theo device; cùng token ở thiết bị
  khác bị vô hiệu để không gửi trùng. Token invalid (`UNREGISTERED`, `INVALID_ARGUMENT`) bị đánh dấu
  `InvalidatedAtUtc` và không thử lại.
- `GET /v1/push/stream` (chỉ thiết bị mobile) nâng cấp WebSocket, xác thực bằng `efm_` trong header
  `Authorization`; backend gửi payload JSON và heartbeat `{"type":"heartbeat"}` mỗi
  `Push__WebSocketHeartbeatSeconds`. Khi app kết nối lại, backend đánh thức worker để gửi notification
  đang chờ ngay.
- `GET/PUT /v1/preferences`: bật/tắt 7 loại (gồm `activity_alert` và `session_activity_report`),
  quiet hours 22:00–06:00 mặc định, tổng kết ngày 20:30 theo múi giờ gia đình; phút 0–1439,
  `timeZoneId` IANA; đổi preference ghi audit (không chứa token).
- Job gửi chạy mỗi phút (`Push:PollSeconds`): chọn `Notifications` Pending, áp preference + quiet
  hours. Khi có WSS, gửi trực tiếp cho device đang kết nối; nếu không có stream, Web Push chỉ được
  dùng cho registration còn hợp lệ. WSS bật mà thiết bị mobile chưa kết nối thì notification giữ
  `Pending` với `FailureCode = no_transport` và không tăng `AttemptCount`.
- Dedupe khóa unique `(FamilyId, DedupeKey)`; key cảnh báo gắn `clientEventId` nên mỗi sự kiện
  tạo đúng một notification, còn retry cùng sự kiện vẫn idempotent:

  | Category | DedupeKey | Tần suất |
  |---|---|---|
  | `attention_alert` | `attention_alert:{kind}:{clientEventId}` | 1 lần/sự kiện |
  | `daily_summary` | `daily_summary:{localDate}` | 1 lần/ngày/gia đình (job #84) |
  | `protection_off` | `protection_off:{source}:{clientEventId}` | 1 lần/sự kiện |
  | `security_alert` | `security_alert:{kind}:{clientEventId}` | 1 lần/sự kiện |
  | `blocked_attempt` | `blocked_attempt:{clientEventId}` | 1 lần/sự kiện |
  | `activity_alert` | `activity_alert:{yyyyMMdd}:{yyyyMMddHHmm}` | tối đa 1 lần/phút/gia đình |
  | `session_activity_report` | `session_report:{sessionId:N}` | 1 lần/phiên (chỉ khi có mục) |

- Trạng thái: `Pending` → `Sent` | `Failed` | `Suppressed` (`preference_disabled`, `quiet_hours`,
  `no_device`, `family_unavailable`). Lỗi tạm thời retry tối đa 3 lần, backoff 2 → 4 phút; hết lượt
  hoặc toàn bộ token invalid → `Failed`. Security alert bỏ qua quiet hours khi
  `SecurityAlertBypassQuietHours = true` (mặc định).
- Gửi qua WSS bằng đúng 3 khóa `{ "type", "date", "notificationId" }`; fallback Web Push (RFC8030)
  mã hóa RFC8291 với cùng payload. Tiêu đề/nội dung tiếng Việt chung do app tự dựng, không chứa tên
  học sinh, URL hay số liệu chi tiết. Gửi từng endpoint độc lập; `404`/`410` đánh dấu endpoint
  invalid, `429`/`5xx` retry; endpoint, khóa và token không bao giờ nằm trong log.

### 4.4. Đọc dữ liệu cho mobile

Mọi endpoint đọc chỉ trả dữ liệu thuộc gia đình của token; thiết bị khác gia đình trả `404` như không
tồn tại.

- `GET /v1/reports/daily?from=&to=` (`read`): `from`/`to` bắt buộc dạng `yyyy-MM-dd`, khoảng tối đa
  **31 ngày** (tính cả hai đầu), ngược/hợp lệ sai → `400 invalid_range`. Trả mảng
  `DailySummaryDto` sắp xếp tăng dần theo `localDate`; mỗi ngày lấy bản ghi có `UpdatedAtUtc` mới nhất
  (nhiều desktop cùng ngày thì bản mới nhất thắng). `timeZoneId` lấy từ `Families`.
- `GET /v1/reports/sessions?from=&to=` (`read`): cùng quy tắc khoảng ngày với báo cáo ngày (tối đa
  **31 ngày**). Trả danh sách `SessionReportSummaryDto` sắp xếp `StartedAtUtc` giảm dần, gồm
  `id` (report), `sessionId`, ngày, thời gian bắt đầu/kết thúc, trạng thái, nguồn, thời lượng theo
  dõi, số app/website, cờ truncated và toàn bộ tên app/website đã lưu (`appNames`, `websiteNames`);
  mobile hiển thị đầy đủ trong danh sách phiên, còn endpoint chi tiết trả kèm số giây.
- `GET /v1/reports/sessions/{sessionId}` (`read`): chi tiết report kèm danh sách app/website
  (`name`, `seconds`) đã sắp xếp; `404` nếu report không thuộc gia đình hoặc đã bị xóa.
- `DELETE /v1/reports/sessions/{sessionId}` (`prefs`): xóa report + activity con trong một
  transaction, ghi audit `SessionReportDeleted`; `404` nếu không tìm thấy.
- `GET /v1/notifications?before=&limit=` (`read`): mặc định **50**, tối đa **100**, ngoài khoảng →
  `400 invalid_limit`. Sắp xếp `CreatedAtUtc DESC, Id DESC`; `nextBefore` là con trỏ đọc
  (base64url của `{utcTicks}:{id:N}`) để lấy trang kế tiếp ổn định kể cả khi có bản ghi mới; con trỏ
  sai → `400 invalid_cursor`. Mỗi item gồm `id`, `category`, `status`
  (`pending`/`sent`/`suppressed`/`failed`), `createdAtUtc`, `sentAtUtc`, `referenceId` (nếu có);
  không có nội dung nhạy cảm.
- `GET /v1/notifications/{id}` (`read`): trả cùng cấu trúc chi tiết metadata cho một thông báo;
  `referenceId` của `session_activity_report` là Id report để app tải đúng báo cáo.
- `GET /v1/devices` (`read`): danh sách thiết bị trong gia đình kèm `revokedAtUtc`.
- `DELETE /v1/devices/{id}`: thiết bị `efm_` có `family:admin` được thu hồi bất kỳ thiết bị nào trong gia đình; thiết bị `efd_` (kể cả token cũ) chỉ được phép tự thu hồi chính mình (`id == callerDeviceId`, hoặc qua `DELETE /v1/devices/self`), gọi lên thiết bị khác trả `403 forbidden`. Token bị thu hồi mất hiệu lực ngay ở request kế tiếp.
- `DELETE /v1/family` (`family:admin`): body `{ "confirmation": "XÓA" }` (so khớp chính xác, sai →
  `400 confirmation_required`). Xóa cứng ngay trong một transaction theo cascade (thiết bị, token,
  push registration, preference, summary, sync event, notification, pairing session, command, trạng thái bảo vệ) và ghi audit ẩn
  danh `FamilyDeleted` với `FamilyId`/`ActorDeviceId` = NULL.

### 4.5. Điều khiển bảo vệ từ xa và trạng thái bảo vệ

- `POST /v1/commands` (`efm_` + `control`): body `{ "kind": "enable_protection" | "disable_protection", "targetDeviceId": "uuid", "replacePending": true }`. Trả `201 Created` kèm `CommandDto` (TTL **5 phút** tại `expiresAtUtc`). Nếu desktop đang có lệnh ở trạng thái `Delivered` (đang thực thi) hoặc `replacePending=false`, trả `409 command_pending`; nếu đang có lệnh `Pending` chưa giao và `replacePending=true`, lệnh cũ chuyển `Cancelled` (`superseded`) và lệnh mới được tạo. Thiết bị không thuộc gia đình hoặc đã thu hồi trả `404`.
- `GET /v1/commands/pending?wait=0..25` (`efd_` + `control`): long-poll tối đa 25 giây cho desktop; khi có lệnh hợp lệ chưa quá hạn sẽ đánh dấu `Delivered` (`deliveredAtUtc`) và trả `200 CommandDto` (kèm `serverTimeUtc`), hết thời gian chờ trả `204 No Content`. Lệnh quá hạn 5 phút tự chuyển `Expired` và không bao giờ giao cho desktop.
- `POST /v1/commands/{id}/result` (`efd_` + `control`): desktop báo `{ "status": "succeeded" | "failed" | "expired", "code": "...", "message": "..." }`; idempotent theo `(familyId, id)` — báo lặp không đổi trạng thái lần hai.
- `GET /v1/commands/{id}` (`efm_` + `read`): mobile theo dõi tiến trình lệnh; nếu đã quá `expiresAtUtc` mà chưa kết thúc thì server tự chuyển `Expired`.
- `GET /v1/protection/state?deviceId=` (`efm_` + `read`): trả trạng thái bảo vệ mới nhất của desktop trong gia đình (`enabled`, `source`, `scheduleOverrideUntilUtc`, `lastChangedAtUtc`, `updatedAtUtc`, `lastSeenAtUtc`, `serverTimeUtc`).
- Audit cloud: `CommandCreated`, `CommandDelivered`, `CommandCompleted`, `CommandExpired` (không chứa token hay PIN).

## 5. Mô hình dữ liệu SQLite

| Bảng | Cột chính | Ghi chú |
|---|---|---|
| `Families` | `Id`, `CreatedAtUtc`, `TimeZoneId`, `DeletedAtUtc` | một gia đình nhiều thiết bị |
| `Devices` | `Id`, `FamilyId`, `Kind` (`Desktop`/`Mobile`), `DisplayName`, `Platform`, `AppVersion`, `CreatedAtUtc`, `LastSeenAtUtc`, `RevokedAtUtc` | không lưu token thô |
| `DeviceTokens` | `Id`, `DeviceId`, `TokenHash char(64)`, `Scopes`, `CreatedAtUtc`, `LastUsedAtUtc`, `RevokedAtUtc` | hash SHA-256, unique toàn cục |
| `PairingSessions` | `Id`, `FamilyId`, `DesktopDeviceId`, `CodeHash char(64)`, `CreatedAtUtc`, `ExpiresAtUtc`, `ClaimedAtUtc`, `ClaimedByDeviceId`, `AttemptCount` | unique partial trên `CodeHash` khi `ClaimedAtUtc IS NULL` |
| `PushRegistrations` | `Id`, `DeviceId`, `Endpoint`, `P256dh`, `Auth`, `Platform`, `UpdatedAtUtc`, `InvalidatedAtUtc` | endpoint/khóa Web Push là dữ liệu nhạy cảm; unique `(DeviceId, Endpoint)` |
| `NotificationPreferences` | `FamilyId`, `AttentionAlert`, `DailySummary`, `ProtectionOff`, `SecurityAlert`, `BlockedAttempt`, `ActivityAlert`, `SessionActivityReport`, `SecurityAlertBypassQuietHours`, `QuietStartMinutes`, `QuietEndMinutes`, `DailySummaryMinutes`, `TimeZoneId`, `UpdatedAtUtc` | một bản/gia đình |
| `DailySummaries` | `Id`, `FamilyId`, `DesktopDeviceId`, `LocalDate` (TEXT), `SessionsCount`, các cột `*Seconds`, `BlockedAttempts`, `AttentionPercent double?`, `CoveragePercent double?`, `UpdatedAtUtc` | unique `(FamilyId, DesktopDeviceId, LocalDate)` cho upsert; `UpdatedAtUtc` = `generatedAtUtc` mới nhất |
| `SyncEvents` | `Id`, `FamilyId`, `ClientEventId`, `Type`, `ReceivedAtUtc`, `ProcessedAtUtc`, `Status` | unique `(FamilyId, ClientEventId)`; payload xử lý ngay, không lưu |
| `Notifications` | `Id`, `FamilyId`, `Category`, `DedupeKey`, `ReferenceId?`, `LocalDate?`, `CreatedAtUtc`, `SentAtUtc`, `Status`, `FailureCode`, `AttemptCount`, `LastAttemptAtUtc?` | unique `(FamilyId, DedupeKey)`; retry state cho push worker; `ReferenceId` trỏ report cho `session_activity_report` |
| `SessionReports` | `Id`, `FamilyId`, `DesktopDeviceId`, `SessionId`, `LocalDate`, `StartedAtUtc`, `EndedAtUtc`, `Status`, `Trigger`, `TrackedSeconds`, `AppsTruncated`, `WebsitesTruncated`, `CreatedAtUtc`, `UpdatedAtUtc` | unique `(FamilyId, DesktopDeviceId, SessionId)` cho upsert; cascade theo family/device |
| `SessionReportActivities` | `Id`, `SessionReportId`, `Kind` (`App`/`Website`), `Name` (≤128), `Seconds`, `Ordinal` | unique `(SessionReportId, Kind, Name)`; cascade khi xóa report |
| `Commands` | `Id`, `FamilyId`, `DesktopDeviceId`, `RequestedByDeviceId`, `Kind`, `Status`, `CreatedAtUtc`, `DeliveredAtUtc`, `CompletedAtUtc`, `ExpiresAtUtc`, `ResultCode`, `ResultMessage` | unique partial `(DesktopDeviceId)` khi `Status IN ('Pending','Delivered')`; TTL 5 phút; cascade theo family/device |
| `DeviceProtectionStates` | `FamilyId`, `DeviceId`, `Enabled`, `Source`, `ScheduleOverrideUntilUtc`, `ChangedAtUtc`, `UpdatedAtUtc` | PK `(FamilyId, DeviceId)`; upsert latest-wins theo `ChangedAtUtc`; cascade theo family/device |
| `CloudAuditLogs` | `Id`, `FamilyId?`, `ActorDeviceId?`, `Action`, `MetadataJson` (TEXT), `CreatedAtUtc` | FK `SET NULL` để giữ bản ghi ẩn danh sau khi xóa |

Quan hệ cascade từ `Families` xuống các bảng con; riêng `CloudAuditLogs` dùng `ON DELETE SET NULL` để
bản ghi audit còn lại nhưng không còn định danh gia đình/thiết bị. Check constraint bảo vệ dữ liệu:
giây ≥ 0, phần trăm 0–100 hoặc NULL, quiet minutes 0–1439 và `Kind`/`Type`/`Status`/`Category` chỉ nhận
giá trị enum đã định nghĩa.

Migration SQLite `InitialCloudSchema`, `AddSessionActivityReports` và `AddRemoteProtectionControl` nằm trong
`cloud/EduFocus.Cloud.Data/Migrations`. Thời gian
`DateTimeOffset` được lưu thành UTC ticks (INTEGER) để so sánh/sắp xếp ổn định; `DateOnly` lưu TEXT
theo ISO-8601. Startup tự chạy migration khi `EDUFOCUS_CLOUD_AUTO_MIGRATE=true` (mặc định trong
compose); có thể đặt `false` và chạy migration tường minh (`docker compose run --rm api --migrate`
hoặc `dotnet ef database update`).

## 6. Thời hạn lưu trên cloud

| Dữ liệu | Thời hạn | Cơ chế |
|---|---|---|
| `PairingSessions` | 24 giờ sau khi hết hạn | job retention |
| `SyncEvents` | 7 ngày | job retention |
| `Notifications` | 30 ngày | job retention |
| `Commands` | 30 ngày (theo `CreatedAtUtc`) | job retention (`Jobs:CommandDays`) |
| `SessionReports` + `SessionReportActivities` | 30 ngày (theo `UpdatedAtUtc`) | job retention; xóa riêng qua API |
| `DailySummaries` | 180 ngày (theo `UpdatedAtUtc`) | job retention |
| `CloudAuditLogs` | 365 ngày | job retention (trừ khi pháp luật yêu cầu khác) |
| Gia đình đã xóa mềm (`DeletedAtUtc`) | 30 ngày | job retention, xóa cứng + cascade |
| Tài khoản/token | tới khi thu hồi hoặc xóa gia đình | cascade |

Job bảo trì `CloudMaintenanceWorker` chạy mỗi `Jobs:IntervalSeconds` (mặc định 60 giây). SQLite chỉ
cho phép một instance API ghi tại một thời điểm, nên deployment chuẩn chạy đúng một replica; job không
dùng advisory lock. Mỗi lượt job tạo notification `daily_summary` khi đã tới `DailySummaryMinutes`
theo múi giờ gia đình, preference bật, không trong quiet hours và đã có summary của ngày; dedupe
`(FamilyId, DedupeKey)` bảo đảm mỗi ngày một lần. `DELETE /v1/family` xóa cứng đồng bộ ngay khi nhận
yêu cầu; retention chỉ dọn các bản ghi còn sót của gia đình đã xóa mềm (nếu có).

## 7. Bảo mật

- Toàn bộ API sau HTTPS/TLS; HSTS; không nhận HTTP trần.
- Token đục 32 byte, hash SHA-256 phía server; so sánh constant-time; không ghi log.
- Rate limit theo IP/token/endpoint; body size limit; validate schema chặt (reject unknown fields ở
  ingest).
- Pairing code chỉ lưu hash; giới hạn thử; mã hết hạn 10 phút.
- VAPID private key chỉ nằm trong secret của môi trường deploy, **không** commit vào repo, không nằm
  trong image. Endpoint đăng ký phải HTTPS, thuộc allowlist và tối đa 1000 byte; khóa `p256dh`/`auth`
  được kiểm tra kích thước trước khi lưu.
- SQLite chỉ nằm trong volume Docker; API bind mặc định `127.0.0.1` khi chạy sau Caddy; backup mã hóa
  nếu hạ tầng hỗ trợ.
- Audit mọi thao tác xóa/thu hồi và mọi lỗi xác thực bất thường.

## 8. Triển khai và vận hành

- `cloud/docker-compose.yml` là stack duy nhất: `api` + volume `edufocus-data` (SQLite) + `caddy`
  trong profile `tls` (TLS tự động, chỉ service này mở 80/443). API bind mặc định `127.0.0.1:8080`;
  không có database server riêng.
- `Dockerfile` multi-stage, chạy user không phải root, healthcheck `/healthz`; `.dockerignore` loại
  `.env`, `secrets/`, file backup và file `.db` khỏi build context. CI build image và kiểm tra image
  không chứa file bí mật.
- Biến chính: `ConnectionStrings__Sqlite`, `EDUFOCUS_CLOUD_PUBLIC_URL` (hoặc `Cloud__PublicBaseUrl`),
  `Push__WebSocketEnabled`, `Push__WebSocketHeartbeatSeconds`, `Push__Enabled`, `Push__VapidPublicKey`,
  `Push__VapidPrivateKey`, `Push__VapidSubject`, `Push__AllowedEndpointHosts__0…N`,
  `ASPNETCORE_URLS`; rate limit tinh chỉnh qua `RateLimiting__…`, chu kỳ gửi qua `Push__PollSeconds`.
  Job bảo trì: `Jobs__Enabled` (mặc định `true`), `Jobs__IntervalSeconds` (60), thời hạn retention
  `Jobs__PairingSessionHours` (24), `Jobs__SyncEventDays` (7), `Jobs__NotificationDays` (30),
  `Jobs__CommandDays` (30), `Jobs__SessionReportDays` (30), `Jobs__DailySummaryDays` (180), `Jobs__CloudAuditDays` (365),
  `Jobs__SoftDeletedFamilyDays` (30).
  VAPID private key **không** commit, không nằm trong image; nếu `Push__Enabled=true` mà thiếu khóa,
  subject hoặc allowlist thì API từ chối khởi động.
- Migration: compose mặc định `EDUFOCUS_CLOUD_AUTO_MIGRATE=true` để deploy một lệnh; có thể đặt
  `false` và chạy tường minh `docker compose run --rm api --migrate` trước khi đưa API mới lên.
- HTTPS/HSTS tại Caddy + API; chỉ tin `X-Forwarded-For/Proto` khi `Cloud__TrustForwardedHeaders=true`.
  Body request giới hạn 1 MB toàn cục, sync 64 KB; CORS không bật.
- Log JSON ra stdout (rotation ở Docker), redaction `token`/`authorization`/push endpoint; không log body.
- Backup: `cloud/scripts/backup.sh` (snapshot SQLite hằng ngày, giữ 7 bản, tùy chọn mã hóa gpg) và
  `cloud/scripts/restore.sh`; quy trình chi tiết trong [cloud-deploy.md](./cloud-deploy.md).
- Health check `/healthz`; self-host: chủ máy chủ chịu trách nhiệm TLS, backup SQLite, cập nhật
  image, và tuân thủ nghĩa vụ dữ liệu cá nhân tương ứng. Runbook đầy đủ:
  [cloud-deploy.md](./cloud-deploy.md).

## 9. Giới hạn đã biết

- WSS cần app duy trì foreground service; nếu hệ điều hành hoặc chính sách tiết kiệm pin dừng tiến
  trình, app sẽ kết nối lại khi được mở hoặc khi service được khởi động lại. Fallback Web Push chỉ
  hoạt động khi có registration và distributor/Web Push còn hợp lệ.
- Độ trễ phụ thuộc mạng và chính sách tiết kiệm pin của Android; cảnh báo có thể đến muộn.
- Cloud không có timeline chi tiết; app mobile hiển thị tổng hợp ngày, danh sách cảnh báo và — khi
  chia sẻ hoạt động đang bật (mặc định sau khi ghép nối) — danh sách tên app/website theo từng phiên
  (không URL/title).
- Chỉ hỗ trợ bật/tắt bảo vệ từ xa (`enable_protection` / `disable_protection`, TTL 5 phút, yêu cầu sinh trắc học hoặc khóa màn hình điện thoại khi tắt); không hỗ trợ sửa cấu hình blocklist hay xem màn hình từ xa trong bản này.
- SQLite phù hợp một instance API (single-writer); không scale ngang nhiều replica cùng một file. Rate limiting (`pairing:create`, `pairing:claim`, `token`) dùng bộ đếm trong RAM của từng instance API và phân vùng theo IP đối với endpoint chưa xác thực — nhiều thiết bị cùng NAT công cộng sẽ dùng chung hạn mức IP, và khi khởi động lại container bộ đếm sẽ reset. Nếu triển khai sau reverse proxy (Caddy/Nginx), cần cấu hình đúng `Cloud__TrustForwardedHeaders=true` trên mạng nội bộ tin cậy để tránh toàn bộ client dùng chung IP proxy. Nếu cần HA/multi-replica, phải chuyển sang PostgreSQL + distributed rate limiter.
- Triển khai dưới subpath (ví dụ `https://example.com/edufocus`): cả Desktop (`CloudUrlPolicy` / `CloudSyncClient`), Mobile (`CloudServerUrl` / `CloudApiClient` / `PushStreamClient` WSS) đều giữ nguyên tiền tố subpath khi ghép nối và gọi `/v1/...` (reverse proxy strip prefix `/edufocus` trước khi forward vào container API).
- Chính sách Quiet Hours (giờ yên lặng):
  - **Bypass ngay lập tức:** `security_alert` (khi `SecurityAlertBypassQuietHours = true`).
  - **Trì hoãn (Defer) tới khi hết giờ yên lặng (tối đa 24 giờ):** các thông báo tổng hợp/trạng thái quan trọng gồm `daily_summary`, `session_activity_report`, `protection_off` (và `security_alert` nếu tắt bypass) được giữ ở trạng thái `Pending` (`quiet_hours_deferred`) để đẩy ngay sau khi hết khung giờ yên lặng.
  - **Chặn đẩy (Suppress push, vẫn giữ trong danh sách thông báo trong app):** các cảnh báo tức thời (`attention_alert`, `blocked_attempt`, `activity_alert`) được đánh dấu `Suppressed` (`quiet_hours`) nhằm tránh dồn hàng loạt cảnh báo cũ vào buổi sáng.
- Kết nối WebSocket (`/v1/push/stream`) giới hạn tối đa `Push__MaxWebSocketConnectionsPerFamily` (mặc định 8 thiết bị/kết nối đồng thời mỗi gia đình, tự thu hồi kết nối cũ nhất hoặc quá hạn `Push__WebSocketIdleTimeoutSeconds` = 180 giây). Danh sách báo cáo phiên `GET /v1/reports/sessions` hỗ trợ phân trang `limit` (mặc định 100, tối đa 200) và `offset`, kèm header `X-Total-Count` và `X-Has-More`.
- Nếu phụ huynh tự host, chất lượng dịch vụ và trách nhiệm pháp lý thuộc về họ.

## 10. Tài liệu liên quan

- [ADR-20](./adr/ADR-20-optional-cloud-relay.md) — quyết định và đánh đổi cloud relay.
- [ADR-21](./adr/ADR-21-session-activity-sharing.md) — chia sẻ hoạt động theo phiên.
- [ADR-22](./adr/ADR-22-remote-protection-control.md) — điều khiển bật/tắt bảo vệ từ xa từ ứng dụng phụ huynh.
- [cloud-deploy.md](./cloud-deploy.md) — runbook triển khai, backup/restore, rollback, demo LAN.
- [privacy-notice.md](./privacy-notice.md) — thông báo quyền riêng tư bản 2.4.
- [dpia.md](./dpia.md) — data map và đánh giá rủi ro bổ sung cho cloud (bản 2.4).
- [use_cases.md](./use_cases.md) — UC15–UC20.
- [mobile/README.md](../mobile/README.md) — bốn màn hình, điều khiển bảo vệ từ xa, báo cáo hoạt động, push, ký APK và hướng dẫn cài.
- [phase8-e2e-checklist.md](./phase8-e2e-checklist.md) — ma trận E2E, kiểm tra dữ liệu/quyền riêng tư
  và demo script.
- [system_architecture.md](./system_architecture.md) §10–§11 — vị trí cloud trong kiến trúc.
