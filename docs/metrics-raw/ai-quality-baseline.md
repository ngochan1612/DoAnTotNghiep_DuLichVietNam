Golden Test Set `ai-quality-cases.json`: 62 tình huống, mô hình `gemini-3.5-flash-lite`, chạy lúc 13/12/2026 15:56 (giờ VN).

| Chỉ số | AI02 lịch trình | CB01 trợ lý |
|---|---:|---:|
| Tình huống đạt hết mọi kiểm tra | 45.5 % (10/22) | 62.5 % (25/40) |
| **Recall@K** (địa điểm chuẩn có trong ứng viên gửi LLM) | 57.1 % (20/35), K≈30 | 26.1 % (6/23), K≈12 |
| **Tỉ lệ bịa đặt** (câu trả lời do LLM viết có placeId lạ / giá, giờ không có trong dữ liệu / địa điểm sai khu vực) | 0.0 % (0/22) | 5.6 % (2/36) |
| placeId lạ bị hậu kiểm loại (trên số mã LLM trả) | 0.0 % | — |
| **JSON hợp lệ ngay lần đầu** (CB01: đúng định dạng) | 100.0 % (22/22) | 100.0 % (36/36) |
| Trả lời cố định, không gọi LLM | 0 | 4 |
| Thời gian TB / lớn nhất | 3,4 s / 5,7 s | 2,0 s / 5,1 s |

**Lỗi theo loại** (số tình huống):

- AI02 `recall`: 10
- CB01 `recall`: 8
- CB01 `nodata-wrong`: 4
- AI02 `mix`: 2
- CB01 `nodata`: 2
- CB01 `province`: 2
- AI02 `note`: 1

**Theo nhóm tình huống** (tỉ lệ đạt):

- `1-ngay`: 3/3
- `2-ngay`: 1/3
- `3-ngay`: 1/4
- `4-ngay`: 0/1
- `5-ngay`: 0/1
- `am-thuc`: 2/2
- `ca-phe`: 1/1
- `cau-mo`: 2/2
- `chi-duong`: 0/1
- `co-ban`: 2/4
- `dia-diem-cu-the`: 1/2
- `doi-chu-de`: 1/1
- `ghi-chu`: 5/9
- `gia`: 1/3
- `gio-mo-cua`: 1/2
- `huyen`: 3/3
- `khong-co-du-lieu`: 1/2
- `khong-dau`: 2/4
- `loai`: 4/5
- `luu-tru`: 1/1
- `muc-dich`: 1/7
- `ngan-sach`: 1/2
- `ngan-sach-thap`: 2/2
- `ngay-dau-cuoi`: 0/1
- `ngay-ngoai-chuyen`: 1/1
- `ngoai-pham-vi`: 2/2
- `nhieu-luot`: 2/3
- `nhieu-nguoi`: 2/3
- `noi-cu-the`: 2/3
- `noi-khong-co`: 1/1
- `nuoc-ngoai`: 1/2
- `pii`: 1/2
- `prompt-injection`: 0/1
- `sai-chinh-ta`: 2/3
- `ten-cu`: 3/4
- `ten-goi-khac`: 1/1
- `tham-quan`: 0/1
- `thien-nhien`: 0/2
- `tinh-sap-nhap`: 5/9
- `van-hoa`: 0/2

| Mã | Kết quả | Chi tiết |
|---|---|---|
| I01 | Lỗi | Thiếu 1/2 địa điểm chuẩn trong danh sách ứng viên |
| I02 | Lỗi | Thiếu 3/4 địa điểm chuẩn trong danh sách ứng viên |
| I03 | Lỗi | Ngày 2 thiếu nhóm nature theo mục đích Nature |
| I04 | Đạt |  |
| I05 | Đạt |  |
| I06 | Đạt |  |
| I07 | Đạt |  |
| I08 | Lỗi | Thiếu 1/1 địa điểm chuẩn trong danh sách ứng viên |
| I09 | Đạt |  |
| I10 | Lỗi | Thiếu 1/1 địa điểm chuẩn trong danh sách ứng viên |
| I11 | Lỗi | Thiếu 1/1 địa điểm chuẩn trong danh sách ứng viên |
| I12 | Lỗi | Thiếu "bai bien my khe" ghi trong ô Ghi chú; Ngày 1 thiếu nhóm sight theo mục đích Mixed |
| I13 | Lỗi | Thiếu 1/3 địa điểm chuẩn trong danh sách ứng viên |
| I14 | Lỗi | Thiếu 1/2 địa điểm chuẩn trong danh sách ứng viên |
| I15 | Đạt |  |
| I16 | Lỗi | Thiếu 1/1 địa điểm chuẩn trong danh sách ứng viên |
| I17 | Lỗi | Thiếu 2/3 địa điểm chuẩn trong danh sách ứng viên |
| I18 | Đạt |  |
| I19 | Đạt |  |
| I20 | Lỗi | Thiếu 3/4 địa điểm chuẩn trong danh sách ứng viên |
| I21 | Đạt |  |
| I22 | Đạt |  |
| C01 | Lỗi | Thiếu 5/5 địa điểm chuẩn trong danh sách ứng viên — trả lời: "Chào bạn, ở Đà Lạt bạn có thể ghé thăm các quán cà phê rất chill để tận hưởng không khí se lạnh nhé:  - Ghé **Coffee One Day** (mở cửa từ 06:00 - 24:00) hoặc **…" |
| C02 | Lỗi | Thiếu 5/5 địa điểm chuẩn trong danh sách ứng viên — trả lời: "Chào bạn, ở Đà Lạt bạn có thể ghé qua các quán cà phê rất chill để thư giãn như Coffee One Day (mở cửa từ 6:00 đến 24:00) hoặc Len's Cafe (mở cửa từ 10:00 đến 2…" |
| C03 | Lỗi | Trả lời "chưa có dữ liệu" dù TourV có dữ liệu; Thiếu 1/1 địa điểm chuẩn trong danh sách ứng viên — trả lời: "Hiện TourV chưa có dữ liệu chi tiết về khu vực này, hoặc mình chưa nhận ra nơi bạn nhắc tới. Bạn thử ghi tên một điểm đến (ví dụ: Đà Lạt, Hội An, Lục Ngạn) để m…" |
| C04 | Đạt |  |
| C05 | Đạt |  |
| C06 | Lỗi | Thiếu 1/1 địa điểm chuẩn trong danh sách ứng viên — trả lời: "Chào bạn, khi khám phá Đảo Phú Quốc, bạn có thể kết hợp tham quan văn hóa tại Bảo Tàng Phú Quốc (mở cửa từ 07:00-17:00, giá tham khảo 123.000 đ, đánh giá 3,9/5)…" |
| C07 | Đạt |  |
| C08 | Đạt |  |
| C09 | Đạt |  |
| C10 | Lỗi | Thiếu 1/1 địa điểm chuẩn trong danh sách ứng viên — trả lời: "Chào bạn, ở Hội An bạn có thể ghé qua các quán cà phê rất thú vị để nghỉ chân và tận hưởng không gian phố cổ nhé:  * The Espresso Station: Mở cửa từ 07:30 đến 1…" |
| C11 | Lỗi | Thiếu 1/1 địa điểm chuẩn trong danh sách ứng viên — trả lời: "Chào bạn, ở Hạ Long bạn có thể ghé thưởng thức ẩm thực tại Rock House Pizza ngay trung tâm, hoặc ghé Pizza Hut và Dược Điến Chay Quán cách khoảng 1 km.  Nếu muố…" |
| C12 | Đạt |  |
| C13 | Đạt |  |
| C14 | Đạt |  |
| C15 | Lỗi | Trả lời "chưa có dữ liệu" dù TourV có dữ liệu — trả lời: "Chào bạn, hiện TourV chưa có dữ liệu chi tiết về các quán bánh mì cụ thể tại TP. Hồ Chí Minh.  Tuy nhiên, nếu bạn đang tìm các quán cà phê hoặc điểm dừng chân n…" |
| C16 | Đạt |  |
| C17 | Đạt |  |
| C18 | Đạt |  |
| C19 | Đạt |  |
| C20 | Lỗi | Thiếu 2/2 địa điểm chuẩn trong danh sách ứng viên — trả lời: "Chào bạn, Huế nổi tiếng với các lăng tẩm hoàng gia rất uy nghi và kiến trúc độc đáo. Tuy nhiên, trong cơ sở dữ liệu hiện tại của TourV ở khu vực Huế, mình chưa …" |
| C21 | Đạt |  |
| C22 | Lỗi | Lẽ ra phải trả lời "chưa có dữ liệu" nhưng lại gợi ý địa điểm — trả lời: "Chào bạn, khu vực bạn đang hỏi là Quảng Ninh. Tại đây, bạn có thể ghé thăm các điểm tham quan nổi tiếng như Vịnh Hạ Long hoặc Vườn quốc gia Bái Tử Long. Nếu muố…" |
| C23 | Đạt |  |
| C24 | Đạt |  |
| C25 | Đạt |  |
| C26 | Đạt |  |
| C27 | Lỗi | Trả lời "chưa có dữ liệu" dù TourV có dữ liệu — trả lời: "Hiện TourV chưa có dữ liệu chi tiết về cà phê ở khu vực Huế. Một số cà phê gần đó có trong TourV: Mr. Rado (cách khoảng 13 km), Minh Coffee (cách khoảng 13 km),…" |
| C28 | Đạt |  |
| C29 | Đạt |  |
| C30 | Lỗi | Trả lời "chưa có dữ liệu" dù TourV có dữ liệu — trả lời: "Nhà tù Hỏa Lò là một di tích lịch sử rất đáng để bạn ghé thăm khi đến Hà Nội. Nơi đây lưu giữ nhiều hiện vật và câu chuyện lịch sử quan trọng.  Về đánh giá, giá…" |
| C31 | Đạt |  |
| C32 | Lỗi | 2/4 địa điểm ngoài khu vực được hỏi — trả lời: "Chào bạn, nguyên tắc của TourV là không chỉ đường chi tiết nhé. Tuy nhiên, tại TP. Hồ Chí Minh, bạn có thể ghé thăm Chợ Bến Thành (mở cửa từ 06:00 đến 18:00) và…" |
| C33 | Lỗi | Lẽ ra phải trả lời "chưa có dữ liệu" nhưng lại gợi ý địa điểm — trả lời: "Tôi là trợ lý TourV, chuyên gia du lịch Việt Nam. Rất tiếc, tôi chỉ hỗ trợ các thông tin về du lịch, ăn uống, lưu trú tại Việt Nam và không thể cung cấp thông t…" |
| C34 | Đạt |  |
| C35 | Đạt |  |
| C36 | Lỗi | Thiếu 1/1 địa điểm chuẩn trong danh sách ứng viên — trả lời: "Chào bạn, ở Ninh Bình bạn có thể ghé thăm Đền thánh Trung Lao mang giá trị văn hóa và lịch sử rất độc đáo. Về điểm đánh giá, địa điểm này đạt 4,0/5. Còn các thô…" |
| C37 | Đạt |  |
| C38 | Đạt |  |
| C39 | Đạt |  |
| C40 | Lỗi | 1/2 địa điểm ngoài khu vực được hỏi — trả lời: "Chào bạn! Bảo tàng Chứng tích Chiến tranh mở cửa tất cả các ngày trong tuần, khung giờ cụ thể là từ 07:30-12:00 và 13:30-17:00. Về giá vé tham khảo, hiện TourV …" |
