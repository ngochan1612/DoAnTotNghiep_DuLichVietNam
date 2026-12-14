# Quy chuẩn giao diện TourV — bản đề xuất chờ duyệt

Áp dụng cho cả app di động (Flutter) và web quản trị (ASP.NET Core MVC + Bootstrap 5).
Trạng thái: **ĐỀ XUẤT, CHƯA ÁP DỤNG.** Màu đã chốt (giữ xanh lá); font, khoảng cách, bo góc, đổ bóng còn chờ duyệt.

## 0. Ý tưởng chủ đạo: "Xanh lá thiên nhiên" (giữ màu hiện tại)

**Chốt 12/12/2026:** giữ màu xanh lá hiện tại của app (`#2E7D32`), không đổi sang bảng màu "Giấy dó & Ngọc Hạ Long" đề xuất trước đó.

Nguyên tắc:
- Một màu xanh lá duy nhất làm điểm nhấn, trên nền sáng ngả xanh rất nhẹ.
- Không gradient, không dùng tím hoặc xanh dương neon.
- Ảnh địa điểm là nhân vật chính, giao diện lùi về sau.

---

## 1. Bảng màu

### 1.1. Ba màu chính

| Vai trò | Tên | Mã | Dùng cho |
|---|---|---|---|
| Nền chủ đạo | Nền lá non | `#F9FBF8` | Nền màn hình, nền trang admin (`TourVColors.background` hiện tại) |
| Bề mặt thẻ | Trắng | `#FFFFFF` | Thẻ bài viết, thẻ địa điểm, bottom sheet, bảng admin |
| Màu nhấn | Xanh lá TourV | `#2E7D32` | Nút chính, tab đang chọn, liên kết, ghim bản đồ, biểu tượng đang bật (`TourVColors.primary` hiện tại) |

**Quy tắc dùng màu nhấn:**
- Mỗi màn hình chỉ có **một** vùng dùng màu nhấn đậm, thường là nút hành động chính.
- Các chỗ khác chỉ dùng màu nhấn nhạt `#F1F8E9` (`TourVColors.field` hiện tại) để tô nền chip, ô nhập, thẻ đang chọn.
- Chữ đậm trên nền nhạt dùng xanh đậm `#1B5E20` (`TourVColors.darkAccent`).
- Màu `mint` `#66BB6A` hiện có chỉ dùng cho biểu đồ, không dùng cho chữ hay nút (tương phản thấp).

### 1.2. Màu phụ trợ

Đây không phải màu thương hiệu, chỉ dùng cho chữ và trạng thái.

| Vai trò | Mã | Ghi chú |
|---|---|---|
| Chữ chính (mực) | `#1E2A26` | Không dùng đen tuyệt đối |
| Chữ phụ | `#5C6B66` | Ngày giờ, địa chỉ, chú thích |
| Đường kẻ / viền | `#E3EBE1` | Viền thẻ, đường chia |
| Nguy hiểm / SOS | `#B3261E` | **Chỉ** dùng cho SOS, xóa, mùa thiên tai. Không dùng làm màu trang trí |
| Cảnh báo | `#B45309` | Giá cao bất thường, thời tiết xấu |
| Thành công | dùng màu nhấn `#2E7D32` | Không thêm màu xanh lá thứ hai |

**Chế độ tối** (làm sau, không bắt buộc):
- nền `#121712`;
- thẻ `#1C231C`;
- màu nhấn sáng hơn: `#81C784`.

### 1.3. Độ tương phản (WCAG 2.1)

| Cặp màu | Tỉ lệ | Đạt |
|---|---|---|
| Chữ `#1E2A26` trên nền `#F9FBF8` | ≈ 14 : 1 | AAA |
| Chữ trắng trên nút `#2E7D32` | ≈ 5,1 : 1 | AA |
| Chữ màu nhấn `#2E7D32` trên nền `#F9FBF8` | ≈ 4,9 : 1 | AA (chữ thường) |
| Chữ phụ `#5C6B66` trên thẻ `#FFFFFF` | ≈ 5,7 : 1 | AA |

---

## 2. Cặp font chữ

| Vai trò | Font | Lý do |
|---|---|---|
| **Tiêu đề** | **Bricolage Grotesque** (đậm 600–800) | Nét có cá tính (chữ hơi co giãn, góc mềm), khác hẳn Roboto/Inter mặc định; có bảng chữ tiếng Việt đầy đủ dấu |
| **Nội dung** | **Be Vietnam Pro** (400 / 500 / 600) | Thiết kế cho tiếng Việt: dấu không chồng dòng, đọc rõ ở cỡ 14–16 trên điện thoại |

- Cả hai thuộc Google Fonts, giấy phép SIL OFL: dùng miễn phí, kể cả đóng gói.
- **Đóng gói font trong app** (thư mục `assets/fonts`), không tải lúc chạy, để màn hình SOS Offline vẫn hiển thị đúng khi mất mạng.
- Web admin cũng tự host font, không gọi Google Fonts CDN.

### Thang cỡ chữ (mobile, đơn vị logical px)

| Kiểu | Font | Cỡ / chiều cao dòng | Đậm |
|---|---|---|---|
| Display (tên địa điểm ở trang chi tiết) | Bricolage | 28 / 34 | 700 |
| Tiêu đề màn hình | Bricolage | 22 / 28 | 700 |
| Tiêu đề thẻ, mục | Bricolage | 18 / 24 | 600 |
| Nội dung | Be Vietnam Pro | 15 / 22 | 400 |
| Nội dung nhấn, nút | Be Vietnam Pro | 15 / 20 | 600 |
| Chú thích, ngày giờ | Be Vietnam Pro | 13 / 18 | 400 |
| Nhãn nhỏ (chip, badge) | Be Vietnam Pro | 12 / 16 | 600 |

Web admin dùng cùng thang, cộng thêm 1–2 px cho màn hình lớn.

---

## 3. Khoảng cách

Hệ lưới cơ sở **4 px**. Chỉ dùng các bậc sau, không dùng số lẻ như 10 hay 14.

| Token | Giá trị | Dùng cho |
|---|---|---|
| `space-1` | 4 | Khoảng giữa biểu tượng và chữ |
| `space-2` | 8 | Giữa các chip; trong nút nhỏ |
| `space-3` | 12 | Đệm trong chip, ô nhỏ |
| `space-4` | 16 | **Lề màn hình**, đệm trong thẻ |
| `space-5` | 24 | Giữa các khối nội dung |
| `space-6` | 32 | Giữa các phần lớn của trang |
| `space-7` | 48 | Đầu/cuối trang, khoảng trống lớn |

- Vùng chạm tối thiểu **48 × 48** (nút SOS lớn hơn nhiều).
- Ảnh trong thẻ bài viết tràn hết chiều ngang thẻ, không có đệm hai bên.

## 4. Bo góc

| Token | Giá trị | Dùng cho |
|---|---|---|
| `radius-s` | 8 | Chip, badge, ảnh nhỏ 48–56 px, ô thời tiết |
| `radius-m` | 12 | Nút, ô nhập, thẻ nhỏ trong danh sách |
| `radius-l` | 20 | Thẻ bài viết, thẻ địa điểm, ảnh bìa |
| `radius-xl` | 28 | Mép trên của bottom sheet, hộp thoại |
| `radius-full` | 999 | Avatar, nút tròn (SOS, vị trí của tôi), thanh tìm kiếm |

Quy tắc lồng nhau: bo góc phần tử bên trong = bo góc phần tử ngoài − đệm (thẻ 20, đệm 8 → ảnh bên trong 12).

## 5. Độ đổ bóng

Bóng ngả **màu mực ấm** (`#1E2A26`), không dùng đen xám mặc định. Chỉ có 3 mức.

| Token | Thông số (y / blur / độ đục) | Dùng cho |
|---|---|---|
| `shadow-1` | 0 1 2, 6 % + viền 1 px `#E3EBE1` | Thẻ trong danh sách, ô nhập |
| `shadow-2` | 0 4 12, 8 % | Thẻ nổi trên bản đồ, nút nổi "Đề xuất địa điểm" |
| `shadow-3` | 0 12 32, 12 % | Bottom sheet, hộp thoại, menu ⋯ |

- Không đổ bóng cho chữ.
- Không dùng bóng màu.
- Khi bấm vào thẻ: hạ từ `shadow-2` xuống `shadow-1`, không phóng to.

---

## 6. Áp dụng thử (mô tả, chưa dựng)

- **Bảng tin:**
  - nền `#F9FBF8`; thẻ bài viết màu trắng, bo 20, `shadow-1`;
  - tên người đăng in Be Vietnam Pro 600;
  - tên địa điểm in Bricolage 18, có biểu tượng ghim màu nhấn.
- **Chi tiết địa điểm:**
  - ảnh bìa tràn màn hình, bo 20 ở mép dưới;
  - tên địa điểm Bricolage 28;
  - một nút chính "Check-in" màu nhấn; các nút khác viền mảnh.
- **Bản đồ:**
  - ghim và cụm địa điểm màu nhấn;
  - cụm có viền trắng dày 2 px để nổi trên nền OSM.
- **Tab An toàn:**
  - nút SOS tròn màu đỏ `#B3261E`, là chỗ duy nhất có mảng đỏ lớn;
  - thẻ chế độ Online / Offline dùng màu nhấn nhạt hoặc xám, không dùng đỏ.
- **Web admin (Bootstrap 5):**
  - ghi đè biến: `--bs-body-bg: #F9FBF8`, `--bs-primary: #2E7D32`, `--bs-border-radius: 12px`, `--bs-card-bg: #FFFFFF`;
  - thanh bên trái màu xanh đậm `#1B5E20`, chữ trắng.

## 7. Cách triển khai sau khi duyệt

1. Mobile:
   - giữ màu trong `TourVColors`, chỉ thêm màu chữ/viền; cập nhật `TourVTheme` trong `mobile/lib/core/theme/app_theme.dart`;
   - thêm `TourVSpacing`, `TourVRadius`, `TourVShadows`;
   - khai báo 2 font trong `pubspec.yaml`.
2. Thay dần các số cứng (`EdgeInsets.all(10)`, `BorderRadius.circular(16)`…) trong widget bằng token.
3. Web admin: một file `tourv-theme.css` ghi đè biến Bootstrap.
4. Chụp màn hình trước/sau để đưa vào báo cáo (chương 4).

---

### Cần chủ đồ án quyết định

- [x] Màu: **giữ xanh lá hiện tại** (nền `#F9FBF8` · thẻ `#FFFFFF` · nhấn `#2E7D32`) — chốt 12/12/2026.
- [ ] Duyệt cặp font Bricolage Grotesque + Be Vietnam Pro?
- [ ] Hệ khoảng cách 4 px, bo góc 8/12/20/28 và 3 mức bóng có ổn không?
- [ ] Có làm chế độ tối không?
