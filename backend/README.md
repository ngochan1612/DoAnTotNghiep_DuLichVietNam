# TourV Backend (.NET 10)

Kiến trúc Clean Architecture đơn giản theo `tài liệu đặc tả`:

| Project | Vai trò |
|---|---|
| `TourV.Domain` | Entity, enum, quy tắc nghiệp vụ thuần (không phụ thuộc EF) |
| `TourV.Application` | DTO, interface, service, validator (FluentValidation), thông báo tiếng Việt |
| `TourV.Infrastructure` | `AppDbContext` (SQL Server + NetTopologySuite), migration, Identity, JWT, email, seed |
| `TourV.Api` | Web API cho mobile, prefix `/api/v1`, lỗi dạng ProblemDetails |
| `TourV.Admin` | Web quản trị ASP.NET Core MVC (Bootstrap 5), chỉ vai trò `Admin` |
| `tests/TourV.UnitTests` | xUnit + FluentAssertions cho quy tắc nghiệp vụ |
| `tests/TourV.IntegrationTests` | Gọi API thật trên database `TourV_IntegrationTests` |

Mọi công cụ, cache và file database đều nằm trên ổ E. Trước khi chạy lệnh `dotnet`, nạp môi trường:

```powershell
. E:\DevTools\tourv-env.ps1
```

## 1. Chuẩn bị SQL Server (một lần, cần quyền Administrator)

Máy đã có SQL Server Express (`.\SQLEXPRESS`). Mở PowerShell bằng **Run as administrator** rồi chạy:

```powershell
powershell -ExecutionPolicy Bypass -File E:\TourV\backend\scripts\setup-database.ps1
```

Script bật dịch vụ, cấp quyền thư mục `E:\DevTools\sqldata` cho tài khoản dịch vụ SQL Server và tạo database `TourV`.
File `.mdf`/`.ldf` nằm trên ổ E. Bảng được tạo khi API chạy lần đầu (migration tự áp dụng).

## 2. Bí mật khi dev (user-secrets, lưu ở `E:\DevTools\appdata\Roaming\Microsoft\UserSecrets`)

```powershell
cd E:\TourV\backend
dotnet user-secrets set "Jwt:Key" "<chuỗi ngẫu nhiên >= 32 ký tự>" --project src/TourV.Api
dotnet user-secrets set "Seed:AdminEmail" "admin@tourv.local" --project src/TourV.Api
dotnet user-secrets set "Seed:AdminPassword" "<mật khẩu>" --project src/TourV.Api
dotnet user-secrets list --project src/TourV.Api
```

Danh sách đầy đủ các khóa cấu hình nằm ở `appsettings.Example.json`. Không commit giá trị thật.
Chưa cấu hình `Smtp:Host` thì email OTP được in ra log của API (dòng `DEV EMAIL`).

## 3. Chạy

```powershell
dotnet run --project src/TourV.Api --launch-profile http     # http://localhost:5000, tài liệu API: /scalar
dotnet run --project src/TourV.Admin --launch-profile http   # http://localhost:5100
```

Mobile trên Android emulator gọi API qua `http://10.0.2.2:5000`.

## 4. Test

```powershell
dotnet test tests/TourV.UnitTests
dotnet test tests/TourV.IntegrationTests   # cần SQLEXPRESS đang chạy
```

## 5. Migration

```powershell
dotnet ef migrations add <Name> -p src/TourV.Infrastructure -s src/TourV.Api -o Persistence/Migrations
dotnet ef database update -p src/TourV.Infrastructure -s src/TourV.Api
```

## 6. Dữ liệu seed (`/data/seed`)

- `provinces.json`: 34 tỉnh/thành từ 01/07/2025, `id` = mã đơn vị hành chính.
- `categories.json`: danh mục địa điểm.
- `provinces.geojson` (chưa có): ranh giới tỉnh, thuộc tính `code` khớp mã tỉnh. Có file này thì seed tự nạp vào cột `Boundary` (kiểu `geography`, tự sửa chiều vòng đa giác cho SQL Server).

## API đã có (bước 1)

| Method | Đường dẫn | Quyền | Ghi chú |
|---|---|---|---|
| POST | `/api/v1/auth/register` | Khách | TK01: tạo tài khoản, gửi OTP 6 số (hạn 10 phút, gửi lại sau 60 giây) |
| POST | `/api/v1/auth/verify-email` | Khách | TK01: xác thực OTP (sai tối đa 5 lần), trả token |
| POST | `/api/v1/auth/resend-otp` | Khách | |
| POST | `/api/v1/auth/login` | Khách | TK02: email + mật khẩu; khóa 5 phút sau 5 lần sai |
| POST | `/api/v1/auth/refresh` | Khách | Xoay vòng refresh token; dùng lại token cũ sẽ hủy mọi phiên |
| POST | `/api/v1/auth/logout` | Khách | |
| GET | `/api/v1/me` | User | |
| GET | `/api/v1/provinces`, `/api/v1/categories` | Khách | |
