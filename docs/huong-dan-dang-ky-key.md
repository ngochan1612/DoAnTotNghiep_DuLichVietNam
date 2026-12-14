# Đăng ký khóa (API key) cho các dịch vụ ngoài

Bạn tự đăng ký từng dịch vụ bằng tài khoản của mình. Sau đó chạy script lưu khóa: khóa được gõ ẩn, không đi qua chat và không vào git.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File E:\DevTools\set-tourv-keys.ps1
```

Script hỏi lần lượt từng mục. Nhấn Enter để bỏ qua mục chưa có, sau này chạy lại để điền tiếp.

Thông tin app cần dùng khi đăng ký:

| | Giá trị |
|---|---|
| Package Android | `com.example.tourv_mobile` |
| SHA-1 của bản debug | `13:4F:3B:AB:8D:9C:A7:BC:A7:56:0C:85:BA:75:58:1D:44:85:9C:53` |

SHA-1 lấy từ `E:\DevTools\android-user\debug.keystore`, file dùng để ký APK hiện tại. Đây là vân tay công khai, không phải bí mật.

## Thứ tự nên làm

| # | Dịch vụ | Để làm gì | Hiện tại khi chưa có |
|---|---|---|---|
| 1 | ~~Google Maps~~ | Không cần nữa: bản đồ dùng nền OpenStreetMap (05/12/2026) | — |
| 2 | OpenWeather | Thời tiết, dự báo 5 ngày, cảnh báo thời tiết cho lịch trình | Báo "Chưa có thông tin thời tiết" |
| 3 | Firebase | Thông báo đẩy, SOS gửi tới điện thoại người thân | Chỉ có thông báo trong app (SignalR) |
| 4 | Đăng nhập Google | Nút "Đăng nhập bằng Google" | Chỉ đăng nhập bằng email |
| 5 | Gmail (SMTP) | Gửi mã OTP đăng ký, quên mật khẩu | Mã OTP chỉ hiện trong log của API |
| 6 | Cloudinary | Lưu ảnh, video lên mây | Lưu ở `E:\DevTools\media\tourv`, vẫn chạy được trên máy này |
| 7 | Gemini | Lịch trình AI, trợ lý TourV (chatbot), gợi ý viết bài | Các chức năng AI báo lỗi (hoặc tự chuyển sang Ollama `llama3.2:3b` trên máy, xem mục 7) |

Mục 1, 3 và 4 làm chung trong một dự án Google. Nên tạo dự án Firebase trước (bước 3), vì Firebase tự tạo dự án Google Cloud cùng tên; sau đó làm bước 1 và 4 trong chính dự án đó.

## 3. Firebase

1. Vào https://console.firebase.google.com → **Create a project** → đặt tên `TourV` (Google Analytics không cần).
2. **Add app → Android**:
   - Android package name: `com.example.tourv_mobile`.
   - Debug signing certificate SHA-1: dán SHA-1 ở bảng trên.
   - Tải file **google-services.json**.
3. **Project settings → Cloud Messaging**: kiểm tra **Firebase Cloud Messaging API (V1)** đang ở trạng thái Enabled.
4. **Project settings → Service accounts → Generate new private key**: tải file JSON về. Đây là khóa bí mật, đừng gửi cho ai.
5. Khi chạy script, mục 3 hỏi đường dẫn hai file này. Script chép file vào chỗ đã được git bỏ qua; sau đó bạn có thể xóa bản trong Downloads.

## 1. Google Maps — KHÔNG CẦN NỮA

Từ 05/12/2026 app dùng bản đồ nền OpenStreetMap, không cần key hay thẻ thanh toán. Phần dưới chỉ để tham khảo.


1. Vào https://console.cloud.google.com, chọn dự án `TourV` vừa tạo.
2. **APIs & Services → Library** → tìm **Maps SDK for Android** → **Enable**.
   - Google bắt buộc bật **Billing** (gắn thẻ thanh toán) mới dùng được Maps, dù có hạn mức miễn phí hằng tháng. Bạn tự quyết định bước này.
   - Nên đặt **Budget alert** (ví dụ 1 USD) để được báo nếu phát sinh phí.
3. **APIs & Services → Credentials → Create credentials → API key**, rồi bấm **Edit API key**:
   - Application restrictions: **Android apps** → Add: package `com.example.tourv_mobile` và SHA-1 ở trên.
   - API restrictions: **Restrict key** → chỉ chọn **Maps SDK for Android**.
4. Chép key, dán vào mục 1 của script.

## 4. Đăng nhập Google

1. Vẫn trong dự án `TourV`: **APIs & Services → OAuth consent screen** (có thể hiện là **Google Auth Platform**):
   - User type: **External**; tên app `TourV`; email hỗ trợ là email của bạn.
   - Để chế độ **Testing**, thêm vào **Test users** các tài khoản Gmail sẽ dùng để đăng nhập thử.
2. **Credentials → Create credentials → OAuth client ID**:
   - Loại **Web application**, tên `TourV backend` → chép **Client ID** (đuôi `.apps.googleusercontent.com`). Đây là giá trị dán vào mục 4 của script.
   - Tạo thêm một client loại **Android**: package `com.example.tourv_mobile`, SHA-1 ở trên. Client này không cần chép đi đâu, chỉ cần tồn tại.
3. Trên máy ảo: cần image có Google Play và đã đăng nhập một tài khoản Google nằm trong danh sách Test users.

## 2. OpenWeather

1. Đăng ký tại https://home.openweathermap.org/users/sign_up rồi xác nhận email.
2. Vào https://home.openweathermap.org/api_keys để chép key. Gói Free là đủ: app chỉ dùng dự báo 5 ngày / 3 giờ.
3. Key mới có thể mất từ vài phút đến khoảng 2 giờ mới hoạt động. Trong thời gian đó API trả lỗi 401, đây là bình thường.

## 5. Gửi email OTP qua Gmail

1. Tài khoản Gmail phải bật **Xác minh 2 bước**.
2. Vào https://myaccount.google.com/apppasswords → tạo mật khẩu ứng dụng tên `TourV` → chép 16 ký tự.
3. Mục 5 của script hỏi địa chỉ Gmail và mật khẩu ứng dụng này. Không dùng mật khẩu Gmail thật.

## 6. Cloudinary (có thể để sau)

1. Đăng ký tại https://cloudinary.com/users/register_free.
2. Trên Dashboard (hoặc **Settings → API Keys**), chép **Cloud name**, **API Key**, **API Secret**.

## 7. Gemini (chốt 06/12/2026, thay Llama)

Backend gọi Gemini qua endpoint tương thích OpenAI, vẫn bằng thư viện `OpenAI` .NET (`ILlmClient` giữ nguyên), nên đổi nhà cung cấp chỉ cần đổi cấu hình `Llm:*`.

1. Vào https://aistudio.google.com → **Get API key → Create API key** (đăng nhập tài khoản Google của bạn).
2. Chạy script `E:\DevTools\set-tourv-keys.ps1`, ở mục 7 dán key vào (gõ ẩn). **Không dán key vào khung chat.**
3. Script tự ghi các khóa sau vào user-secrets của API và trang quản trị:

| Khóa | Giá trị |
|---|---|
| `Llm:BaseUrl` | `https://generativelanguage.googleapis.com/v1beta/openai/` |
| `Llm:ApiKey` | key vừa tạo |
| `Llm:Model` | `gemini-3.5-flash-lite` (mặc định) hoặc `gemini-3.8-flash` (trả lời tốt hơn, chậm hơn) |
| `Llm:ReasoningEffort` | `low` (Gemini 3 luôn "suy nghĩ" trước khi trả lời; `low` cho nhanh hơn) |

Các khóa không bắt buộc, mặc định đã hợp lý: `Llm:Temperature` = 0.15 (thấp để bám dữ liệu TourV), `Llm:MaxOutputTokens` = 4096 (tính cả phần suy nghĩ), `Llm:TimeoutSeconds` = 120, `Llm:JsonMode` = true (nếu Gemini báo lỗi `response_format` thì đặt `false`; prompt vẫn yêu cầu JSON và backend vẫn kiểm tra, gọi lại khi sai).

4. Khi deploy dùng biến môi trường: `Llm__BaseUrl`, `Llm__ApiKey`, `Llm__Model`, `Llm__ReasoningEffort`.
5. Chỉ gửi cho Gemini: sở thích, điểm đến, ngân sách, ghi chú đã xóa email/số điện thoại, danh sách địa điểm và tên địa điểm. Không gửi tên, email, số điện thoại hay nội dung bài viết.
6. Gói miễn phí của Gemini có giới hạn số lần gọi mỗi phút/ngày; TourV đã giới hạn mỗi người 10 lần/giờ cho lịch trình AI và gợi ý viết bài, 30 tin nhắn/giờ cho trợ lý.

**Quay về Llama trên máy (Ollama):** chạy `E:\DevTools\set-keys.ps1`, chọn mục 6 → 3. Script đặt `Llm:BaseUrl` = `http://localhost:11434/v1`, `Llm:Model` = `llama3.2:3b`, `Llm:ReasoningEffort` rỗng.

## Sau khi chạy script 
Sau khi đã lưu key, thực hiện kiểm tra như sau:
1. Khởi động lại API và trang admin để nạp khóa mới.
2. Build lại APK (để có Maps key, google-services.json và Client ID) rồi cài lên máy ảo.
3. Kiểm tra từng dịch vụ: thời tiết trả dữ liệu, email OTP gửi được, thông báo đẩy tới máy ảo, đăng nhập Google, bản đồ có nền.

Muốn đổi hoặc thêm khóa: chạy lại script, chỉ điền mục cần đổi.
