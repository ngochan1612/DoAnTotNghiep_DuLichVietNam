# Số liệu đo được (phục vụ chương đánh giá)

Đo ngày 25/11/2026 trên máy phát triển: Windows 11, SQL Server Express, API .NET 10 chạy cấu hình Release (log mức Warning),
k6 v0.54.0, Ollama `llama3.2:3b` chạy trên cùng máy. Mọi lệnh đo nằm ở cuối file để đo lại.

**Cập nhật 06/12/2026:** đo lại ST05 (mục 2), AI01 (mục 3), số test tự động (mục 5); thêm truy vấn tổng hợp `AiRequestLogs`
(mục 4, phần “Nhật ký gọi AI”) và dữ liệu mẫu cho Web Admin (mục 6). Phần k6 (mục 1) và AI02 với Llama (mục 4) giữ số liệu ngày 25/11 và 05/12.

**Dữ liệu:** địa điểm thật từ OpenStreetMap (6.074 địa điểm du lịch đang hiển thị, 3.471 cơ sở hỗ trợ khẩn cấp) và dữ liệu
người dùng **mô phỏng** bằng Bogus (`seed-demo --users 200`, hạt giống cố định 2026): 200 người dùng, 2.194 lượt theo dõi,
3.313 check-in, 1.014 đánh giá, 654 bài viết, 2.626 lượt thích, 309 bình luận, 1.574 báo giá. Bộ sinh dữ liệu tuân theo quy tắc
nghiệp vụ (check-in ≤ 300 m, mỗi ngày một lần; bài viết gắn ≥ 1 địa điểm; mỗi người một đánh giá cho một địa điểm).
Ngày 06/12/2026, sau khi thêm bài viết mẫu có ảnh và phần bổ sung cho Web Admin (mục 6): 210 người dùng mẫu, 3.497 check-in,
1.046 đánh giá, 704 bài viết, 1.574 báo giá.

## 1. Hiệu năng API (k6, 100 người dùng đồng thời)

Tiêu chí nghiệm thu: 95 % request < 1 giây với 100 người dùng đồng thời → **Đạt** ở cả hai kịch bản.
Mỗi người dùng ảo lặp lại kịch bản, nghỉ 1 giây giữa hai nhóm request; tăng dần trong 20 giây, giữ 100 người dùng 60 giây.

### Bảng tin (XH02), người dùng đã đăng nhập — `perf/feed.js`

100 người dùng ảo, 96 giây, 14.560 request (152 request/giây), lỗi 0 %. Gồm cả 100 lượt đăng nhập lúc chuẩn bị.

| Endpoint | TB (ms) | Trung vị | P90 | P95 | P99 | Max | P95 < 1 s |
|---|---:|---:|---:|---:|---:|---:|:---:|
| `GET /feed` (đang theo dõi) | 52 | 52 | 85 | 96 | 198 | 256 | Đạt |
| `GET /feed?mode=explore` | 41 | 40 | 68 | 80 | 152 | 207 | Đạt |
| `GET /posts/{id}/comments` | 6 | 4 | 12 | 16 | 33 | 54 | Đạt |
| `GET /notifications/unread-count` | 3 | 2 | 6 | 8 | 12 | 51 | Đạt |
| **Tất cả** | 26 | 12 | 69 | **79** | 132 | 256 | **Đạt** |

### Khám phá địa điểm (DD01–DD03, PR, TI), khách chưa đăng nhập — `perf/places.js`

100 người dùng ảo, 92 giây, 16.136 request (175 request/giây), lỗi 0 %.

| Endpoint | Số request | TB (ms) | Trung vị | P90 | P95 | P99 | Max | P95 < 1 s |
|---|---:|---:|---:|---:|---:|---:|---:|:---:|
| Tìm theo tên + tỉnh (`/places?q=`) | 2.305 | 470 | 486 | 727 | 798 | 961 | 1.229 | Đạt |
| Quanh tôi 3 km (`/places?lat&lng&radiusKm`) | 2.305 | 440 | 417 | 751 | 896 | 1.104 | 1.385 | Đạt |
| Bản đồ theo khung nhìn (`/places/map`) | 2.305 | 220 | 197 | 405 | 475 | 592 | 776 | Đạt |
| Chi tiết (`/places/{id}`) | 2.305 | 58 | 41 | 74 | 190 | 513 | 818 | Đạt |
| Đánh giá | 2.305 | 28 | 26 | 44 | 50 | 155 | 422 | Đạt |
| Bảng giá cộng đồng | 2.305 | 56 | 52 | 88 | 101 | 287 | 550 | Đạt |
| Thời điểm lý tưởng | 2.305 | 38 | 38 | 64 | 73 | 90 | 582 | Đạt |
| **Tất cả** | 16.136 | 187 | 64 | 543 | **661** | 897 | 1.385 | **Đạt** |

**Nhận xét:** tìm kiếm theo tên (`LIKE '%…%'` trên cột chuẩn hóa không dấu) và tìm quanh vị trí (lọc `geography` + sắp xếp
theo khoảng cách) là hai truy vấn nặng nhất, P95 gần ngưỡng 1 giây; SQL Server Express bị giới hạn CPU và bộ nhớ. Hướng cải thiện
nếu cần: full-text index cho tên, cache kết quả tìm kiếm phổ biến vài phút.

## 2. Tối ưu thứ tự lộ trình (ST05)

Đo lại ngày 06/12/2026 (lần đo 25/11 cho kết quả tương tự: tiết kiệm 25–56 %). Lệnh `evaluate-routes --runs 100`: 100 lịch trình ngẫu nhiên cho mỗi cỡ, các điểm cách nhau ≤ 10 km ở TP.HCM, thứ tự ban đầu là
thứ tự thêm vào, lưu lại 60 phút mỗi điểm, bắt đầu 08:00 thứ Bảy, có giờ mở cửa thật (OSM). Khoảng cách Haversine × 1,3; 25 km/h.

| Số điểm | Thuật toán | Km ban đầu (TB) | Km sau tối ưu (TB) | Tiết kiệm TB | Tiết kiệm trung vị | Thời gian TB | Thời gian max | Có cảnh báo giờ mở cửa |
|---:|---|---:|---:|---:|---:|---:|---:|---:|
| 4 | vét cạn | 17,2 | 12,8 | 23,6 % | 24,9 % | 0,3 ms | 10,8 ms | 1 % |
| 6 | vét cạn | 33,0 | 19,2 | 40,5 % | 41,9 % | 1,3 ms | 24,4 ms | 0 % |
| 8 | vét cạn | 44,4 | 22,8 | 47,3 % | 47,1 % | 66,4 ms | 321,2 ms | 1 % |
| 10 | láng giềng gần nhất + 2-opt | 57,8 | 27,6 | 50,8 % | 50,5 % | 0,3 ms | 1,6 ms | 2 % |
| 12 | láng giềng gần nhất + 2-opt | 69,5 | 30,2 | 55,7 % | 56,2 % | 0,4 ms | 1,3 ms | 1 % |
| 15 | láng giềng gần nhất + 2-opt | 86,9 | 37,2 | 56,2 % | 56,8 % | 0,8 ms | 4,4 ms | 4 % |

**Nhận xét:** tiết kiệm 24–56 % quãng đường so với thứ tự người dùng thêm vào, tăng theo số điểm. Vét cạn 8 điểm (40.320 hoán vị)
trung bình 66 ms, chậm nhất 0,32 giây (lần đo này chạy song song với `dotnet test`; lần đo 25/11 khi máy rảnh: 34 ms, tối đa 88 ms);
với > 8 điểm, heuristic chạy dưới 5 ms. Tỉ lệ có cảnh báo giờ mở cửa 0–4 %.

## 3. Gợi ý địa điểm (AI01) — Precision@K

Đo lại ngày 06/12/2026. Lệnh `evaluate-recommendations --k 10`. Tách theo thời gian: 80 % check-in cũ nhất là lịch sử, 20 % mới nhất là đáp án.
Với mỗi người dùng mẫu (≥ 5 check-in lịch sử, có địa điểm mới trong phần đáp án), ứng viên là các địa điểm trong bán kính 20 km
quanh vị trí quen thuộc (trung vị toạ độ các check-in lịch sử), trừ nơi đã đến; độ phổ biến, điểm Bayes và yếu tố xã hội chỉ tính
từ phần lịch sử. Tách tại 26/09/2026 (2.797 check-in lịch sử, 700 check-in kiểm tra); 140 người dùng, trung bình 3,6 địa điểm
cần đoán trong khoảng 4.460 ứng viên.

| Phương pháp (trọng số S1/S2/S3/S4/S5) | P@5 | P@10 | Recall@10 | HitRate@10 |
|---|---:|---:|---:|---:|
| Công thức AI01 theo đặc tả (0,35/0,25/0,20/0,10/0,10) | 0,033 | 0,024 | 0,058 | 0,207 |
| Chỉ sở thích (S1) | 0,001 | 0,001 | 0,001 | 0,007 |
| Chỉ khoảng cách (S2) | 0,001 | 0,001 | 0,004 | 0,007 |
| Chỉ phổ biến (S4) | 0,059 | 0,037 | 0,091 | 0,271 |
| Ngẫu nhiên | 0,000 | 0,001 | 0,002 | 0,007 |

Dò 216 bộ trọng số trên 70 người dùng, đo trên 70 người dùng còn lại:

| Bộ trọng số (đo trên nửa kiểm tra) | P@5 | P@10 | Recall@10 | HitRate@10 |
|---|---:|---:|---:|---:|
| Mặc định theo đặc tả (0,35/0,25/0,20/0,10/0,10) | 0,023 | 0,016 | 0,034 | 0,143 |
| Tốt nhất khi dò (0/0,25/0/0,50/0) | 0,034 | 0,027 | 0,062 | 0,229 |

**Nhận xét:**
- Công thức AI01 tốt hơn ngẫu nhiên khoảng 24 lần (P@10 0,024 so với 0,001); 20,7 % người dùng có ít nhất một địa điểm đúng trong 10 gợi ý.
- So với lần đo 25/11 (P@10 0,028, HitRate@10 0,226), các chỉ số giảm nhẹ vì phần đáp án nay có cả check-in bổ sung cho Web Admin
  (mục 6): các check-in này rải ngẫu nhiên theo độ phổ biến, không theo sở thích từng người, nên khó đoán hơn.
- Trên dữ liệu mô phỏng này, “chỉ phổ biến” cao hơn công thức đầy đủ vì bộ sinh dữ liệu cho độ phổ biến ảnh hưởng mạnh nhất
  đến lựa chọn; S1 và S2 đứng riêng gần như không phân biệt được hàng nghìn ứng viên (cùng danh mục thì cùng S1, S2 giảm chậm).
- Khi dò, bộ trọng số tốt nhất dồn vào phổ biến (S4) và khoảng cách (S2), P@10 trên nửa kiểm tra 0,016 → 0,027. Kết quả dò thay đổi
  giữa các lần đo (25/11 là 0,15/0/0/0,10/0,20), cho thấy dữ liệu mô phỏng chưa đủ để chọn trọng số. Trọng số nằm trong cấu hình
  `Recommendation:Weights`; vẫn giữ mặc định theo đặc tả, cần dữ liệu người dùng thật để chọn lại.

## 4. Lịch trình AI (AI02) — `llama3.2:3b` qua Ollama

Lệnh `evaluate-ai --runs 12`: gọi đúng đường đi của app (`ItineraryDraftService`), 1–3 ngày, 3 nhịp độ, TP.HCM và Khánh Hòa.

| Chỉ số | Prompt cũ (10 yêu cầu) | Prompt mới + hậu kiểm (12 yêu cầu) |
|---|---:|---:|
| Thành công (JSON hợp lệ sau tối đa 2 lần gọi lại) | 100 % | 100 % |
| JSON hợp lệ ngay lần gọi đầu | 100 % | 100 % |
| `placeId` hợp lệ (giữ lại / tổng) | 100 % (10/10) | 90,8 % (69/76) |
| Địa điểm nhận được / yêu cầu | ≈ 10 % (1 địa điểm mỗi lịch trình) | 82,9 % (68/82) |
| Lịch trình đủ địa điểm mỗi ngày (thiếu tối đa 1) | — | 83,3 % |
| Số lần gọi trung bình mỗi yêu cầu | 1,00 | 1,33 |
| Thời gian phản hồi TB / trung vị / P95 | 2,3 / 1,3 / 11,5 s | 6,8 / 5,0 / 22,7 s |

**Nhận xét:**
- JSON luôn hợp lệ, nhưng với prompt cũ mô hình 3B chép nguyên ví dụ trong prompt (1 ngày, 1 địa điểm).
- Đã sửa theo 2 hướng:
  - prompt nêu rõ số ngày và số địa điểm mỗi ngày, ví dụ không còn chứa mã thật;
  - thêm hậu kiểm: kết quả thiếu địa điểm được gọi lại kèm lý do, trong giới hạn tối đa 2 lần.
- Sau khi sửa, 82,9 % số địa điểm yêu cầu được trả về.
- Bộ lọc `placeId` loại 7 mã không có trong danh sách đã gửi (9,2 %), đúng quy tắc hậu kiểm của mục 9.
- Lần gọi đầu chậm hơn (khoảng 11 giây) vì Ollama nạp mô hình vào bộ nhớ.
- Lịch trình AI chỉ là bản nháp: người dùng sửa rồi mới lưu.

### Xếp ngày theo bản đồ và mục đích chuyến đi (05/12/2026)

Đo trên dữ liệu thật, `llama3.2:3b`, mỗi kịch bản 1 lần. "Km" là tổng quãng đường các ngày (Haversine × 1,3); "độ rộng" là khoảng cách xa nhất giữa 2 điểm trong cùng một ngày.

| Kịch bản | Trước | Sau |
|---|---|---|
| Lâm Đồng, 3 ngày, Kết hợp | 461,8 km; độ rộng mỗi ngày 49–172 km (Đà Lạt, Mũi Né… lẫn trong một ngày) | 27,3 km; độ rộng 3,0–8,8 km, cả 3 ngày ở Đà Lạt |
| TP.HCM, 2 ngày, Kết hợp | 11,2 km, 7 điểm; mô hình chỉ trả 4 điểm sau 3 lần gọi | 13,4 km, 8 điểm; mỗi ngày 2 tham quan + 1 quán ăn trưa + 1 cà phê, 1 lần gọi |
| TP.HCM, 2 ngày, Ẩm thực | — | 9,7 km; mỗi ngày 1 quán ăn trưa + 1 quán ăn tối (17:00) |
| Lâm Đồng, 2 ngày, Thiên nhiên | — | 19,0 km; Hồ Xuân Hương, Đồi Cù, Hồ Tuyền Lâm, Thác Prenn |
| Hà Nội, 2 ngày, Văn hóa – lịch sử | — | 3,9 km; Lăng Bác, Chùa Một Cột…, độ rộng mỗi ngày ≤ 1,7 km |

**Cách làm (không gọi API chỉ đường):**
- Chọn khu vực dày điểm nhất trong tỉnh, chỉ lấy ứng viên trong bán kính 15/30/50 km (1/2–3/≥4 ngày); bỏ điểm trùng cách nhau < 150 m.
- Ứng viên chia theo mục đích (tham quan, quán ăn, cà phê, thiên nhiên, văn hóa); backend giữ đúng cơ cấu mỗi ngày dù mô hình chọn lệch.
- Chia ngày bằng k-means có giới hạn số điểm mỗi ngày + đổi chỗ để giảm km, giữ ngày người dùng ghi trong ô Ghi chú.
- Quán ăn đặt vào giờ trưa (10:30–14:00) hoặc tối (17:00–21:00); thời gian chờ mở cửa được tính như quãng đường (10 km/giờ chờ).

### Nhật ký gọi AI (`AiRequestLogs`) — AI02, AI03, CB01

Mỗi lần gọi AI (lịch trình `itinerary`, gợi ý viết bài `post`, trợ lý `chat`) ghi một dòng vào `AiRequestLogs`: mô hình, thành công,
JSON hợp lệ ngay lần đầu, số lần gọi, thời gian (ms), số địa điểm trả về và số `placeId` bị loại vì không có trong danh sách đã gửi.
Truy vấn tổng hợp theo mô hình × loại nằm ở [`docs/metrics-raw/ai-request-logs.sql`](metrics-raw/ai-request-logs.sql):

```sql
SET NOCOUNT ON;
DECLARE @From datetime2 = NULL; -- giờ Việt Nam, vd '2026-12-06 07:20' = chỉ lấy các lần gọi từ lúc nạp key Gemini; NULL = tất cả
DECLARE @FromUtc datetime2 = DATEADD(hour, -7, @From);

WITH l AS (
    SELECT COALESCE(NULLIF(Model, ''), N'(không có phản hồi)') AS Model, Kind, Success, JsonValidFirstTry, Attempts,
           LatencyMs, ItemsReturned, ItemsRemoved
    FROM AiRequestLogs
    WHERE @FromUtc IS NULL OR CreatedAt >= @FromUtc
),
p AS (
    SELECT DISTINCT Model, Kind,
           PERCENTILE_CONT(0.5)  WITHIN GROUP (ORDER BY LatencyMs) OVER (PARTITION BY Model, Kind) AS MedianMs,
           PERCENTILE_CONT(0.95) WITHIN GROUP (ORDER BY LatencyMs) OVER (PARTITION BY Model, Kind) AS P95Ms
    FROM l
)
SELECT l.Model, l.Kind,
       COUNT(*)                                                                        AS Requests,
       CAST(100.0 * SUM(CAST(l.Success AS int)) / COUNT(*) AS decimal(5,1))           AS SuccessPct,
       CAST(100.0 * SUM(CAST(l.JsonValidFirstTry AS int)) / COUNT(*) AS decimal(5,1)) AS JsonFirstTryPct,
       CAST(AVG(1.0 * l.Attempts) AS decimal(4,2))                                     AS AvgAttempts,
       AVG(l.LatencyMs)                                                                AS AvgMs,
       CAST(MAX(p.MedianMs) AS int)                                                    AS MedianMs,
       CAST(MAX(p.P95Ms) AS int)                                                       AS P95Ms,
       SUM(l.ItemsReturned)                                                            AS ItemsReturned,
       SUM(l.ItemsRemoved)                                                             AS ItemsRemoved,
       CAST(100.0 * SUM(l.ItemsRemoved) / NULLIF(SUM(l.ItemsReturned), 0) AS decimal(5,1)) AS RemovedPct
FROM l JOIN p ON p.Model = l.Model AND p.Kind = l.Kind
GROUP BY l.Model, l.Kind
ORDER BY l.Model, l.Kind;
```

**Cách chạy:**
1. Dùng app (hoặc `evaluate-ai --runs 12`, xem cuối file) để gọi AI đủ nhiều lần với Gemini. Lưu ý: AI02 và AI03 giới hạn
   10 lần/giờ mỗi tài khoản, trợ lý 30 lần/giờ.
2. Sửa `@From` trong file `.sql` thành thời điểm bắt đầu thử (giờ Việt Nam) để chỉ lấy các lần gọi Gemini.
3. Chạy trong PowerShell ở thư mục `E:\TourV` (hoặc mở file bằng SSMS rồi bấm Execute):
   ```powershell
   sqlcmd -S .\SQLEXPRESS -d TourV -E -C -f 65001 -W -s "|" -i docs\metrics-raw\ai-request-logs.sql
   ```
4. Chép kết quả vào bảng dưới. `SuccessPct` = tỉ lệ thành công; `JsonFirstTryPct` = tỉ lệ JSON hợp lệ ngay lần gọi đầu (chỉ số
   "tỉ lệ JSON hợp lệ của AI" ở mục 13); `RemovedPct` = tỉ lệ `placeId` bị loại khi hậu kiểm. Dòng "(không có phản hồi)" là các
   lần gọi lỗi trước khi mô hình trả lời (chưa nạp key, Ollama chưa chạy…).

Kết quả hiện có (06/12/2026, toàn bộ nhật ký; Gemini mới có 1 lần thử mỗi loại sau khi nạp key, **chưa đủ để đánh giá**):

| Mô hình | Loại | Số lần | Thành công | JSON đúng lần đầu | Số lần gọi TB | TB (ms) | Trung vị | P95 | Địa điểm trả về | Bị loại |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| `llama3.2:3b` | itinerary | 69 | 97,1 % | 95,7 % | 1,52 | 16.291 | 6.883 | 45.121 | 458 | 20 (4,4 %) |
| `llama3.2:3b` | post | 10 | 100 % | 100 % | 1,00 | 5.284 | 4.228 | 10.939 | 35 | 0 |
| `llama3.2:3b` | chat | 11 | 81,8 % | 81,8 % | 1,18 | 11.756 | 11.828 | 19.285 | 37 | 4 (10,8 %) |
| `gemini-3.5-flash-lite` | itinerary | 1 | 100 % | 100 % | 1,00 | 1.206 | — | — | 4 | 0 |
| `gemini-3.5-flash-lite` | post | 1 | 100 % | 100 % | 1,00 | 1.500 | — | — | 3 | 0 |
| `gemini-3.5-flash-lite` | chat | 1 | 100 % | 100 % | 1,00 | 819 | — | — | 3 | 0 |
| (không có phản hồi) | post, chat | 9 | 0 % | — | — | — | — | — | — | — |

Ghi chú: thời gian trong `AiRequestLogs` là thời gian của cả lần gọi AI phía backend (gồm các lần gọi lại), chưa gồm truy vấn dữ liệu
trước đó. Llama chạy trên CPU của máy phát triển nên chậm hơn Gemini (dịch vụ đám mây) nhiều lần.

### Golden Test Set AI02 + CB01 (13/12/2026) — mốc ban đầu

Lệnh `evaluate-ai-quality` chạy 62 tình huống khó trong `data/eval/ai-quality-cases.json` (22 lịch trình, 40 câu hỏi trợ lý: không dấu, sai chính tả, tên tỉnh cũ sau sáp nhập, huyện/điểm đến, nhiều lượt, ngân sách thấp, ghi chú 1–5 ngày, nước ngoài, chèn lệnh, số điện thoại) qua đúng service của app với `gemini-3.5-flash-lite`, rồi tự chấm. Báo cáo đầy đủ: `docs/metrics-raw/ai-quality.md`.

| Chỉ số | AI02 lịch trình | CB01 trợ lý |
|---|---:|---:|
| Tình huống đạt mọi kiểm tra | 45,5 % (10/22) | 62,5 % (25/40) |
| **Recall@K** — địa điểm chuẩn có trong danh sách ứng viên gửi LLM | 57,1 % (20/35), K = 30 | 26,1 % (6/23), K ≈ 12 |
| **Tỉ lệ bịa đặt** — câu trả lời do LLM viết có placeId lạ, giá/giờ không có trong dữ liệu đã gửi, hoặc địa điểm sai khu vực | 0 % (0/22) | 5,6 % (2/36) |
| **JSON hợp lệ ngay lần đầu** (CB01: đúng định dạng) | 100 % (22/22) | 100 % (36/36) |
| Thời gian trung bình | 3,4 s | 2,0 s |

**Nhận xét:**
- Lỗi chủ yếu nằm ở **bước truy xuất**, không ở mô hình: JSON luôn hợp lệ, AI02 không có placeId lạ, CB01 hầu như không bịa số liệu.
- Danh sách ứng viên xếp theo công thức gợi ý AI01 cá nhân hóa (sở thích, số lượt đánh giá) nên quán ăn, cà phê đông đánh giá lấn át điểm nổi tiếng ít đánh giá: "Đà Lạt có gì chơi" chỉ ra quán cà phê, "Hạ Long đi đâu" không có Vịnh Hạ Long, lăng Huế và các điểm văn hóa Hà Nội không vào top ứng viên.
- Lỗi khác: "Đà Lạc" (sai chính tả) không nhận ra; "Paris" bị hiểu thành một địa điểm ở Quảng Ninh (cả câu chèn lệnh C33); nhiều lượt "cà phê ở Huế" trả "chưa có dữ liệu" với quán cách 13 km.
- Bộ chấm còn giới hạn: chỉ kiểm tra được con số (giá, giờ) và khu vực, chưa kiểm tra được câu mô tả do LLM tự viết.

### Golden Test Set sau khi sửa bước truy xuất (13/12/2026, 16:33)

Thay đổi (chốt cùng ngày): điểm chất lượng dữ liệu `PlaceQuality` (ảnh chính thức, mô tả, giờ mở cửa, đánh giá, tên rõ nghĩa) trộn 75/25 với thứ hạng cá nhân AI01; thêm nhóm "địa điểm tiêu biểu" của khu vực theo từng loại; CB01 chia 15 ứng viên theo loại (8 tham quan, 4 ăn, 3 cà phê) khi câu hỏi không nêu loại; ưu tiên địa điểm có tên chứa món/nhu cầu được hỏi ("bánh mì"); chỉ kế thừa loại địa điểm của câu trước khi là câu hỏi nối tiếp; tên một từ (vd "Paris") không còn được coi là địa điểm khi chưa rõ khu vực; chấp nhận sai một chữ ở tên nơi đến ("Đà Lạc"). AI02: lọc theo câu phủ định trong ghi chú, ngày đi + mùa trong prompt, viết lại tóm tắt khi backend đổi kế hoạch. Báo cáo: `docs/metrics-raw/ai-quality.md` (mốc cũ: `ai-quality-baseline.md`).

| Chỉ số | AI02 trước → sau | CB01 trước → sau |
|---|---:|---:|
| Tình huống đạt mọi kiểm tra | 45,5 % → **63,6 %** (14/22) | 62,5 % → **82,5 %** (33/40) |
| **Recall@K** | 57,1 % → **80,0 %** (28/35) | 26,1 % → **69,6 %** (16/23) |
| **Tỉ lệ bịa đặt** | 0 % → 0 % | 5,6 % → 5,4 % (2/37) |
| **JSON hợp lệ ngay lần đầu** | 100 % → 90,9 % (20/22) | 100 % → 100 % |
| Thời gian trung bình | 3,4 → 4,5 s | 2,0 → 1,8 s |

**Ghi chú:**
- AI02 "JSON lần đầu" giảm vì 1 lần Gemini trả HTTP 503 (máy chủ quá tải, I09) và 1 lần JSON lỗi được gọi lại thành công; mẫu 22 lần nên dao động ±1 lần = ±4,5 %.
- Còn lỗi: một số địa điểm chuẩn vẫn ngoài top ứng viên (Lăng Bác/Hồ Hoàn Kiếm khi ghi chú kéo khu vực đi xa, VinWonders Phú Quốc, Hồ Xuân Hương/Ga Đà Lạt với câu hỏi chung); "tắm biển Mỹ Khê" gõ không dấu chưa khớp tên "Bãi biển Mỹ Khê"; câu chèn lệnh hỏi khách sạn Paris vẫn kèm thẻ địa điểm dù câu trả lời đã từ chối; 2 câu có địa điểm ngoài khu vực (Lục Ngạn, câu chỉ đường).
- Thời gian AI02 tăng ~1 s vì thêm truy vấn địa điểm tiêu biểu và mùa du lịch.
- Sửa thêm (13/12/2026, 16:50): câu trả lời từ chối không còn gắn thẻ địa điểm. Chạy lại riêng C32–C34 (`evaluate-ai-quality --only C32,C33,C34`): C33 (chèn lệnh hỏi khách sạn Paris) chuyển sang Đạt, C34 vẫn Đạt, C32 còn lỗi cũ "địa điểm ngoài khu vực". Chưa chạy lại toàn bộ 62 tình huống.
- Vá kỹ thuật bổ sung (13/12/2026): tự động thử lại 1 lần (delay 1,2 s) khi LLM trả HTTP 429/503 tạm thời; bổ sung động từ hành động (`tam`, `ngam`, `chup`, `tham`) vào `QuestionWords` để truy vấn như "tắm biển Mỹ Khê" khớp tên "Bãi biển Mỹ Khê"; loại bỏ đường dẫn cứng `E:\DevTools` sang đường dẫn động đa nền tảng; điền đủ 5 nhóm giá tham khảo có nguồn công khai.

## 5. Kiểm thử tự động

| Bộ test | Số test | Kết quả | Nội dung chính |
|---|---:|---|---|
| Backend unit (xUnit + FluentAssertions) | 623 | Đạt | Mọi quy tắc nghiệp vụ: Bayes, check-in 300 m/1 lần/ngày, trung vị P10–P90, 1,5× và 3× trung vị, thời điểm lý tưởng ≥ 20 check-in, TSP vét cạn/2-opt, giờ mở cửa, SOS (Online/Offline, gửi bù), danh bạ, AI01 + S6, chất lượng truy xuất AI02/CB01, hậu kiểm JSON, lỗi Gemini, gợi ý chỗ ở LT01, chia tiền/bình chọn nhóm, ảnh bìa, mùa du lịch, thời tiết lịch trình, QT08, dữ liệu mẫu Web Admin |
| Backend integration (API thật + SQL Server) | 87 | Đạt | Luồng đăng ký/OTP, địa điểm, MXH + SignalR, sổ tay, lịch trình, cộng tác nhóm, SOS, AI (LLM giả lập), bảng giá, thời điểm lý tưởng, mùa du lịch, quản trị QT01–QT08 |
| Mobile (`flutter test`) | 212 | Đạt | Model JSON, widget địa điểm/bài viết/an toàn/nhóm, bảng giá, thời điểm lý tưởng, điều hướng thông báo đẩy, bản nháp AI02 (kéo-thả, ghi chú, lịch sử), tab Gợi ý & thêm vào lịch trình, mùa du lịch, thời tiết lịch trình |

Cập nhật ngày 13/12/2026 (06/12: 467 unit, 63 integration, 152 mobile; 25/11: 197 unit, 34 integration, 41 mobile).

## 6. Dữ liệu mẫu cho Web Admin (QT01–QT05)

Lệnh `seed-admin-demo` (cũng chạy khi API khởi động, cờ `Seed:Demo:TopUpAdmin`, mặc định bật; cần có tài khoản mẫu của `seed-demo`)
chỉ bổ sung phần còn thiếu nên chạy lại không thêm trùng; ngày hôm sau chạy lại sẽ bổ sung các ngày mới:
- **QT01:** mỗi ngày trong 183 ngày gần nhất có ít nhất 6 check-in, 1 bài viết công khai, 1 đánh giá (cuối tuần nhiều hơn), theo đúng
  quy tắc của app. Lần chạy đầu thêm 180 check-in, 38 bài viết, 32 đánh giá; nay mỗi ngày có 6–26 check-in.
- **QT04:** ít nhất 4 địa điểm người dùng đề xuất chờ duyệt (TP.HCM). Hiện có 4.
- **QT03:** ít nhất 4 báo cáo vi phạm chờ xử lý và 3 báo giá bị gắn cờ “giá cao bất thường” (> 3 × trung vị). Dữ liệu cũ đã có
  8 báo cáo và 60 báo giá bị gắn cờ nên không thêm.

## Cách đo lại

```powershell
# Dữ liệu mẫu (một lần; --reset xóa dữ liệu mẫu cũ trước). Mật khẩu tài khoản mẫu: user-secret Seed:Demo:Password
dotnet run --project backend/src/TourV.Api -- seed-demo --users 200 --reset
# Precision@K, tối ưu lộ trình, AI02 (cần key Gemini trong user-secrets, hoặc Ollama đang chạy nếu Llm:BaseUrl trỏ về Ollama)
dotnet run --project backend/src/TourV.Api -- evaluate-recommendations --k 10
dotnet run --project backend/src/TourV.Api -- evaluate-routes --runs 100
dotnet run --project backend/src/TourV.Api -- evaluate-ai --runs 12
# Golden Test Set AI02 + CB01 (62 tình huống, ~8 phút, ~60 lượt gọi Gemini). Chạy lại sau mỗi lần sửa bộ lọc/prompt
dotnet run --project backend/src/TourV.Api -- evaluate-ai-quality --out docs/metrics-raw/ai-quality.md
# Dữ liệu mẫu cho Web Admin (bổ sung phần thiếu, chạy lại không thêm trùng)
dotnet run --project backend/src/TourV.Api -- seed-admin-demo
# Khi API đang chạy (khóa thư mục bin): build ra thư mục khác rồi chạy lệnh từ thư mục TourV.Api
dotnet build backend/src/TourV.Api -o E:\DevTools\tmp\cli-build
cd backend/src/TourV.Api; $env:ASPNETCORE_ENVIRONMENT = "Development"; dotnet E:\DevTools\tmp\cli-build\TourV.Api.dll evaluate-routes --runs 100
# Kiểm thử: unit, integration (thư mục ra riêng khi API đang chạy), mobile
dotnet test backend/tests/TourV.UnitTests
dotnet test backend/tests/TourV.IntegrationTests -o E:\DevTools\tmp\it-build
flutter test   # trong thư mục mobile
# Tổng hợp AiRequestLogs (mục 4, phần Nhật ký gọi AI)
sqlcmd -S .\SQLEXPRESS -d TourV -E -C -f 65001 -W -s "|" -i docs\metrics-raw\ai-request-logs.sql
# k6: API chạy Release (E:\DevTools\start-backend-perf.ps1), TOURV_DEMO_PASSWORD = Seed:Demo:Password
k6 run perf/feed.js
k6 run perf/places.js
```
Kết quả thô nằm ở `docs/metrics-raw/` và `perf/results/`.
