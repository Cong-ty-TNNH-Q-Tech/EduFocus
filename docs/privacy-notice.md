# Thông báo quyền riêng tư — EduFocus

Phiên bản 3.0 · Ngày hiệu lực: 2026-12-12 · Áp dụng cho bản EduFocus phát hành từ 2.7.0 (Phase 9)

EduFocus là ứng dụng học tập chạy trên máy tính Windows, do phụ huynh thiết lập và quản lý.
Thông báo này giải thích EduFocus xử lý dữ liệu gì, vì sao, lưu ở đâu, lưu bao lâu, ai có thể
truy cập và phụ huynh/học sinh có những quyền gì. Thông báo được hiển thị trước khi bật giám sát
trong lần thiết lập đầu tiên và luôn mở lại được từ Parent Mode.

Từ phiên bản 2.1.0–2.7.0, EduFocus cung cấp **cloud relay tùy chọn** để gửi thông báo đẩy, xem báo cáo
tổng hợp (gồm chỉ số ước lượng tập trung ánh mắt và ngáp từ Phase 9), bật/tắt bảo vệ từ xa, **xem nhanh
màn hình/webcam theo yêu cầu có mã hóa đầu-cuối tự hủy (mặc định tắt)** và quản lý gói bản quyền **Gia đình
Cá nhân (B2C)** hoặc **Mã Tập thể Nhà trường (B2B)**. Cloud **mặc định tắt**; nếu phụ huynh không ghép nối điện
thoại, toàn bộ tính năng chặn web/chatbot AI và lịch bảo vệ cục bộ vẫn hoạt động hoàn toàn miễn phí trên máy tính.

## 1. Tóm tắt

- Mặc định, EduFocus xử lý dữ liệu **trên chính máy tính đã cài đặt** và không gửi dữ liệu học tập ra
  ngoài. Phụ huynh có thể **tự bật** cloud relay để nhận thông báo và điều khiển bật/tắt bảo vệ trên điện
  thoại; khi bật, tám loại sự kiện tổng hợp có thể được gửi tới backend (mục 6.1). Tên ứng dụng/website
  được gửi mặc định sau khi ghép nối; phụ huynh có thể tắt riêng **Chia sẻ hoạt động theo phiên**.
- **Không lưu ảnh, video, âm thanh hoặc khung hình webcam trong quá trình giám sát thường xuyên.** Khung hình
  camera dùng để phân tích tư thế, hướng nhìn mống mắt (Iris Gaze), độ mở mắt (EAR/PERCLOS) và ngáp (MAR)
  chỉ tồn tại vài mili-giây trong RAM rồi bị ghi đè/xóa ngay; cơ sở dữ liệu chỉ lưu chỉ số vô hướng tổng hợp.
- **Xem nhanh màn hình/webcam từ xa (tùy chọn, mặc định tắt):** chỉ hoạt động khi phụ huynh nhập mã PIN
  trên máy tính để bật riêng từng quyền (*Màn hình* / *Webcam*), gia đình có gói bản quyền hợp lệ, máy tính
  **đang bật Bảo vệ học tập**, và phụ huynh xác thực sinh trắc học trên điện thoại mỗi lần chụp. Ảnh chụp chỉ xử
  lý trong RAM, mã hóa đầu-cuối **Zero-Knowledge E2EE (`X25519 + HKDF-SHA256 + AES-256-GCM`)** nên máy chủ
  Cloud không thể đọc, tự hủy ngay sau **1 lần tải (`Burn-on-Read`, tối đa 5 phút)**, hiển thị trong cửa sổ
  `FLAG_SECURE` tự xóa RAM sau **120 giây** (không có nút lưu/chia sẻ) và **luôn hiện thông báo minh bạch cho học sinh**.
- **Ranh giới tuyệt đối với Nhà trường (gói B2B):** khi phụ huynh kích hoạt bằng Mã Tập thể Nhà trường
  (`EDU-SCH-XXXX-XXXX`), nhà trường chỉ biết số lượng ghế/mã đã kích hoạt theo lớp và thời hạn hợp đồng;
  nhà trường **tuyệt đối không có quyền hay khóa mật mã** để xem báo cáo học tập, tên ứng dụng/website hay ảnh
  xem nhanh tại nhà của học sinh.
- **Không nhận diện danh tính, không phân tích cảm xúc, không tạo hay lưu vector sinh trắc học khuôn mặt.**
- **Không telemetry, không quảng cáo, không bán dữ liệu.** Khi cloud bật, thông báo đẩy mặc định đi
  trực tiếp từ backend tới ứng dụng phụ huynh qua kết nối **WebSocket bảo mật (`WSS /v1/push/stream`)**
  không qua bên thứ ba; chỉ khi dùng kênh dự phòng **UnifiedPush/Web Push** (ví dụ ntfy), distributor đã
  chọn mới nhận endpoint, metadata giao nhận và payload đã mã hóa (mục 7.1).
- Kiểm tra cập nhật mặc định **tắt**; khi phụ huynh bật, ứng dụng chỉ gửi số phiên bản tới máy chủ
  phát hành chính thức và máy chủ này có thể thấy địa chỉ IP kết nối của máy.
- Để hiển thị trang chặn trên cả trang HTTPS, khi bảo vệ đang bật EduFocus cài một **chứng chỉ gốc
  cục bộ** (chỉ trên máy này) và tự phát hành chứng chỉ ngắn hạn cho đúng tên miền đang bị chặn;
  chứng chỉ gốc bị gỡ khi tắt bảo vệ hoặc gỡ cài đặt và khóa riêng không rời khỏi máy.
- Dữ liệu được giữ theo thời hạn (mặc định 30/90/365 ngày; dữ liệu cloud 24 giờ–365 ngày tùy loại)
  và có thể xóa toàn bộ trong Parent Mode bằng PIN; dữ liệu cloud xóa trên app mobile bằng xác nhận
  `XÓA`.

## 2. Ai chịu trách nhiệm

- **Nhà phát triển:** ThanhTrunggDEV (bên cung cấp phần mềm EduFocus).
- **Phụ huynh/người giám hộ:** người trực tiếp cài đặt, cấu hình và quyết định bật giám sát trên
  thiết bị của gia đình; giữ vai trò kiểm soát dữ liệu trên thiết bị.
- Nhà phát triển không có quyền truy cập dữ liệu học tập trên máy của gia đình. Khi phụ huynh bật
  cloud relay, nhà phát triển (hoặc tổ chức tự host backend) xử lý dữ liệu cloud mô tả ở mục 6.1 với
  vai trò bên xử lý/bên kiểm soát tùy mô hình triển khai; vai trò pháp lý chi tiết được nêu trong hồ
  sơ DPIA và cần được tư vấn pháp lý xác nhận trước khi phát hành thương mại.

Kênh liên hệ được liệt kê ở mục 12.

## 3. Dữ liệu được xử lý

EduFocus xử lý các nhóm dữ liệu sau; mặc định tất cả lưu cục bộ, riêng nhóm cloud (mục 6.1) chỉ tồn
tại khi phụ huynh chủ động bật:

- **Cấu hình:** bật/tắt bảo vệ và giám sát, lịch bảo vệ, ngưỡng xao nhãng/vắng mặt, chu kỳ lấy
  mẫu, thời hạn lưu, giao diện/ngôn ngữ, khởi động cùng Windows, lựa chọn kiểm tra cập nhật,
  thiết bị camera đã chọn.
- **Xác thực phụ huynh:** PIN và mã khôi phục chỉ được lưu dưới dạng **hash PBKDF2-SHA256** kèm
  salt; không lưu bản rõ. Số lần nhập sai và thời điểm khóa tạm thời được lưu để chống dò PIN.
- **Phiên học:** thời điểm bắt đầu/kết thúc, nhịp tim ứng dụng (heartbeat), thời lượng hoạt động,
  thời lượng ước lượng tập trung/xao nhãng/vắng mặt/buồn ngủ, thời lượng camera không khả dụng,
  thời gian idle, thời gian lớp trực tuyến, độ tin cậy trung bình, số lần cố truy cập bị chặn và
  ghi chú do phụ huynh tự nhập.
- **Mẫu hoạt động:** tên ứng dụng, tên tiến trình, **tiêu đề cửa sổ** (đã làm sạch và cắt ngắn),
  tên miền và URL đã loại bỏ query/fragment/thông tin đăng nhập, nguồn URL, phân loại
  học/xao nhãng/trung tính/không rõ, trạng thái foreground, cờ lớp trực tuyến và số giây idle.
  Tiêu đề cửa sổ có thể chứa tên tài liệu; dữ liệu này chỉ dùng để phân loại hoạt động, không xuất
  ra báo cáo, CSV hay file log.
- **Sự kiện tập trung & chỉ số mệt mỏi (Phase 9):** trạng thái (`Focused`/`Distracted`/`Absent`/`Drowsy`/`CameraUnavailable`),
  mã lý do (`gaze_off_screen`, `drowsy_eyes`, `frequent_yawning`), chỉ số vô hướng đã tổng hợp (`MeanEar`,
  `PeakMar`, `GazeOffsetRatio`, số lần ngáp `YawnCount`, số giây lệch ánh mắt `GazeDistractedSeconds`, số giây
  buồn ngủ `DrowsySeconds`), thời điểm bắt đầu/kết thúc, thời lượng và độ tin cậy. **Tuyệt đối không lưu khung hình,
  ảnh, mảng 478 tọa độ landmark hay embedding khuôn mặt.**
- **Lần truy cập bị chặn:** loại mục tiêu, tên miền/tên tiến trình đã làm sạch, thời điểm và
  cách quan sát (trang chặn hoặc theo dõi tiến trình). Không lưu nội dung
  trang, tin nhắn hay User-Agent.
- **Audit:** hành động quan trọng (bật/tắt bảo vệ, đổi lịch, đổi PIN, xóa dữ liệu, áp dụng lưu
  trữ...), thời điểm và mã tương quan; không chứa PIN, mã khôi phục hay token.
- **Nhật ký kỹ thuật:** tệp log cục bộ phục vụ chẩn đoán, đã che PIN/mã khôi phục/token/URL đầy
  đủ; tối đa 10 MB mỗi tệp, giữ 14 ngày. UI ghi vào `%LocalAppData%\EduFocus\logs`; service bảo vệ
  ghi vào `%ProgramData%\EduFocus\logs` với cùng quy tắc che dữ liệu.
- **Tệp hỗ trợ hệ thống:** bản sao `hosts` trước khi chặn (để khôi phục), tệp trạng thái watchdog
  hoặc service trong `%ProgramData%\EduFocus\runtime`, và bản xuất CSV do phụ huynh chủ động tạo.
- **Chứng chỉ cục bộ cho trang chặn HTTPS:** một chứng chỉ gốc do EduFocus sinh trên máy, lưu tại
  `%ProgramData%\EduFocus\certificates` và được Windows DPAPI bảo vệ; chỉ phần công khai được cài
  vào kho tin cậy của máy trong thời gian bảo vệ ON, và chỉ chứng chỉ ngắn hạn cho đúng tên miền bị
  chặn mới được phát hành. Không có tên miền hay dữ liệu duyệt web nào được gửi tới bên thứ ba để
  cấp chứng chỉ.
- **Khóa mã hóa DB:** 32 byte ngẫu nhiên dùng để mã hóa cơ sở dữ liệu, được Windows DPAPI bảo vệ
  trong `%ProgramData%\EduFocus\edufocus.key`. Khóa không phải PIN/mật khẩu, không nằm dạng văn bản
  thường và không dùng được trên máy khác.
- **Dữ liệu cloud (tùy chọn, chỉ khi bật):** tám loại sự kiện (`daily_summary` gồm phút học, phút tập
  trung ước lượng, số lần xao nhãng, số lần bị chặn, độ phủ camera, phút lớp trực tuyến;
  `attention_alert` gồm loại và thời lượng; `protection_off` gồm thời điểm và nguồn tắt `parent`/`exit`/`remote`;
  `security_alert` gồm loại và thời điểm; `blocked_attempt` chỉ gồm ngày địa phương; `activity_event`
  gồm tên ứng dụng/website đã làm sạch, phân loại học/xao nhãng/trung tính/không rõ, loại nguồn và
  thời điểm; `session_activity_report` gồm tên ứng dụng/website đã làm sạch kèm số giây, thời gian bắt
  đầu/kết thúc phiên, trạng thái, nguồn phiên và thời lượng theo dõi; `protection_state` gồm cờ bật/tắt
  bảo vệ hiện tại, nguồn `none`/`manual`/`schedule`/`remote`, thời điểm tạm hoãn lịch và thời điểm thay đổi),
  metadata lệnh điều khiển bảo vệ từ xa (`enable_protection` / `disable_protection`, mã định danh thiết bị
  yêu cầu và thiết bị đích, thời điểm tạo/giao/hoàn tất/hết hạn 5 phút và mã kết quả), tên thiết bị, nền tảng,
  kết nối thông báo đẩy trực tiếp WSS (xác thực bằng token `efm_`, metadata kết nối/IP trên máy chủ cloud và
  nhịp tim `heartbeat`), cùng UnifiedPush endpoint và khóa công khai Web Push (chỉ khi bật kênh dự phòng),
  token truy cập cloud (server chỉ lưu hash),
  preference thông báo và log thông báo đã phát. Hai loại `activity_*` được gửi mặc định sau khi ghép
  nối; phụ huynh có thể tắt **Chia sẻ hoạt động theo phiên** bất kỳ lúc nào. Khi tắt bảo vệ từ xa trên điện
  thoại, bước xác thực sinh trắc học hoặc khóa màn hình do hệ điều hành Android xử lý cục bộ trên điện thoại;
  ứng dụng và cloud không nhận dữ liệu sinh trắc học hay mật khẩu khóa máy. Không gửi URL đầy đủ,
  query/fragment, tiêu đề cửa sổ, nội dung trang, tên tiến trình, mẫu hoạt động thô, dữ liệu camera,
  PIN, mã khôi phục hay ghi chú phụ huynh.

- **Dữ liệu bản quyền & gói thuê bao (Phase 9, tùy chọn khi bật cloud):** trạng thái gói của gia đình
  (`trial_family`, `b2c_family_monthly`, `b2c_family_yearly`, `b2b_school_standard`), mã đơn thanh toán
  VietQR/PayOS hoặc mã giao dịch Google Play (máy chủ **không lưu** số thẻ ngân hàng hay thông tin tài khoản
  thanh toán của phụ huynh), bản ghi phân bổ ghế trường học (`SchoolSeatAllocations` chỉ gắn với nhãn lớp học
  như `11B5` khi nhập mã `EDU-SCH-...`) và chứng chỉ bản quyền ngoại tuyến ký số `Ed25519` lưu trong bảng
  `LicenseLeases` đã mã hóa SQLCipher trên máy tính (hạn chứng chỉ 7 ngày + 72 giờ ân hạn ngoại tuyến).
- **Gói tin Xem nhanh E2EE tạm thời (chỉ khi phụ huynh chủ động bật bằng PIN và yêu cầu chụp):** khóa công khai
  `X25519` (32 byte) kèm dấu vân tay `SHA-256` của điện thoại phụ huynh đã ghép nối (`DeviceSnapshotKeys` trên
  cloud và `CloudTrustedDevices` ghim cục bộ trên máy tính để chống tấn công xen giữa MITM), cùng gói bản mã
  `EncryptedSnapshots` (`<= 512 KB`) tồn tại tối đa **5 phút** trên máy chủ và bị **xóa nguyên tử ngay ở lần tải đầu tiên
  (`Burn-on-Read`)**. Máy chủ Cloud không có khóa bí mật `X25519` của điện thoại nên hoàn toàn mù nội dung ảnh.

EduFocus **không** thu thập: vị trí, danh bạ, lịch, email, nội dung clipboard, nội dung trang web,
lịch sử duyệt web đầy đủ, âm thanh micro, dữ liệu sinh trắc học định danh, thông tin thẻ thanh toán hay nhận dạng khuôn mặt.

## 4. Camera, ước lượng Ánh mắt / Ngáp và Xem nhanh E2EE

- Camera chỉ được mở khi phụ huynh bật giám sát và phiên học đang hoạt động (hoặc mở tích tắc 1 khung hình
  khi thực thi lệnh Xem nhanh có đồng thuận trong giờ bảo vệ; nếu Zoom/Google Meet/Teams đang dùng webcam,
  EduFocus nhường hoàn toàn và báo `camera_busy_online_class` để không làm gián đoạn lớp học).
- Trong pipeline tập trung 2 tầng (`YuNet` + `FaceMesh/Iris 478 điểm` ở tốc độ tiết kiệm 1.5–2 FPS), mỗi khung hình
  được xử lý hoàn toàn trong RAM để tính tỷ lệ độ mở mắt (`EAR`/`PERCLOS-60s`), tỷ lệ mở miệng khi ngáp (`MAR`)
  và độ lệch hướng nhìn mống mắt (`Iris Gaze` có bù góc ghi chép vở nếu bật). Khung hình và mảng điểm trung gian
  bị giải phóng ngay trong RAM **trước khi** sự kiện được ghi.
- **Xem nhanh từ xa có mã hóa đầu-cuối (`capture_snapshot`):** mặc định **tắt**. Chỉ khi thỏa mãn đồng thời 4 cổng
  kiểm soát trên máy tính (`Bảo vệ đang BẬT` + `Bản quyền có quyền live_snapshot` + `Phụ huynh đã bật công tắc PIN cho Màn hình/Webcam`
  + `Khóa X25519 của điện thoại khớp khóa đã ghim cục bộ`), máy tính mới chụp ảnh độ phân giải thu gọn trong RAM,
  mã hóa đầu-cuối bằng khóa tạm thời `X25519` (Forward Secrecy) + `AES-256-GCM`, ghi đè `0` lên bộ đệm JPEG gốc
  (`ZeroMemory`), tải bản mã lên Cloud (tự hủy `Burn-on-Read` hoặc sau 5 phút) và **hiển thị ngay banner + thông báo
  tray minh bạch cho học sinh** kèm nhật ký truy cập trong ngày.
  được gửi, không có khung hình hay dữ liệu attention thô.
- Kết quả chỉ là ước lượng (Focused/Distracted/Absent/Drowsy/CameraUnavailable) kèm độ tin cậy và
  có thể sai. EduFocus không phải thiết bị y tế, không phải eye tracker và không dùng để chống
  gian lận thi cử.
- Khi camera bị từ chối quyền, đang bận hoặc không có, EduFocus ghi nhận `CameraUnavailable` và
  giảm độ phủ dữ liệu thay vì suy đoán trạng thái.

## 5. Mục đích và cơ sở pháp lý

Dữ liệu được xử lý để:

- hiển thị cho phụ huynh thời gian học, mức độ tập trung ước lượng và hoạt động trên máy;
- thực thi danh sách chặn web/ứng dụng và lịch bảo vệ do phụ huynh cấu hình;
- tạo báo cáo ngày/tuần/tháng và bản xuất CSV do phụ huynh yêu cầu;
- gửi thông báo đẩy, báo cáo tóm tắt, đồng bộ trạng thái bảo vệ, chuyển lệnh bật/tắt bảo vệ từ xa và — khi chia sẻ hoạt động đang bật (mặc định sau khi ghép
  nối) — báo cáo tên ứng dụng/website theo phiên tới điện thoại phụ huynh đã ghép nối (chỉ khi bật cloud);
- vận hành an toàn: xác thực PIN, chống dò mã, phục hồi sau crash, lưu trữ và xóa dữ liệu.

Cơ sở pháp lý: sự đồng ý của phụ huynh/người giám hộ và việc thực hiện trách nhiệm giáo dục,
giám sát con trong gia đình, tuân thủ **Luật Bảo vệ dữ liệu cá nhân 91/2025/QH15** và
**Nghị định 356/2025/NĐ-CP** (hiệu lực 01/01/2026) cùng văn bản hướng dẫn hiện hành. Dữ liệu
attention/camera của trẻ em được xem là dữ liệu cá nhân nhạy cảm; hồ sơ đánh giá tác động xử lý
dữ liệu cá nhân (DPIA) được lập riêng và phải được tư vấn pháp lý rà soát trước khi phát hành
thương mại.

Cloud relay là **tùy chọn và dựa trên sự đồng ý riêng** của phụ huynh tại thời điểm ghép nối; phụ
huynh có thể rút lại bất kỳ lúc nào (mục 9). Mặc định thông báo đẩy đi trực tiếp qua kết nối WSS tới
chính backend cloud đã chọn; trường hợp bật kênh dự phòng UnifiedPush/ntfy do bên thứ ba vận hành, việc
gửi thông báo đẩy có thể liên quan đến xử lý metadata giao nhận ngoài thiết bị; đánh giá chi tiết và biện
pháp bảo vệ nằm trong [dpia.md](./dpia.md).

## 6. Lưu trữ và bảo vệ

- Cơ sở dữ liệu: `%ProgramData%\EduFocus\edufocus.db` (kèm WAL/SHM và tối đa 3 bản backup).
  Thư mục được cấp quyền chỉ cho Administrators và SYSTEM; tài khoản Windows chuẩn không đọc được.
- Chứng chỉ cục bộ: `%ProgramData%\EduFocus\certificates\block-root-ca.edufocus` chứa khóa riêng
  của CA dưới dạng DPAPI bảo vệ, cùng ACL Administrators/SYSTEM. Thư mục này bị xóa khi gỡ cài đặt.
  Chứng chỉ gốc công khai nằm trong kho `LocalMachine\Root` chỉ khi bảo vệ đang bật; tắt bảo vệ hoặc
  gỡ cài đặt sẽ gỡ bỏ. Khóa riêng của chứng chỉ ngắn hạn chỉ tồn tại trong tiến trình đang phục vụ
  trang chặn và bị xóa khi dừng.
- Cơ sở dữ liệu, WAL/SHM và backup được **mã hóa bằng SQLCipher**. Khóa mã hóa lưu trong
  `edufocus.key` dưới dạng được Windows DPAPI bảo vệ (không phải văn bản thường), cùng thư mục được
  giới hạn cho Administrators/SYSTEM. Nếu file khóa bị mất hoặc dữ liệu được chuyển sang máy khác,
  EduFocus không thể giải mã; phụ huynh cần giữ file khóa cùng bản sao lưu và chỉ khôi phục trên
  cùng máy.
- Log kỹ thuật: `%LocalAppData%\EduFocus\logs` (UI) và `%ProgramData%\EduFocus\logs` (service).
- Bản xuất CSV: `%LocalAppData%\EduFocus\exports` — do phụ huynh chủ động tạo nên nằm ngoài ACL
  thư mục dữ liệu; phụ huynh chịu trách nhiệm bảo vệ và xóa tệp này.
- Trong bản cài MSI, phần bảo vệ (hosts, block page, theo dõi tiến trình, heartbeat) chạy trong
  Windows Service `EduFocusProtection` dưới tài khoản LocalSystem. Service chỉ đọc/ghi cùng cơ sở
  dữ liệu và log mô tả ở trên; camera và attention vẫn chạy trong phiên người dùng, không chuyển
  sang service và không tạo thêm loại dữ liệu.
- PIN/recovery code chỉ lưu hash; khóa Parent Mode tự hết hạn sau 5 phút idle và không được khôi
  phục sau khi khởi động lại.
- Khi cloud tắt (mặc định), toàn bộ dữ liệu nằm trên máy, không có máy chủ của EduFocus.

### 6.1. Cloud relay tùy chọn (Phase 8)

- Khi phụ huynh ghép nối điện thoại, desktop gửi sự kiện tổng hợp qua HTTPS tới backend EduFocus
  (do nhà phát triển vận hành hoặc do phụ huynh/tổ chức tự host). Dữ liệu cloud nằm trong SQLite
  của backend, không nằm trên máy tính học sinh.
- **Chia sẻ hoạt động theo phiên bật mặc định khi ghép nối** và có thể tắt bất kỳ lúc nào. Công tắc
  chỉ hoạt động khi đã ghép nối và đồng ý cloud; tắt công tắc (hoặc ngắt kết nối) dừng ngay việc gửi
  tên ứng dụng/website. Báo cáo hoạt động phiên được lưu tối đa **30 ngày** và có thể xóa từng báo
  cáo trên app mobile. Nội dung push vẫn chỉ là câu chung; tên ứng dụng/website chỉ hiển thị trong
  app sau khi phụ huynh mở mục Báo cáo (danh sách phiên) hoặc báo cáo phiên.
- Token truy cập cloud (`efd_` cho desktop, `efm_` cho mobile) là chuỗi ngẫu nhiên 32 byte; server chỉ
  lưu SHA-256, có scope tối thiểu và có thể thu hồi/xoay vòng. Token lưu trên desktop được DPAPI bảo
  vệ; trên Android lưu trong secure storage của hệ điều hành. Token không bao giờ được ghi log.
- Thông báo đẩy mặc định được gửi trực tiếp qua kết nối **WebSocket bảo mật (`WSS /v1/push/stream`)** từ
  backend tới foreground service trên điện thoại phụ huynh (xác thực bằng header `Authorization: Bearer efm_...`,
  không lưu thêm định danh bên thứ ba). Chỉ khi dùng kênh dự phòng **UnifiedPush/Web Push**, endpoint
  UnifiedPush và khóa công khai Web Push (`p256dh`, `auth`) của điện thoại mới được lưu để gửi thông báo;
  dữ liệu này không chứa nội dung học tập và bị vô hiệu khi phụ huynh xóa thiết bị/gia đình hoặc khi
  distributor báo endpoint không còn hợp lệ.
- Nội dung push trên cả hai kênh (qua TLS trên WSS hoặc mã hóa thêm RFC8291 trên Web Push) chỉ gồm đúng ba
  trường `{ type, date, notificationId }` (cùng gói `heartbeat` rỗng định kỳ trên WSS để giữ kết nối); app
  mobile tự dựng câu tiếng Việt chung. Chi tiết học tập chỉ được tải qua API khi phụ huynh mở app.
- Backend ghi audit thao tác ghép nối/thu hồi/xóa và vòng đời lệnh bật/tắt bảo vệ từ xa (`CommandCreated`,
  `CommandDelivered`, `CommandCompleted`, `CommandExpired`) nhưng không lưu PIN, mã khôi phục, dữ liệu sinh
  trắc học, token thô hay nội dung học tập chi tiết. Lệnh từ xa có thời hạn tối đa **5 phút**, không bao giờ
  áp dụng trễ khi máy tính ngoại tuyến quá hạn, và luôn hiển thị thông báo minh bạch cho học sinh trên máy tính.
- Backend có thể tự host: khi đó chủ máy chủ tự chịu trách nhiệm TLS, backup, retention và nghĩa vụ
  dữ liệu cá nhân; tài liệu vận hành ở [cloud-backend.md](./cloud-backend.md).

## 7. Chia sẻ dữ liệu

- Khi cloud tắt (mặc định), EduFocus **không bán, không chia sẻ, không tải lên** dữ liệu học tập,
  dữ liệu camera hay danh sách hoạt động.
- Không có telemetry, phân tích từ xa hay quảng cáo.
- **Kiểm tra cập nhật là tùy chọn và mặc định tắt.** Khi phụ huynh bật, ứng dụng gửi một yêu cầu
  HTTPS `GET` tới dịch vụ phát hành chính thức với `User-Agent: EduFocus/{version}`. Nội dung yêu cầu không chứa
  dữ liệu học tập, tên máy, danh sách tiến trình hay nội dung màn hình, nhưng máy chủ cập nhật vẫn thấy địa
  chỉ IP và thông tin kết nối tiêu chuẩn. Phụ huynh có thể tắt lại bất kỳ lúc nào trong Parent
  Mode.
- Thay đổi `hosts` chỉ định tuyến tên miền trên máy; không gửi dữ liệu ra ngoài.
- Chứng chỉ cho trang chặn HTTPS được ký bởi CA cục bộ trên máy; EduFocus không liên hệ CA/OCSP/CRL
  bên ngoài và không gửi tên miền bị chặn đi đâu để cấp chứng chỉ.

### 7.1. Cloud relay, kênh đẩy WSS trực tiếp và dự phòng UnifiedPush/ntfy (tùy chọn)

- Khi phụ huynh bật cloud, dữ liệu ở mục 6.1 được gửi qua HTTPS tới backend EduFocus. Nhà phát triển
  không dùng dữ liệu này cho quảng cáo, huấn luyện mô hình hay mục đích khác ngoài vận hành thông báo,
  điều khiển bảo vệ từ xa và báo cáo tóm tắt cho chính gia đình.
- **Kênh đẩy mặc định (WSS trực tiếp):** ứng dụng phụ huynh duy trì kết nối `wss://<cloud>/v1/push/stream`
  trực tiếp tới chính máy chủ Cloud Relay đã ghép nối (mã hóa TLS, xác thực bằng token thiết bị `efm_`).
  Trên kênh này **không có dịch vụ phân phối bên thứ ba nào tham gia**; chỉ máy chủ Cloud Relay thấy địa
  chỉ IP/metadata kết nối TCP/TLS tiêu chuẩn và trao đổi gói heartbeat định kỳ cùng payload thông báo tối
  thiểu `{ type, date, notificationId }`.
- **Kênh dự phòng tùy chọn (Web Push / UnifiedPush):** khi máy chủ tắt WSS hoặc bật thêm Web Push
  (`Push__Enabled=true`) và điện thoại có cài distributor UnifiedPush (ví dụ ntfy), backend gửi **Web Push
  (RFC8030)** qua distributor đó. Distributor/ntfy xử lý endpoint thiết bị, địa chỉ IP và metadata giao
  nhận; nội dung message được mã hóa đầu-cuối RFC8291 bằng khóa do app tạo, chỉ gồm `{ type, date, notificationId }`,
  không chứa chi tiết học tập. Tùy distributor, metadata giao nhận có thể được xử lý ngoài Việt Nam; phụ
  huynh có thể giữ chế độ WSS mặc định hoặc tự host ntfy.
- Không có nhà cung cấp quảng cáo, analytics hay dịch vụ bên thứ ba nào khác tham gia khi cloud bật.
- Nếu phụ huynh tự host backend (và ntfy nếu dùng fallback), toàn bộ dữ liệu cloud/push nằm trên hạ tầng do
  phụ huynh/tổ chức chọn; nhà phát triển không có quyền truy cập.
- Phụ huynh có thể ngắt kết nối hoặc xóa dữ liệu cloud bất kỳ lúc nào (mục 9–10).
- **Giới hạn đã biết:** kênh WSS trực tiếp cần Android giữ foreground service (chính sách tiết kiệm pin của
  một số hãng điện thoại có thể tạm dừng service cho tới khi mở lại ứng dụng); kênh dự phòng Web Push phụ
  thuộc thêm distributor UnifiedPush đã chọn; độ trễ phụ thuộc mạng di động. App mobile xem dữ liệu desktop đã đồng bộ,
  gồm trạng thái bảo vệ và báo cáo hoạt động phiên khi chia sẻ hoạt động đang bật (mặc định sau khi ghép nối); không có
  URL hay tiêu đề cửa sổ, và chỉ hỗ trợ bật/tắt bảo vệ từ xa với hạn hiệu lực 5 phút (yêu cầu sinh trắc học hoặc khóa màn hình điện thoại khi tắt; không sửa blocklist, không xem màn hình). Gỡ ứng dụng không tự xóa dữ liệu
  cloud; phụ huynh phải dùng "Xóa dữ liệu trên cloud" trên app mobile.

## 8. Thời hạn lưu

- Mẫu hoạt động chi tiết: **30 ngày** (có thể chỉnh trong Parent Mode).
- Sự kiện tập trung và lần truy cập bị chặn: **90 ngày** (có thể chỉnh).
- Tóm tắt phiên học và audit: **365 ngày** (có thể chỉnh cho phiên; audit cố định 365 ngày).
- Log kỹ thuật: **14 ngày**; tối đa 10 MB mỗi tệp.
- Backup DB: tối đa **3 bản**, được mã hóa cùng khóa, tạo trước migration và xoay vòng. File khóa
  không nằm trong bản sao lưu; cần được giữ cùng bộ backup.
- Bản sao `hosts`: chỉ giữ trong thời gian cần khôi phục và bị xóa sau khi khôi phục/self-heal.
- Bản xuất CSV: giữ cho tới khi phụ huynh tự xóa; EduFocus không tự xóa tệp bên ngoài DB.
- Dữ liệu của phiên đang hoạt động không bị retention xóa.
- **Dữ liệu cloud (khi bật):** gói bản mã Xem nhanh E2EE (`EncryptedSnapshots`) tối đa **5 phút** và bị xóa
  ngay lập tức sau **1 lần tải (`Burn-on-Read`)**; lệnh `capture_snapshot` hết hạn sau **60 giây**; pairing session
  **24 giờ**; sync event thô để chống trùng **7 ngày**; log thông báo **30 ngày**; lệnh điều khiển từ xa (`Commands`
  trên cloud và `CloudExecutedCommands` chống trùng trên máy tính) **30 ngày**; báo cáo hoạt động phiên **30 ngày**;
  tóm tắt ngày **180 ngày**; trạng thái bảo vệ mới nhất và khóa công khai `X25519` của thiết bị giữ theo vòng đời liên kết
  thiết bị; giao dịch thuê bao/phân bổ ghế và audit cloud **365 ngày**. Xóa gia đình trên app mobile (`XÓA`) xóa ngay toàn bộ
  dữ liệu gia đình trên cloud (kể cả ngay trên màn hình Paywall khi gói đã hết hạn mà không bắt buộc thanh toán trước).

Retention cục bộ chạy tự động mỗi ngày (khoảng 03:00 giờ địa phương) hoặc theo lịch của ứng dụng.
Retention cloud chạy hằng ngày trên backend.

## 9. Quyền của phụ huynh và học sinh

- **Xem dữ liệu:** báo cáo trong Parent Mode; xuất CSV theo khoảng ngày.
- **Chỉnh sửa cấu hình:** phụ huynh sửa mọi thiết lập trong Parent Mode sau khi xác thực PIN.
- **Xóa dữ liệu:** xóa toàn bộ dữ liệu quan sát trong Parent Mode (yêu cầu PIN và gõ đúng chữ
  `XÓA`), hoặc chọn xóa dữ liệu khi gỡ cài đặt. Xóa là không thể hoàn tác. Dữ liệu cloud được xóa
  trên app mobile bằng xác nhận `XÓA` hoặc bằng cách ngắt kết nối và yêu cầu nhà phát triển xóa.
- **Rút lại đồng ý:** tắt giám sát (dừng camera/attention), tắt bảo vệ, hoặc gỡ cài đặt và chọn
  xóa dữ liệu. Với cloud, tắt **Chia sẻ hoạt động theo phiên** (đang bật mặc định sau khi ghép nối)
  để dừng gửi tên ứng dụng/website,
  ngắt kết nối trên desktop (dừng gửi dữ liệu, thu hồi token) hoặc xóa gia đình trên app mobile.
  Việc rút lại không ảnh hưởng tính hợp pháp của xử lý đã thực hiện trước đó.
- **Phản đối/hạn chế xử lý:** tắt giám sát hoặc tắt bảo vệ trong Parent Mode; một số tính năng
  chặn sẽ ngừng hoạt động tương ứng.
- **Khiếu nại:** liên hệ nhà phát triển theo mục 12; nếu chưa được giải quyết, có thể khiếu nại
  tới cơ quan có thẩm quyền về bảo vệ dữ liệu cá nhân theo quy định hiện hành.

Học sinh được phụ huynh thông báo về phạm vi giám sát. Theo quy định hiện hành, trẻ từ đủ 7 tuổi
cần được xem xét ý kiến/sự đồng ý phù hợp độ tuổi khi xử lý dữ liệu cá nhân của trẻ; EduFocus nhắc
phụ huynh xác nhận điều này trong onboarding và không hỗ trợ giám sát che giấu.

## 10. Yêu cầu xóa dữ liệu và thời hạn phản hồi

- **Trong ứng dụng:** xóa ngay khi phụ huynh xác nhận; áp dụng cho mẫu hoạt động, sự kiện tập
  trung, lần truy cập bị chặn và tóm tắt phiên không đang hoạt động. Settings, PIN và audit được
  giữ lại để bảo vệ an toàn; audit ghi nhận thao tác xóa.
- **Qua nhà phát triển:** gửi yêu cầu qua kênh riêng tư ở mục 12. Nhà phát triển sẽ xác nhận tiếp
  nhận trong **72 giờ làm việc** và hướng dẫn hoàn tất trong **30 ngày** kể từ khi xác minh yêu
  cầu, trừ khi pháp luật yêu cầu thời hạn khác. Vì dữ liệu nằm trên máy gia đình, nhà phát triển
  thường không thể xóa thay; hướng dẫn sẽ tập trung vào thao tác xóa cục bộ và gỡ cài đặt.
- **Khi gỡ cài đặt:** mặc định giữ dữ liệu để cài lại; chọn "xóa toàn bộ dữ liệu" hoặc silent
  uninstall với `DELETEUSERDATA=1` để xóa `%ProgramData%\EduFocus`, gồm DB, backup, file khóa
  `edufocus.key` và log của service. File CSV và log của UI trong `%LocalAppData%\EduFocus` cần được
  xóa thủ công.
- **Dữ liệu cloud:** xóa ngay khi phụ huynh chọn "Xóa dữ liệu cloud" trên app mobile và gõ `XÓA`
  (backend cascade toàn bộ gia đình, thiết bị, token, push registration, tóm tắt, báo cáo hoạt động
  phiên, lệnh điều khiển từ xa, trạng thái bảo vệ và thông báo). Từng báo cáo hoạt động phiên có thể xóa riêng trong màn hình báo cáo. Ngắt
  kết nối trên desktop chỉ dừng gửi và thu hồi token desktop; để xóa toàn bộ, phụ huynh dùng app
  mobile hoặc gửi yêu cầu qua kênh ở mục 12. Xóa cloud không thể hoàn tác.
- **Dữ liệu cloud do bên tự host:** chủ máy chủ chịu trách nhiệm thực hiện yêu cầu xóa theo chính
  sách của họ; nhà phát triển không truy cập được backend đó.

## 11. Sự cố dữ liệu

Nếu phát hiện lộ, mất hoặc truy cập trái phép dữ liệu, hãy báo ngay qua kênh riêng tư ở mục 12.
Nhà phát triển sẽ đánh giá phạm vi, hạn chế tác động, khắc phục và thông báo cho các bên liên quan
theo thời hạn luật định (dự kiến trong vòng 72 giờ kể từ khi xác nhận sự cố, theo tư vấn pháp lý).
Sự cố liên quan backend cloud (token, push registration, tóm tắt ngày) được xử lý theo cùng quy
trình, gồm thu hồi token bị ảnh hưởng và thông báo cho phụ huynh. Chi tiết quy trình nằm trong
[dpia.md](./dpia.md) §8.

## 12. Liên hệ

- Báo cáo riêng tư/bảo mật: gửi email riêng tư tới `security@edufocus.vn` (hoặc kênh liên hệ bảo mật chính thức của đơn vị phát hành sản phẩm).
- Yêu cầu về dữ liệu cá nhân: gửi email tới `privacy@edufocus.vn`, ghi rõ tiêu đề `"Yêu cầu dữ liệu cá nhân"` và mô tả yêu cầu. Không gửi PIN, mã khôi phục, dữ liệu học tập hoặc tệp DB trong báo cáo.
- Tài liệu kỹ thuật: [SECURITY.md](../SECURITY.md), [dpia.md](./dpia.md),
  [cloud-backend.md](./cloud-backend.md), [database_schema.md](./database_schema.md) §14/§16/§18.

## 13. Thay đổi thông báo

Khi dữ liệu, mục đích hoặc cách chia sẻ thay đổi, EduFocus cập nhật thông báo này, tăng số phiên
bản và hiển thị lại trong onboarding/bản phát hành tương ứng. Bản 2.1 (2026-11-25) thay FCM bằng
UnifiedPush/ntfy; bản 2.2 (2026-12-07) bổ sung chia sẻ hoạt động theo phiên như một lựa chọn riêng,
mặc định tắt; bản 2.3 (2026-12-07) chuyển chia sẻ hoạt động theo phiên sang bật mặc định khi ghép
nối và phụ huynh có thể tắt bất kỳ lúc nào; bản 2.4 (2026-12-11) bổ sung đồng bộ trạng thái bảo vệ
(`protection_state`), điều khiển bật/tắt bảo vệ từ xa có TTL 5 phút (yêu cầu xác thực sinh trắc học/khóa
màn hình cục bộ khi tắt, không gửi hay lưu PIN trên cloud) và mô tả rõ kênh thông báo đẩy trực tiếp WSS
(`wss://<cloud>/v1/push/stream`) làm kênh chính bên cạnh dự phòng UnifiedPush/Web Push; **bản 3.0 (2026-12-12)**
bổ sung ước lượng hướng nhìn mống mắt (Iris Gaze) & ngáp (Yawn MAR) hoàn toàn trên RAM, tính năng Xem nhanh màn hình/webcam
tùy chọn theo yêu cầu có mã hóa đầu-cuối Zero-Knowledge E2EE (`X25519 + AES-256-GCM`, tự hủy `Burn-on-Read` 5 phút,
cửa sổ `FLAG_SECURE` tự xóa RAM 120 giây, thông báo minh bạch bắt buộc cho học sinh) và hệ thống bản quyền Gói Cá nhân (B2C)
/ Tập thể Nhà trường (B2B) kèm cam kết cách ly dữ liệu nhà trường và quyền xóa dữ liệu miễn phí. Phụ huynh phải xác nhận lại thông báo trước khi bật
cloud lần đầu. Bản đang áp dụng được cài kèm tại `docs/privacy-notice.md` trong thư mục cài đặt
và trong ứng dụng tại mục "Thông báo quyền riêng tư".

---

Tài liệu này là bản diễn giải kỹ thuật về quyền riêng tư của sản phẩm, **không phải tư vấn pháp
lý**. Hồ sơ DPIA và thông báo này cần được luật sư/DPO rà soát trước khi phát hành thương mại.
