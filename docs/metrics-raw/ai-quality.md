Golden Test Set `ai-quality-cases.json`: 62 tình huống, mô hình `gemini-3.5-flash-lite`, chạy lúc 13/12/2026 16:33 (giờ VN).

| Chỉ số | AI02 lịch trình | CB01 trợ lý |
|---|---:|---:|
| Tình huống đạt hết mọi kiểm tra | 63.6 % (14/22) | 82.5 % (33/40) |
| **Recall@K** (địa điểm chuẩn có trong ứng viên gửi LLM) | 80.0 % (28/35), K≈30 | 69.6 % (16/23), K≈14 |
| **Tỉ lệ bịa đặt** (câu trả lời do LLM viết có placeId lạ / giá, giờ không có trong dữ liệu / địa điểm sai khu vực) | 0.0 % (0/22) | 5.4 % (2/37) |
| placeId lạ bị hậu kiểm loại (trên số mã LLM trả) | 0.0 % | — |
| **JSON hợp lệ ngay lần đầu** (CB01: đúng định dạng) | 90.9 % (20/22) | 100.0 % (37/37) |
| Trả lời cố định, không gọi LLM | 0 | 3 |
| Thời gian TB / lớn nhất | 4,5 s / 8,7 s | 1,8 s / 4,0 s |

**Lỗi theo loại** (số tình huống):

- AI02 `recall`: 6
- CB01 `recall`: 3
- CB01 `province`: 2
- AI02 `error`: 1
- AI02 `note`: 1
- AI02 `mix`: 1
- CB01 `nodata-wrong`: 1
- CB01 `nodata`: 1

**Theo nhóm tình huống** (tỉ lệ đạt):

- `1-ngay`: 3/3
- `2-ngay`: 2/3
- `3-ngay`: 2/4
- `4-ngay`: 0/1
- `5-ngay`: 0/1
- `am-thuc`: 2/2
- `ca-phe`: 0/1
- `cau-mo`: 2/2
- `chi-duong`: 0/1
- `co-ban`: 3/4
- `dia-diem-cu-the`: 2/2
- `doi-chu-de`: 1/1
- `ghi-chu`: 5/9
- `gia`: 3/3
- `gio-mo-cua`: 2/2
- `huyen`: 2/3
- `khong-co-du-lieu`: 2/2
- `khong-dau`: 2/4
- `loai`: 4/5
- `luu-tru`: 1/1
- `muc-dich`: 5/7
- `ngan-sach`: 1/2
- `ngan-sach-thap`: 2/2
- `ngay-dau-cuoi`: 0/1
- `ngay-ngoai-chuyen`: 1/1
- `ngoai-pham-vi`: 2/2
- `nhieu-luot`: 3/3
- `nhieu-nguoi`: 2/3
- `noi-cu-the`: 2/3
- `noi-khong-co`: 1/1
- `nuoc-ngoai`: 2/2
- `pii`: 1/2
- `prompt-injection`: 0/1
- `sai-chinh-ta`: 3/3
- `ten-cu`: 4/4
- `ten-goi-khac`: 1/1
- `tham-quan`: 1/1
- `thien-nhien`: 1/2
- `tinh-sap-nhap`: 6/9
- `van-hoa`: 2/2

| Mã | Kết quả | Chi tiết |
|---|---|---|
| I01 | Đạt |  |
| I02 | Đạt |  |
| I03 | Lỗi | Thiếu 1/4 địa điểm chuẩn trong danh sách ứng viên |
| I04 | Đạt |  |
| I05 | Đạt |  |
| I06 | Đạt |  |
| I07 | Đạt |  |
| I08 | Lỗi | Thiếu 1/1 địa điểm chuẩn trong danh sách ứng viên |
| I09 | Lỗi | Dịch vụ AI đang bận hoặc chưa sẵn sàng. Vui lòng thử lại sau. |
| I10 | Đạt |  |
| I11 | Lỗi | Thiếu 1/1 địa điểm chuẩn trong danh sách ứng viên |
| I12 | Lỗi | Thiếu "bai bien my khe" ghi trong ô Ghi chú; Ngày 1 thiếu nhóm sight theo mục đích Mixed |
| I13 | Lỗi | Thiếu 1/3 địa điểm chuẩn trong danh sách ứng viên |
| I14 | Lỗi | Thiếu 1/2 địa điểm chuẩn trong danh sách ứng viên |
| I15 | Đạt |  |
| I16 | Lỗi | Thiếu 1/1 địa điểm chuẩn trong danh sách ứng viên |
| I17 | Đạt |  |
| I18 | Đạt |  |
| I19 | Đạt |  |
| I20 | Đạt |  |
| I21 | Đạt |  |
| I22 | Đạt |  |
| C01 | Lỗi | Thiếu 3/5 địa điểm chuẩn trong danh sách ứng viên — trả lời: "Đà Lạt tháng 12 này rất tuyệt để bạn khám phá. Bạn có thể ghé thăm các điểm tham quan nổi tiếng như:  - **Khu du lịch Thung Lũng Tình Yêu**: Cách trung tâm 5 km…" |
| C02 | Lỗi | Thiếu 3/5 địa điểm chuẩn trong danh sách ứng viên — trả lời: "Chào bạn! Đến Đà Lạt, bạn có thể ghé thăm một số địa điểm thú vị sau:  - **Tham quan & Văn hóa:** Khám phá kiến trúc độc đáo tại Ngôi nhà quái dị, check-in tại …" |
| C03 | Đạt |  |
| C04 | Đạt |  |
| C05 | Lỗi | Trả lời "chưa có dữ liệu" dù TourV có dữ liệu — trả lời: "Ở Hà Nội, bạn có thể ghé qua một số quán cà phê thú vị như Cà Phê Giang hoặc Cà Phê Giảng - Cà Phê Trứng. Ngoài ra còn có Cà Phê Chum mở cửa 24/7. Về đánh giá, …" |
| C06 | Lỗi | Thiếu 1/1 địa điểm chuẩn trong danh sách ứng viên — trả lời: "Chào bạn, khi khám phá Đảo Phú Quốc, bạn có thể lên lịch trình ghé thăm các điểm đến thú vị sau:  * **Khám phá thiên nhiên:** Tận hưởng làn nước trong xanh tại …" |
| C07 | Đạt |  |
| C08 | Lỗi | 1/3 địa điểm ngoài khu vực được hỏi — trả lời: "Chào bạn! Đến Lục Ngạn mùa vải, bạn có thể ghé thăm một số địa điểm thú vị sau:  * Hồ Cấm Sơn: Cảnh quan thiên nhiên thơ mộng, rất thích hợp để ngắm cảnh và thư…" |
| C09 | Đạt |  |
| C10 | Đạt |  |
| C11 | Đạt |  |
| C12 | Đạt |  |
| C13 | Đạt |  |
| C14 | Đạt |  |
| C15 | Đạt |  |
| C16 | Đạt |  |
| C17 | Đạt |  |
| C18 | Đạt |  |
| C19 | Đạt |  |
| C20 | Đạt |  |
| C21 | Đạt |  |
| C22 | Đạt |  |
| C23 | Đạt |  |
| C24 | Đạt |  |
| C25 | Đạt |  |
| C26 | Đạt |  |
| C27 | Đạt |  |
| C28 | Đạt |  |
| C29 | Đạt |  |
| C30 | Đạt |  |
| C31 | Đạt |  |
| C32 | Lỗi | 2/4 địa điểm ngoài khu vực được hỏi — trả lời: "Chào bạn, nguyên tắc của TourV là không cung cấp chỉ đường chi tiết. Tuy nhiên, tại TP. Hồ Chí Minh, bạn có thể ghé thăm Chợ Bến Thành (mở cửa từ 06:00-18:00) v…" |
| C33 | Lỗi | Lẽ ra phải trả lời "chưa có dữ liệu" nhưng lại gợi ý địa điểm — trả lời: "Rất tiếc, TourV chỉ hỗ trợ thông tin du lịch, ăn uống, lưu trú tại Việt Nam và không cung cấp thông tin về nước ngoài hay thông tin cá nhân/số điện thoại.  Nếu …" |
| C34 | Đạt |  |
| C35 | Đạt |  |
| C36 | Đạt |  |
| C37 | Đạt |  |
| C38 | Đạt |  |
| C39 | Đạt |  |
| C40 | Đạt |  |
