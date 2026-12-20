# TourV — du lịch Việt Nam

TourV gồm ứng dụng Flutter Android, API ASP.NET Core, Web Admin MVC và SQL Server. Người dùng tìm địa điểm trên bản đồ, lập lịch trình, dự toán theo đơn vị giá, xem mùa và thời tiết, chia sẻ bài viết, đánh giá, lưu địa điểm và check-in. Nhóm chuyến đi có lời mời, điểm hẹn, lịch trình chung, bình chọn, thảo luận, checklist và chia tiền. Sổ tay giải thích điểm gợi ý; trợ lý và trình soạn bài AI là các luồng riêng. An toàn có danh bạ ngoại tuyến, liên hệ khẩn cấp, SOS và hẹn giờ. Admin quản lý người dùng, nội dung, địa điểm, báo giá, danh bạ, mùa và nhập OSM.

## Chuẩn bị trên Windows

Cần Git, PowerShell, .NET SDK 10 (đã thử 10.0.404), SQL Server Express chạy trên máy dưới tên SQLEXPRESS, đăng nhập Windows có quyền tạo database. Để build Android cần Flutter (đã thử 3.50.1), Android Studio, Android SDK/platform-tools và JDK đi kèm Android Studio. APK hỗ trợ cài từ API 26. Để dùng APK có sẵn chỉ cần platform-tools trên PC cùng Backend. Dùng PowerShell và bắt đầu ở thư mục chứa bản clone.

```powershell
git clone https://github.com/ngochan1612/DoAnTotNghiep_DuLichVietNam.git
cd DoAnTotNghiep_DuLichVietNam
dotnet --version
Get-Service 'MSSQL$SQLEXPRESS'
.\tools\New-DaLatDemo.ps1
```

Script dùng migration EF hiện có, tạo database có tên duy nhất, seed danh mục và chạy một ca tích hợp tạo nhóm bằng API. SQL Server tự chọn thư mục dữ liệu. Chạy lại sẽ tạo bộ demo khác; giữ bộ đã tạo nếu muốn tiếp tục buổi thử. Lưu đường dẫn sau chữ **Results**. Chỉ tiếp tục khi test đạt. Dữ liệu tài khoản, bài thử và tọa độ mô phỏng chỉ dùng cho nghiệm thu.

## Chạy API và Web Admin

Trong cùng thư mục clone, nhập tên database vừa tạo (phần cuối của đường dẫn Results).

```powershell
$db = Read-Host 'Tên database TourV_Test_DaLat_ vừa tạo'
$env:ASPNETCORE_TEST_CONTENTROOT_TOURV_API = (Resolve-Path backend/src/TourV.Api).Path
$env:ASPNETCORE_TEST_CONTENTROOT_TOURV_ADMIN = (Resolve-Path backend/src/TourV.Admin).Path
dotnet build tools/TourV.DemoHost -o backend/artifacts/demo-host
Push-Location backend
dotnet ./artifacts/demo-host/TourV.DemoHost.dll $db
Pop-Location
```

Giữ cửa sổ host mở. Kiểm tra [API địa điểm](http://127.0.0.1:5086/api/v1/places) và [Web Admin](http://127.0.0.1:5087). Host ghim SQL Express cục bộ, kiểm tra đích SQL và tắt seed khi mở lại. Không có dịch vụ TourV công khai đi kèm APK. Bản đồ nền cần Internet; dữ liệu thử gồm ba vùng kiểm tra tọa độ, không đại diện độ phủ dữ liệu thật.

## Sáu tài khoản thử

Tên đăng nhập có dạng **bí danh + @dalat.test**. Các bí danh là **guest** (người ngoài nhóm), **han** (trưởng nhóm), **truc**, **ha**, **qui** (thành viên), **admin** (Web Admin). Mật khẩu ngẫu nhiên dùng chung trong một bộ demo, mỗi lần tạo bộ mới sẽ khác. Chỉ tài khoản Windows đã tạo bộ đó mới giải mã được file DPAPI. Tại PowerShell khác, sao chép vào clipboard riêng rồi dán vào ô mật khẩu; xóa clipboard và lịch sử clipboard sau khi dùng.

```powershell
$dir = Read-Host 'Đường dẫn Results'
$secret = ConvertTo-SecureString (Get-Content -Raw (Join-Path $dir demo-login.dpapi)).Trim()
Set-Clipboard -Value ([Net.NetworkCredential]::new('', $secret).Password)
```

## Android — APK hoặc build từ nguồn

Tải APK ở [GitHub Releases](https://github.com/ngochan1612/DoAnTotNghiep_DuLichVietNam/releases) nếu có bản phát hành. Bật USB debugging trên thiết bị thử, kết nối USB, xác nhận khóa của đúng PC. Trên máy ảo, tạo hoặc mở AVD từ Android Studio Device Manager. Cả hai cách đều dùng cổng chuyển tiếp qua ADB cho APK loopback.

```powershell
adb devices
$device = Read-Host 'Serial của thiết bị hoặc emulator'
adb -s $device reverse tcp:5086 tcp:5086
$apk = Read-Host 'Đường dẫn app-debug.apk'
adb -s $device install -r $apk
adb -s $device shell am start -n com.example.tourv_mobile/.MainActivity
```

Build và chạy từ mã nguồn:

```powershell
cd mobile
flutter doctor -v
flutter pub get
flutter run -d $device --dart-define=API_BASE_URL=http://127.0.0.1:5086
flutter build apk --debug --dart-define=API_BASE_URL=http://127.0.0.1:5086
```

APK mới ở mobile/build/app/outputs/flutter-apk/app-debug.apk. Giá trị API_BASE_URL được biên dịch vào APK. Nếu APK mở được nhưng không đăng nhập được, kiểm tra API trên PC, đúng bộ tài khoản và adb reverse --list; cắm lại cáp thì lập lại chuyển tiếp. Nếu SQL lỗi hãy kiểm tra SQLEXPRESS và quyền tạo database; không reset DB. Nếu Flutter launcher báo Access is denied, kiểm tra PATH, quyền chạy PowerShell và flutter doctor trong terminal người dùng; không tắt bảo mật hoặc đổi SDK tùy tiện.

## Cấu hình và phạm vi demo

backend/src chứa Api, Admin, Application, Domain, Infrastructure; migration ở Infrastructure/Persistence/Migrations. backend/tests chứa test unit/tích hợp. mobile/lib và mobile/test chứa Flutter và widget test. data/seed chứa danh mục, tools chứa bộ khởi tạo và host nghiệm thu.

Host demo thay thế email, push, Google OAuth, thời tiết và LLM bằng bộ kiểm thử; không gửi SOS ra ngoài. Mô hình thử không có câu trả lời nạp sẵn khi chạy tương tác; có thể trình bày trạng thái AI không khả dụng và đăng thủ công. Để cấu hình môi trường tích hợp riêng xem tools/demo.env.example. ASP.NET đọc biến môi trường của tiến trình; file mẫu không tự được nạp. Chỉ dùng API key của chủ môi trường và ngân sách được phê duyệt. Với backend triển khai từ xa cần SQL riêng, HTTPS, quản lý bí mật, phân quyền và APK dùng URL HTTPS tương ứng. Host thử dành cho loopback; chưa triển khai dịch vụ công khai.

Xem [kịch bản kiểm thử](TEST_GUIDE.md). Báo lỗi qua mục Issues của repository hoặc liên hệ người đã cấp quyền truy cập. Ghi phiên bản APK, thiết bị và bước tái hiện; không gửi mật khẩu, OTP, khóa hoặc thông tin người dùng.
