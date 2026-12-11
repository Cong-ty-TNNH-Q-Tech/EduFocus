# EduFocus Cloud (Phase 8)

Backend tùy chọn cho cloud relay: ghép nối thiết bị, nhận sự kiện tổng hợp, gửi thông báo đẩy qua
kết nối WebSocket (WSS) tích hợp, hoặc Web Push/UnifiedPush (ví dụ ntfy) làm fallback, và trả báo
cáo tóm tắt cho app phụ huynh. Cloud **mặc định tắt** phía desktop; repo này không chứa secret và
không chứa dữ liệu học tập.

- Kiến trúc và API: [../docs/cloud-backend.md](../docs/cloud-backend.md)
- Triển khai production (TLS, backup/restore, rollback, demo LAN): [../docs/cloud-deploy.md](../docs/cloud-deploy.md)
- Quyết định: [../docs/adr/ADR-20-optional-cloud-relay.md](../docs/adr/ADR-20-optional-cloud-relay.md)

## Yêu cầu

- .NET 10 SDK (10.0.200+) để build/test.
- Docker + Docker Compose để chạy API. Backend dùng **SQLite** một file, không cần PostgreSQL.

## Chạy local / development (HTTP) và production (Caddy TLS)

### 1. Local / Development (HTTP loopback `127.0.0.1:8080` & Landing `127.0.0.1:8081`)

Chỉ dùng để phát triển và kiểm thử cục bộ (bản Debug của desktop/mobile cho phép HTTP tới `localhost`/LAN; **bản Release từ chối HTTP không mã hóa** ngoài loopback). Lệnh dưới đây dựng và khởi động **đồng thời cả Cloud API lẫn trang giới thiệu (landing page)**:

```bash
cd cloud
cp .env.example .env
docker compose up --build -d
curl http://localhost:8080/healthz
curl -I http://localhost:8081/
```

- `http://localhost:8080/healthz` trả `{"status":"healthy","checkedAtUtc":"..."}` khi API mở được SQLite; trả `503` và `"unhealthy"` khi database không sẵn sàng. Database nằm trong volume `edufocus-data` tại `/data/edufocus.db`; migration tự chạy khi `EDUFOCUS_CLOUD_AUTO_MIGRATE=true` (mặc định).
- `http://localhost:8081/` phục vụ trang giới thiệu tĩnh của EduFocus (tiếng Việt tại `/` và tiếng Anh tại `/en/`) từ service `landing` (`edufocus-landing`, Nginx unprivileged non-root, nén gzip tĩnh, không cookie/analytics).

### 2. Production (HTTPS + WSS + Landing Page qua reverse proxy Caddy)

Trong môi trường production, `api` và `landing` chỉ lắng nghe HTTP nội bộ trên mạng Docker (giữ `API_BIND=127.0.0.1` và `LANDING_BIND=127.0.0.1`), còn **Caddy** chấm dứt TLS ở cổng `80/443`, định tuyến `/v1/*` + `/healthz` vào `api:8080` (gồm cả `WSS /v1/push/stream`) và định tuyến `/` (cùng tài nguyên tĩnh) vào `landing:8080`:

```bash
EDUFOCUS_DOMAIN=cloud.example.com docker compose --profile tls up -d
```

Caddy tự xin chứng chỉ TLS công khai, bật nén `zstd`/`gzip` và reverse proxy tới cả hai service (với `localhost`, Caddy dùng chứng chỉ nội
bộ). Đặt `EDUFOCUS_CLOUD_PUBLIC_URL=https://cloud.example.com` đúng scheme HTTPS/domain mà desktop và mobile bản Release sẽ gọi, đồng thời giữ `API_BIND=127.0.0.1`, `LANDING_BIND=127.0.0.1` và `CLOUD_TRUST_FORWARDED_HEADERS=true`.

## Chạy API trực tiếp

```bash
cd cloud
export ConnectionStrings__Sqlite="Data Source=edufocus-cloud.db;Foreign Keys=True;Default Timeout=30"
export EDUFOCUS_CLOUD_PUBLIC_URL="http://localhost:8080"
dotnet run --project EduFocus.Cloud.Api
```

Ở môi trường `Development`, nếu không có connection string, API dùng fallback
`Data Source=edufocus-cloud.db;Foreign Keys=True;Default Timeout=30`. Môi trường khác **bắt buộc**
cấu hình `ConnectionStrings__Sqlite`.

## Build và test

```bash
cd cloud
dotnet restore EduFocus.Cloud.slnx
dotnet build EduFocus.Cloud.slnx -c Release
dotnet test EduFocus.Cloud.slnx -c Release
```

Test tích hợp tự tạo database SQLite tạm (không cần service ngoài). Có thể đặt
`EDUFOCUS_CLOUD_TEST_DB` thành một connection string SQLite khác nếu muốn giữ lại file để kiểm tra.

Test tạo lại schema từ migration, kiểm tra unique `(FamilyId, ClientEventId)`, upsert
`DailySummaries`, partial unique index của pairing code, cascade delete, audit ẩn danh, luồng ghép
nối đầy đủ qua HTTP (tạo phiên → claim → trạng thái → link → xoay/thu hồi token), ingest idempotent
(áp dụng/trùng/từ chối, latest-wins, giới hạn batch) và rate limit 429.

## Migration

```bash
dotnet tool restore
dotnet ef database update --project EduFocus.Cloud.Data --startup-project EduFocus.Cloud.Api
dotnet ef migrations add <TenMigration> --project EduFocus.Cloud.Data --startup-project EduFocus.Cloud.Api --output-dir Migrations
```

Startup tự chạy migration khi `EDUFOCUS_CLOUD_AUTO_MIGRATE=true`. Với compose mặc định, biến này
bật để deploy một lệnh; có thể đặt `false` và chạy migration tường minh trước khi rollout:

```bash
docker compose run --rm api --migrate
```

## Cấu trúc

| Project | Vai trò |
|---|---|
| `EduFocus.Cloud.Api` | Minimal API nhóm `/v1`, `/healthz`, xác thực Bearer thiết bị, rate limit, Serilog JSON |
| `EduFocus.Cloud.Contracts` | DTO/enum dùng chung cho API, desktop và mobile; JSON camelCase |
| `EduFocus.Cloud.Data` | Entity, cấu hình EF Core 10 + SQLite, `CloudDbContext`, migration `InitialCloudSchema` |
| `EduFocus.Cloud.Tests` | xUnit: serialization contract, test tích hợp schema/pairing/rate limit và kiểm tra landing page |
| `landing/` | Trang giới thiệu tĩnh EduFocus (VI/EN, SEO, OG image, multi-stage Nginx unprivileged Dockerfile) |

Đã có: pairing (`/v1/pairing`), xác thực token thiết bị (`efd_`/`efm_`), `/v1/link/status`,
`/v1/devices`, `/v1/devices/token/rotate`, ingest 8 loại sự kiện `/v1/sync/events` (batch ≤50, ≤64 KB, idempotent,
latest-wins), push WSS trực tiếp (`GET /v1/push/stream`) + Web Push/UnifiedPush fallback + preferences (#83),
`GET /v1/push/config`, các API đọc/xóa cho mobile (#84, ADR-21: báo cáo ngày, báo cáo hoạt động phiên, notifications có cursor, xóa
thiết bị/gia đình) và điều khiển bảo vệ từ xa (`/v1/commands`, `/v1/protection/state`, TTL 5 phút, ADR-22). App phụ huynh không cần cài ntfy khi cloud bật `Push__WebSocketEnabled` (mặc định).

## Biến môi trường

| Biến | Bắt buộc | Mô tả |
|---|---|---|
| `ConnectionStrings__Sqlite` | Production | Chuỗi kết nối SQLite, ví dụ `Data Source=/data/edufocus.db;Foreign Keys=True` |
| `EDUFOCUS_CLOUD_PUBLIC_URL` | Khuyến nghị | Base URL công khai dùng để tạo QR/pairing URI |
| `EDUFOCUS_CLOUD_AUTO_MIGRATE` | Không | `true` để startup tự chạy migration; compose mặc định bật |
| `ASPNETCORE_ENVIRONMENT` | Không | `Development` bật OpenAPI và fallback DB |
| `ASPNETCORE_URLS` | Không | Mặc định trong Docker là `http://+:8080` |
| `Cloud__TrustForwardedHeaders` | Không | `true` khi chạy sau Caddy/reverse proxy nội bộ (mặc định trong `docker-compose.yml` & `.env.example` là `true`; mặc định khi chạy process trần `appsettings.json` là `false`) |
| `Push__WebSocketEnabled` | Không | Bật kết nối WSS cho app phụ huynh; compose mặc định `true` |
| `Push__WebSocketHeartbeatSeconds` | Không | Chu kỳ heartbeat WSS, mặc định `20` (5–120) |
| `Push__Enabled`, `Push__VapidPublicKey`, `Push__VapidPrivateKey`, `Push__VapidSubject`, `Push__AllowedEndpointHosts__0` | Khi dùng fallback | VAPID và host endpoint UnifiedPush/ntfy |
| `Jobs__*`, `RateLimiting__*` | Không | Chu kỳ retention và giới hạn request |
| `API_BIND`, `API_PORT` | Compose | Địa chỉ/port publish của API; mặc định `127.0.0.1:8080` |
| `LANDING_BIND`, `LANDING_PORT` | Compose | Địa chỉ/port publish của trang giới thiệu `landing`; mặc định `127.0.0.1:8081` |
| `CLOUD_API_IMAGE`, `CLOUD_LANDING_IMAGE` | Không | Image GHCR dùng khi rollout production (để trống khi build cục bộ) |
| `EDUFOCUS_DOMAIN` | Profile `tls` | Domain cho Caddy (phục vụ cả landing `/` lẫn API `/v1/*`, `/healthz`) |

## Bảo mật

- Không commit `.env`, VAPID private key, keystore hay bất kỳ secret nào. `.env.example` chỉ chứa
  giá trị dev.
- Log dùng Serilog JSON; enricher redacts `token`, `authorization`, `endpoint`, `p256dh`, `auth`,
  `code`, `password`, `secret` và các tên tương tự. Không log body của pairing/ingest.
- Compose ánh xạ `PUSH_*` sang `Push__*`; thêm host allowlist thứ hai bằng
  `Push__AllowedEndpointHosts__1`, v.v.
- SQLite chỉ nằm trong volume Docker; API không publish port ra ngoài khi dùng Caddy (`API_BIND` mặc
  định `127.0.0.1`). Volume cần được backup và bảo vệ.
- **Phân biệt giao thức Dev vs Production:** bản thân tiến trình `EduFocus.Cloud.Api` lắng nghe HTTP khi chạy local/dev (`http://localhost:8080`) và cho healthcheck nội bộ trong mạng Docker (`http://localhost:8080/healthz`). Ở production, toàn bộ lưu lượng bên ngoài (HTTPS REST và `WSS /v1/push/stream`) **phải** đi qua Caddy/reverse proxy bật TLS + HSTS (`--profile tls`, `API_BIND=127.0.0.1`, `Cloud__TrustForwardedHeaders=true`); bản Release của desktop và Android từ chối gọi HTTP trần ra mạng ngoài.
- Token thiết bị đục 32 byte (`efd_`/`efm_`), server chỉ lưu SHA-256 hex, so sánh constant-time,
  không log token. Pairing code chỉ lưu hash và dùng một lần.
- Rate limit hai lớp fixed-window: lớp pre-auth theo IP chặn sớm flood (`PreAuthRequestsPerMinute` mặc định 480/phút/IP) và lỗi Bearer sai/ngẫu nhiên (`InvalidAuthPerMinute` mặc định 30/phút/IP) trước khi hash SHA-256 hay chạm SQLite; lớp post-auth theo IP/token giới hạn tạo phiên 10/giờ, claim 20/giờ, lệnh từ xa 10/giờ, sync 60/phút/token, chung 120/phút/token; trả 429 kèm `Retry-After`.
- Phân quyền thu hồi thiết bị: token desktop `efd_` chỉ có `sync,control` và chỉ được phép tự hủy liên kết của chính mình (`DELETE /v1/devices/self` hoặc `DELETE /v1/devices/{ownDesktopId}`), không thể thu hồi điện thoại phụ huynh; chỉ token mobile `efm_` mang `family:admin` mới được thu hồi thiết bị khác trong gia đình.

## CI

`.github/workflows/cloud-ci.yml` chạy restore/build/test trên SQLite tạm, build Docker image ở mọi
PR (không push) và publish image lên GHCR khi tag hoặc chạy thủ công. Workflow này độc lập với CI
desktop, không ảnh hưởng `EduFocus.slnx`.
