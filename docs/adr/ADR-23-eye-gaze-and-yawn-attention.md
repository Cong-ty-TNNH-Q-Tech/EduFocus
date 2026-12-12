# ADR-23: Nhận dạng Ánh mắt (Eye Gaze / Iris) và Ngáp (Yawn Detection) nâng cao đánh giá sự tập trung

- **Status:** Proposed (Phase 9 — Ready for Implementation)
- **Date:** 2026-12-11
- **Issues:** [#179](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/179) (Epic), [#182](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/182), [#183](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/183), [#184](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/184), [#185](https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/issues/185)
- **Related:** [ADR-17](./ADR-17-attention-pipeline.md), [ADR-20](./ADR-20-optional-cloud-relay.md), [phase9-capability-and-roadmap.md](../phase9-capability-and-roadmap.md)

## 1. Bối cảnh & Vấn đề cần giải quyết

Ở kiến trúc hiện tại ([ADR-17](./ADR-17-attention-pipeline.md)):
- `YuNetOnnxDetector` (`src/EduFocus.Infrastructure.Attention/Detection/YuNetOnnxDetector.cs`) chỉ trích xuất **5 điểm mốc khuôn mặt** (2 tâm mắt, đỉnh mũi, 2 khóe miệng) để ước lượng góc quay đầu thô (`HeadYawRatio`, `HeadPitchRatio`).
- Trường `FaceObservation.EyesClosed` luôn mang giá trị `null` trên đường chạy chính; `AttentionClassifier` (`src/EduFocus.Domain/Attention/AttentionClassifier.cs`) chưa có tín hiệu độ mở mí mắt (**EAR**), hướng nhìn mống mắt (**Iris Gaze Vector**) hay biên độ mở miệng theo thời gian (**MAR — Yawn Detection**).

Hệ quả thực tế:
1. **Bỏ lọt xao nhãng bằng ánh mắt (Silent Eye-Diversion):** Học sinh giữ đầu thẳng trước webcam nhưng liếc mắt xuống điện thoại đặt sát bàn phím hoặc liếc sang màn hình phụ trong thời gian dài vẫn bị phân loại nhầm là `Focused`.
2. **Dương tính giả khi ghi chép vở (Note-Taking False Positive):** Học sinh hơi cúi nhẹ đầu ghi bài hoặc nhìn xuống góc dưới màn hình đọc tài liệu PDF bị tính là `Distracted` nếu chỉ xét góc đầu thô mà không kết hợp vector mống mắt.
3. **Thiếu chỉ báo mệt mỏi & buồn ngủ sớm (Drowsiness & Yawning):** Hệ thống chưa nhận biết hiện tượng chớp mắt chậm kéo dài (**PERCLOS**) và ngáp lặp lại (**Yawning**) để nhắc học sinh nghỉ giải lao ngắn hoặc thông báo phụ huynh điều chỉnh giờ ngủ.

---

## 2. Quyết định kiến trúc (Two-Stage In-RAM Vision Pipeline)

Nâng cấp `EduFocus.Infrastructure.Attention` và `EduFocus.Domain.Attention` lên **Pipeline thị giác 2 tầng chạy 100% trên CPU trong bộ nhớ RAM**, giữ nguyên bất biến cốt lõi: **không lưu khung hình, không tạo vector nhận dạng danh tính (no face identity embedding) và không gọi mạng khi phân tích**.

```mermaid
flowchart LR
    A["CameraFrame (640x480 BGR24 in RAM)"] --> B["Stage 1: YuNet Face Detector (ONNX)"]
    B -- "No Face" --> C["LowLight / Absent"]
    B -- "Primary Face ROI (+20% pad)" --> D["Stage 2: Face Mesh + Iris ONNX (478 landmarks)"]
    D --> E["Feature Extractor (EAR, MAR, Iris Gaze, 3D Head Pose)"]
    E --> F["Temporal Sliding Window (PERCLOS-60s + Yawn Bout Detector)"]
    F --> G["AttentionClassifier & AttentionStateMachine"]
    D -. "finally: ZeroMemory / Mat.Dispose()" .-> H["0 Bytes Written to Disk"]
```

### 2.1. Tầng 1 & Tầng 2 ONNX Runtime

1. **Stage 1 — Phát hiện mặt (`YuNetOnnxDetector`, giữ nguyên):**
   - Chạy trên khung hình `640×480` ở tần suất lấy mẫu **1.5 – 2.0 FPS** (mặc định `500 ms/mẫu` khi bật chế độ Gaze & Yawn Pro; tự động lùi về `1000 ms/mẫu` khi máy dùng pin dưới 25% hoặc CPU hệ thống > 85%).
   - Khi có nhiều hơn 1 khuôn mặt trong khung hình, chọn khuôn mặt chính có diện tích hộp giới hạn lớn nhất và gần tâm khung hình nhất (`PrimaryFaceSelector`).
2. **Stage 2 — Lưới điểm mốc mắt, mống mắt & miệng (`FaceMeshIrisOnnxAnalyzer` mới):**
   - Cắt vùng mặt (`Face ROI`) kèm lề `20%`, chuẩn hóa kích thước `192×192` RGB float32 đưa vào mô hình ONNX `face_landmark_with_iris_int8.onnx` (468 điểm mặt + 10 điểm mống mắt = **478 điểm 3D**, dung lượng ~2.8 MB, giấy phép Apache-2.0, kiểm tra mã băm SHA-256 của tệp model khi nạp).
   - Cấu hình `SessionOptions`: `IntraOpNumThreads = 1`, `InterOpNumThreads = 1`, `ExecutionMode = ORT_SEQUENTIAL`, `GraphOptimizationLevel = ORT_ENABLE_ALL`. Chi phí suy luận mục tiêu: **P95 ≤ 14 ms** trên CPU Intel Core i5 thế hệ 8+.
   - Nếu tệp model tầng 2 thiếu hoặc lỗi khởi tạo, hệ thống **degrade an toàn** về `YuNet` 5 điểm hiện hữu (`Capabilities = BasicHeadPoseOnly`) và ghi cảnh báo kỹ thuật một lần mà không làm sập phiên học.

---

## 3. Công thức Toán học & Đặc tả Thuật toán (Chuẩn hóa để Triển khai)

### 3.1. Độ mở mắt (EAR) và Chỉ số buồn ngủ PERCLOS-60s

Với 6 điểm mốc viền mí mắt cho mỗi mắt $(p_1, p_2, p_3, p_4, p_5, p_6)$ theo quy ước MediaPipe Face Mesh:
- Mắt trái: `[33, 160, 158, 133, 153, 144]`
- Mắt phải: `[362, 385, 387, 263, 373, 380]`

$$\text{EAR}_{\text{eye}} = \frac{\lVert p_2 - p_6 \rVert_2 + \lVert p_3 - p_5 \rVert_2}{2 \cdot \lVert p_1 - p_4 \rVert_2 + \varepsilon}, \quad \varepsilon = 10^{-6}$$

$$\text{EAR} = \frac{\text{EAR}_{\text{left}} + \text{EAR}_{\text{right}}}{2}$$

- **Hiệu chuẩn thích ứng cá nhân (`AdaptiveEarBaseline`):**
  - Mỗi học sinh có hình dáng mí mắt khác nhau. Trong 30 mẫu hợp lệ đầu tiên của phiên học (khi mặt nhìn thẳng `|HeadYawRatio| <= 0.18` và `Confidence >= 0.75`), bộ lọc trung vị (`MedianFilter`) ước lượng `BaselineOpenEar`.
  - Ngưỡng nhắm mắt động:
    $$\text{EarClosedThreshold} = \text{ clamp }(0.72 \times \text{BaselineOpenEar},\ 0.15,\ 0.24)$$
    (Trước khi đủ 10 mẫu đầu tiên, dùng mặc định `0.19`).
- **Phân biệt Chớp mắt sinh lý (Normal Blink) vs Nhắm mắt buồn ngủ (`EyesClosed` & `PERCLOS`):**
  - Chớp mắt tự nhiên kéo dài `100–350 ms` (tối đa 1 mẫu lẻ ở 2 FPS) → **không** kích hoạt `Drowsy`.
  - Nhắm mắt kéo dài liên tục `>= 2.0 giây` (tương đương $\ge 4$ mẫu liên tiếp có $\text{EAR} < \text{EarClosedThreshold}$) → `RawAttentionState.Drowsy` với `Reason = "eyes-closed-sustained"`.
  - **PERCLOS-60s:** Trong cửa sổ trượt 60 giây (yêu cầu tối thiểu 30 mẫu hợp lệ), gọi $N_{\text{closed}}$ là số mẫu có $\text{EAR} < \text{EarClosedThreshold}$:
    $$\text{PERCLOS}_{60} = \frac{N_{\text{closed}}}{N_{\text{valid}}}$$
    Nếu $\text{PERCLOS}_{60} \ge 0.35$ → `RawAttentionState.Drowsy` với `Reason = "perclos-high"`.

### 3.2. Nhận dạng Ánh mắt / Hướng nhìn Mống mắt (Iris Gaze Estimation)

Sử dụng 5 điểm mống mắt mỗi bên (tâm mống mắt trái `468`, tâm mống mắt phải `473`) chiếu lên hệ trục hốc mắt cục bộ:
- Ngang (Horizontal Gaze Ratio, chuẩn hóa về $[-0.5, +0.5]$):
  $$g_x = \frac{(x_{\text{iris}} - x_{\text{inner}})\cdot(x_{\text{outer}} - x_{\text{inner}}) + (y_{\text{iris}} - y_{\text{inner}})\cdot(y_{\text{outer}} - y_{\text{inner}})}{\lVert p_{\text{outer}} - p_{\text{inner}} \rVert_2^2 + \varepsilon} - 0.5$$
- Dọc (Vertical Gaze Ratio, chuẩn hóa về $[-0.5, +0.5]$):
  $$g_y = \frac{y_{\text{iris}} - y_{\text{upper\_lid}}}{\lvert y_{\text{lower\_lid}} - y_{\text{upper\_lid}} \rvert + \varepsilon} - 0.5$$

*(Lưu ý: khi $\text{EAR} < \text{EarClosedThreshold} + 0.02$, mí mắt che khuất mống mắt nên đánh dấu `GazeReliable = false` và không cập nhật góc liếc mắt).*

- **Hợp nhất Tư thế Đầu & Ánh mắt (`Head + Gaze Fusion`):**
  - Vector chú ý tổng hợp (trừ đi độ lệch tâm webcam `CalibrationOffset` nếu người dùng đã chạy bước hiệu chuẩn 3 giây):
    $$S_{\text{horizontal}} = \lvert \text{HeadYawRatio} + 1.35 \cdot (g_x - g_{x0}) \rvert$$
    $$S_{\text{vertical}} = \text{HeadPitchRatio} + 1.25 \cdot (g_y - g_{y0})$$
  - Quy tắc phân loại trong `AttentionClassifier`:
    1. Nếu `GazeReliable` và $S_{\text{horizontal}} > \text{GazeHorizontalThreshold}$ (mặc định `0.34`) → `RawAttentionState.Distracted` (`Reason = "gaze-off-screen-horizontal"`).
    2. Nếu `GazeReliable` và $S_{\text{vertical}} > \text{GazeDownPhoneThreshold}$ (mặc định `0.42`, loại trừ chế độ `AllowNoteTakingDownGaze` khi phụ huynh bật cho môn viết tay) → `RawAttentionState.Distracted` (`Reason = "gaze-down-off-screen"`).
    3. Nếu đầu hơi xoay nhẹ (`HeadYawRatio = 0.33`) nhưng mắt liếc ngược lại nhìn thẳng vào màn hình khiến $S_{\text{horizontal}} \le 0.28$ → giữ `RawAttentionState.Focused` (`Reason = "gaze-compensated-frontal"`), giảm hẳn cảnh báo sai!

### 3.3. Nhận dạng Ngáp (Yawn Detection via MAR & Temporal Bout Filter)

Sử dụng 8 điểm viền môi trong `(m_1..m_8)`:
- Khóe miệng trái/phải: `m_1 = 78`, `m_5 = 308`
- Cặp điểm môi trên – môi dưới trong: `(m_2=81, m_8=178)`, `(m_3=13, m_7=14)`, `(m_4=311, m_6=402)`

$$\text{MAR} = \frac{\lVert m_2 - m_8 \rVert_2 + \lVert m_3 - m_7 \rVert_2 + \lVert m_4 - m_6 \rVert_2}{3 \cdot \lVert m_1 - m_5 \rVert_2 + \varepsilon}$$

- **Bộ lọc Tách Ngáp khỏi Nói chuyện (`YawnBoutDetector` trong `EduFocus.Domain.Attention`):**
  - Khi học sinh phát biểu trong lớp Google Meet/Zoom, miệng đóng mở liên tục làm `MAR` dao động nhanh giữa `0.05` và `0.55`.
  - Một **cơn ngáp hợp lệ (`YawnEvent`)** chỉ được xác nhận khi thỏa đồng thời:
    1. **Biên độ mở lớn:** $\text{MAR} \ge \text{YawnMarThreshold}$ (mặc định `0.60`) duy trì liên tục trong khoảng **`2.5 giây ≤ Duration ≤ 9.0 giây`**.
    2. **Độ ổn định đỉnh mở miệng:** Hệ số biến thiên chuẩn hóa trong pha đỉnh thấp (không dao động nhịp nói nhanh) và không bị che miệng hoàn toàn (`MouthConfidence >= 0.65`).
    3. **Thời gian trơ chống đếm trùng (Refractory Cooldown):** Sau khi chốt 1 cơn ngáp và `MAR` hạ xuống dưới `0.30`, khóa bộ đếm trong `8.0 giây` tiếp theo để một cơn ngáp dài không bị tách thành 2 lần.
- **Tác động lên trạng thái Tập trung & Mệt mỏi:**
  - Bộ theo dõi cửa sổ trượt 10 phút (`FatigueWindowTracker`) đếm `YawnCount10m`:
    - `1–2 lần ngáp / 10 phút`: giữ trạng thái hiện tại nhưng phát sự kiện phụ `FatigueIndicator = MildYawning`, hiển thị gợi ý nhẹ trên Không gian Học sinh (*"Bạn có vẻ hơi mỏi — hãy vươn vai hoặc uống ngụm nước nhé!"*).
    - `>= 3 lần ngáp / 10 phút` **HOẶC** (`>= 1 lần ngáp / 5 phút` **VÀ** `PERCLOS_60 >= 0.25`): chuyển trạng thái sang `AttentionState.Drowsy` (`Reason = "frequent-yawning"`), ghi `AttentionEvent` và (nếu đã bật Cloud Relay) gửi cảnh báo tổng hợp `attention_alert` (`subKind = "drowsy_fatigue"`, kèm `yawnCount10m`, không chứa hình ảnh).

---

## 4. Thay đổi Mô hình Dữ liệu, Giao diện & Đồng bộ

### 4.1. Domain & Ports (`EduFocus.Domain` / `EduFocus.Ports`)
- Mở rộng bản ghi bất biến `FaceObservation` (giữ tương thích ngược qua tham số mặc định):
  - `double? EyeAspectRatio = null`
  - `double? MouthAspectRatio = null`
  - `double? GazeHorizontalRatio = null`
  - `double? GazeVerticalRatio = null`
  - `bool GazeReliable = false`
- Bổ sung `YawnBoutDetector` và `FatigueSlidingWindow` thuần C# trong `EduFocus.Domain.Attention` (100% deterministic unit-testable với đồng hồ giả lập, không phụ thuộc OpenCV).
- Mở rộng `AttentionThresholds` với: `EarClosedThreshold`, `PerclosWindowSeconds`, `PerclosDrowsyRatio`, `GazeHorizontalThreshold`, `GazeVerticalThreshold`, `YawnMarThreshold`, `YawnMinDurationSeconds`, `FrequentYawnCountPer10Min`, `AllowNoteTakingDownGaze`.

### 4.2. Cơ sở dữ liệu SQLite (`EduFocus.SqliteDataAccess`)
- Migration mới `AddGazeAndYawnMetrics`:
  - Bảng `AttentionEvents`: thêm cột nullable `ReasonCode` (`TEXT`, max 48, ví dụ `gaze-off-screen-horizontal`, `perclos-high`, `frequent-yawning`), `MeanEar` (`REAL NULL`), `PeakMar` (`REAL NULL`).
  - Bảng `SessionSummaries`: thêm `YawnCount` (`INTEGER NOT NULL DEFAULT 0`), `GazeDistractedSeconds` (`INTEGER NOT NULL DEFAULT 0`), `DrowsySeconds` (`INTEGER NOT NULL DEFAULT 0`).
  - Bảng `AppSettings`: thêm `EnableEyeGazeTracking` (`INTEGER DEFAULT 1`), `EnableYawnDetection` (`INTEGER DEFAULT 1`), `AllowNoteTakingDownGaze` (`INTEGER DEFAULT 0`), `GazeCalibrationOffsetX` (`REAL DEFAULT 0`), `GazeCalibrationOffsetY` (`REAL DEFAULT 0`).

### 4.3. Giao diện Desktop WPF & Mobile Android
- **Desktop (`CameraCheck` & `ParentModeWindow`):**
  - Bước kiểm tra camera có thêm nút **"Hiệu chuẩn hướng nhìn 3 giây"**: yêu cầu học sinh nhìn vào chấm tròn giữa màn hình trong 3 giây để lưu `(GazeCalibrationOffsetX, GazeCalibrationOffsetY)`.
  - Bảng báo cáo phiên học bổ sung thẻ **"Chỉ số Ánh mắt & Mệt mỏi"**: tổng số lần ngáp, thời gian xao nhãng do liếc mắt rời màn hình và thời lượng buồn ngủ kèm độ phủ camera.
- **Cloud & Mobile (`EduFocus.Cloud.Contracts` / `EduFocus.Parent.Core`):**
  - Mở rộng `DailySummaryDto` và `SessionReportDto` thêm các trường tùy chọn `YawnCount`, `DrowsySeconds`, `GazeDistractedSeconds` (tương thích ngược JSON với client cũ).
  - Mở rộng `attention_alert` thêm `reason: "gaze_off_screen" | "frequent_yawning" | "drowsy_eyes"` để thông báo đẩy tiếng Việt trên điện thoại phụ huynh mô tả rõ nguyên nhân (ví dụ: *"Con có dấu hiệu buồn ngủ / ngáp nhiều lần trong 10 phút qua"*).

---

## 5. Ràng buộc Quyền riêng tư, Bản quyền & Hiệu năng

1. **Quyền riêng tư:** Toàn bộ 478 tọa độ landmark và tensor mống mắt chỉ tồn tại trong stack/heap ngắn hạn của một chu kỳ `Analyze()`, tuyệt đối không lưu tọa độ khuôn mặt xuống SQLite hay gửi lên Cloud (chỉ lưu các con số vô hướng tổng hợp như số lần ngáp, số giây và mã lý do).
2. **Kiểm soát Gói Bản quyền (Entitlement Gate — liên kết [ADR-25](./ADR-25-subscription-licensing-b2c-b2b-school.md)):**
   - Khi thiết bị ở gói `Free / Basic`, pipeline chỉ chạy tầng 1 `YuNet` cơ bản; tính năng tầng 2 (`EyeGaze + Yawn Fatigue Analytics`) được mở khóa khi có quyền `advanced_attention_ai` thuộc **Gói Cá nhân Pro** hoặc **Gói Tập thể Nhà trường**.
3. **Ngân sách hiệu năng (NFR):**
   - Tổng thời gian xử lý `Stage 1 + Stage 2` trung vị `< 18 ms/khung`, P95 `< 30 ms/khung`.
   - CPU trung bình toàn tiến trình ở 2 FPS `< 4.5%` trên CPU 4 nhân phổ thông; RAM tăng thêm từ model tầng 2 `< 35 MB`.
