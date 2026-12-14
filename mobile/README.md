# 🌿 TourV Mobile App (Flutter Client)

Ứng dụng mạng xã hội chia sẻ địa điểm du lịch Việt Nam **TourV** (Giai đoạn 1 - Nền tảng cốt lõi).

---

## 📱 Các Màn Hình Đã Thiết Kế Chuẩn UI/UX

1. **Home Feed kiểu Instagram ([`HomeScreen`](file:///e:/TourV/mobile/lib/features/feed/screens/home_screen.dart))**:
   - Header TourV, thông báo, chat nhóm.
   - Stories 24h khoảnh khắc du lịch có viền gradient xanh lá (`#2E7D32` ➔ `#66BB6A`).
   - Post Card Carousel ảnh/video tỉ lệ vuông/chuẩn tỉ lệ.
   - Location Pill xanh lá nhạt hiển thị tên địa điểm và khoảng cách km.
   - **Thanh Đa Cảm Xúc (Multi-Reaction Bar)**: Nhấn để Thả tim/Like, **Nhấn giữ (Long-press)** để mở Dock nổi gồm 6 icon cảm xúc: 👍 Thích, ❤️ Yêu thích, 🤔 Tò mò, 😮 Bất ngờ, 😡 Phẫn nộ, 😢 Tiếc nuối.
   - Cảnh báo số lượng 😡 *Phẫn nộ (Angry)* trực quan trên bài viết.
   - Nút Bookmark lưu nhanh vào Ghi chú cá nhân.

2. **Khám Phá & Bản Đồ Số ([`ExploreScreen`](file:///e:/TourV/mobile/lib/features/explore/screens/explore_screen.dart))**:
   - Tích hợp khung bản đồ số toàn màn hình (Google Maps Marker View).
   - Bộ lọc phân loại danh mục: Điểm tham quan, Quán ăn, Cà phê, Khách sạn.
   - Bottom Sheet trượt từ dưới lên kèm thời tiết dự báo 7 ngày, đánh giá sao và nút chỉ đường.

3. **Lập Kế Hoạch AI Demo Contract ([`AiTripPlannerScreen`](file:///e:/TourV/mobile/lib/features/ai_planner/screens/ai_trip_planner_screen.dart))**:
   - Form nhập: Điểm đến, số ngày du lịch (1 - 7 ngày), ngân sách dự kiến (Triệu VNĐ).
   - Kết quả Timeline hành trình từng ngày (Sáng, Trưa, Chiều, Tối) kèm chi phí ước tính và thời tiết 7 ngày (Giai đoạn 1 sử dụng Mock Data chuẩn DTO, sẵn sàng nhận API Python FastAPI ở Giai đoạn 3).

4. **Hồ Sơ Cá Nhân & Dấu Chân Du Lịch ([`ProfileScreen`](file:///e:/TourV/mobile/lib/features/profile/screens/profile_screen.dart))**:
   - Thống kê số Tỉnh/Thành đã đặt chân đến (ví dụ: `18/63 Tỉnh/Thành`).
   - 3 Tab chuyển đổi mượt mà:
     - *Tab 1*: Lưới ảnh 3 cột Instagram Grid.
     - *Tab 2*: Bản đồ dấu chân (Footprint Map).
     - *Tab 3*: Danh sách quán ăn, cà phê, khách sạn đã lưu kèm ghi chú cá nhân.

5. **Hỗ Trợ Khẩn Cấp ([`SosScreen`](file:///e:/TourV/mobile/lib/features/sos/screens/sos_screen.dart))**:
   - Nút SOS đỏ nổi bật hiệu ứng cảnh báo.
   - Hiển thị tọa độ GPS và bán kính chính xác.
   - Danh bạ khẩn cấp toàn quốc đã thẩm định (113, 114, 115) với nút gọi trực tiếp.
   - Hướng dẫn chế độ lưu offline cục bộ SQLite khi mất sóng/Internet.

---

## 🚀 Hướng Dẫn Chạy App
1. Di chuyển vào thư mục `e:\TourV\mobile`.
2. Chạy lệnh:
   ```bash
   flutter pub get
   flutter run
   ```
*(Có thể chạy trên máy ảo Android Emulator, iOS Simulator, hoặc Chrome/Windows desktop).*

## 🔑 Cấu hình tùy chọn (không commit khóa)

App chạy được khi chưa có các khóa dưới đây; phần tương ứng sẽ tự ẩn hoặc tắt.

| Chức năng | Cần gì | Đặt ở đâu |
|---|---|---|
| Địa chỉ backend | `API_BASE_URL` (mặc định `http://10.0.2.2:5000` cho emulator) | `flutter run --dart-define=API_BASE_URL=...` |
| Bản đồ (DD02, ST03) | Google Maps SDK for Android key, giới hạn theo package name + SHA-1 | `android/local.properties`: `MAPS_API_KEY=...` |
| Đăng nhập Google (TK02) | OAuth client loại **Web** (cũng là `Google:ClientId` của backend) và client **Android** (package `com.example.tourv_mobile` + SHA-1) trong cùng project Google Cloud | `flutter run --dart-define=GOOGLE_SERVER_CLIENT_ID=<web client id>` |
| Thông báo đẩy FCM (XH07, AT02) | Project Firebase có app Android `com.example.tourv_mobile` | Tải `google-services.json` vào `android/app/` (đã có trong `.gitignore`); backend: `dotnet user-secrets set Firebase:CredentialPath <file service account>` |

SHA-1 của bản debug (keystore nằm trên ổ E theo `ANDROID_USER_HOME`): `keytool -list -v -keystore E:\DevTools\android-user\debug.keystore -alias androiddebugkey -storepass android -keypass android`.

Khi chưa có `google-services.json`: app build bình thường, thông báo realtime vẫn đến qua SignalR khi app đang mở, SOS vẫn có SMS dự phòng.
