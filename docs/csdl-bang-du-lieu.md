# Cơ sở dữ liệu TourV – danh sách bảng

Xuất trực tiếp từ database `TourV` (SQL Server) ngày 06/12/2026, sau migration mới nhất. 58 bảng, 457 cột. Không gồm bảng `__EFMigrationsHistory` và các bảng của Hangfire (schema `HangFire`).

Quy ước: **PK** khóa chính, **FK** khóa ngoại (→ bảng.cột, hành vi khi xóa bản ghi cha). Thời gian lưu theo UTC. Giá trị liệt kê (enum) lưu dạng số, ý nghĩa ghi ở cột Ghi chú.

## Tài khoản và phân quyền

### 1. Users – Người dùng (ASP.NET Core Identity) + hồ sơ: tên hiển thị, ảnh, số điện thoại tùy chọn

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | FullName | nvarchar(100) | Không |  |  |
| 3 | AvatarUrl | nvarchar(500) | Có |  |  |
| 4 | Bio | nvarchar(500) | Có |  |  |
| 5 | CreatedAt | datetime2 | Không |  |  |
| 6 | UpdatedAt | datetime2 | Không |  |  |
| 7 | UserName | nvarchar(256) | Có |  |  |
| 8 | NormalizedUserName | nvarchar(256) | Có |  | duy nhất |
| 9 | Email | nvarchar(256) | Có |  |  |
| 10 | NormalizedEmail | nvarchar(256) | Có |  |  |
| 11 | EmailConfirmed | bit | Không |  |  |
| 12 | PasswordHash | nvarchar(max) | Có |  |  |
| 13 | SecurityStamp | nvarchar(max) | Có |  |  |
| 14 | ConcurrencyStamp | nvarchar(max) | Có |  |  |
| 15 | PhoneNumber | nvarchar(max) | Có |  |  |
| 16 | PhoneNumberConfirmed | bit | Không |  |  |
| 17 | TwoFactorEnabled | bit | Không |  |  |
| 18 | LockoutEnd | datetimeoffset | Có |  |  |
| 19 | LockoutEnabled | bit | Không |  |  |
| 20 | AccessFailedCount | int | Không |  |  |
| 21 | DeletedAt | datetime2 | Có |  |  |
| 22 | IsDeleted | bit | Không |  | mặc định 0 |
| 23 | SearchName | nvarchar(100) | Không |  | mặc định chuỗi rỗng |

Chỉ mục: Chỉ mục (NormalizedEmail); Chỉ mục (SearchName); Duy nhất (NormalizedUserName) khi NormalizedUserName IS NOT NULL.

### 2. Roles – Vai trò (User, Admin)

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | CreatedAt | datetime2 | Không |  |  |
| 3 | UpdatedAt | datetime2 | Không |  |  |
| 4 | Name | nvarchar(256) | Có |  |  |
| 5 | NormalizedName | nvarchar(256) | Có |  | duy nhất |
| 6 | ConcurrencyStamp | nvarchar(max) | Có |  |  |

Chỉ mục: Duy nhất (NormalizedName) khi NormalizedName IS NOT NULL.

### 3. UserRoles – Gán vai trò cho người dùng

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | UserId | uniqueidentifier | Không | PK, FK | → Users.Id (xóa theo) |
| 2 | RoleId | uniqueidentifier | Không | PK, FK | → Roles.Id (xóa theo) |

Chỉ mục: Chỉ mục (RoleId).

### 4. UserClaims – Claim của người dùng (Identity)

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | int | Không | PK | tự tăng |
| 2 | UserId | uniqueidentifier | Không | FK | → Users.Id (xóa theo) |
| 3 | ClaimType | nvarchar(max) | Có |  |  |
| 4 | ClaimValue | nvarchar(max) | Có |  |  |

Chỉ mục: Chỉ mục (UserId).

### 5. RoleClaims – Claim của vai trò (Identity)

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | int | Không | PK | tự tăng |
| 2 | RoleId | uniqueidentifier | Không | FK | → Roles.Id (xóa theo) |
| 3 | ClaimType | nvarchar(max) | Có |  |  |
| 4 | ClaimValue | nvarchar(max) | Có |  |  |

Chỉ mục: Chỉ mục (RoleId).

### 6. UserLogins – Đăng nhập ngoài (Google) gắn với tài khoản

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | LoginProvider | nvarchar(450) | Không | PK |  |
| 2 | ProviderKey | nvarchar(450) | Không | PK |  |
| 3 | ProviderDisplayName | nvarchar(max) | Có |  |  |
| 4 | UserId | uniqueidentifier | Không | FK | → Users.Id (xóa theo) |

Chỉ mục: Chỉ mục (UserId).

### 7. UserTokens – Token của Identity

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | UserId | uniqueidentifier | Không | PK, FK | → Users.Id (xóa theo) |
| 2 | LoginProvider | nvarchar(450) | Không | PK |  |
| 3 | Name | nvarchar(450) | Không | PK |  |
| 4 | Value | nvarchar(max) | Có |  |  |

### 8. RefreshTokens – Refresh token để cấp lại JWT

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | UserId | uniqueidentifier | Không | FK | → Users.Id (xóa theo) |
| 3 | TokenHash | nvarchar(64) | Không |  | duy nhất |
| 4 | ExpiresAt | datetime2 | Không |  |  |
| 5 | RevokedAt | datetime2 | Có |  |  |
| 6 | ReplacedByTokenId | uniqueidentifier | Có |  |  |
| 7 | CreatedAt | datetime2 | Không |  |  |
| 8 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Duy nhất (TokenHash); Chỉ mục (UserId, RevokedAt).

### 9. EmailOtps – Mã OTP gửi qua email (xác nhận email, đặt lại mật khẩu)

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | UserId | uniqueidentifier | Không | FK | → Users.Id (xóa theo) |
| 3 | Purpose | int | Không |  | 1 = Xác nhận email, 2 = Đặt lại mật khẩu |
| 4 | CodeHash | nvarchar(64) | Không |  |  |
| 5 | ExpiresAt | datetime2 | Không |  |  |
| 6 | FailedAttempts | int | Không |  |  |
| 7 | ConsumedAt | datetime2 | Có |  |  |
| 8 | CreatedAt | datetime2 | Không |  |  |
| 9 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (UserId, Purpose).

### 10. UserInterests – Sở thích du lịch của người dùng (≥ 3 thẻ)

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | UserId | uniqueidentifier | Không | PK, FK | → Users.Id (xóa theo) |
| 2 | TagId | int | Không | PK, FK | → Tags.Id (xóa theo) |

Chỉ mục: Chỉ mục (TagId).

### 11. UserPrivacySettings – Cài đặt quyền riêng tư mặc định

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | UserId | uniqueidentifier | Không | PK, FK | → Users.Id (xóa theo) |
| 2 | DefaultPostVisibility | tinyint | Không |  | 0 = Công khai, 1 = Người theo dõi, 2 = Chỉ mình tôi |
| 3 | DefaultCheckInVisibility | tinyint | Không |  | 0 = Công khai, 1 = Người theo dõi, 2 = Chỉ mình tôi |
| 4 | FootprintVisibility | tinyint | Không |  | 0 = Công khai, 1 = Người theo dõi, 2 = Chỉ mình tôi |
| 5 | Searchable | bit | Không |  |  |
| 6 | CreatedAt | datetime2 | Không |  |  |
| 7 | UpdatedAt | datetime2 | Không |  |  |

### 12. DeviceTokens – Token thiết bị để gửi thông báo đẩy FCM

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | UserId | uniqueidentifier | Không | FK | → Users.Id (xóa theo) |
| 3 | Token | nvarchar(512) | Không |  | duy nhất |
| 4 | Platform | nvarchar(20) | Không |  |  |
| 5 | LastSeenAt | datetime2 | Không |  |  |
| 6 | CreatedAt | datetime2 | Không |  |  |
| 7 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Duy nhất (Token); Chỉ mục (UserId).

### 13. AccountWarnings – Cảnh báo tài khoản do quản trị viên gửi (QT08)

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | UserId | uniqueidentifier | Không | FK | → Users.Id (xóa theo) |
| 3 | AdminId | uniqueidentifier | Có |  |  |
| 4 | Reason | tinyint | Không |  | 0 = Spam, 1 = Không phù hợp, 2 = Quấy rối, 3 = Sai sự thật, 4 = Lừa đảo, 5 = Khác |
| 5 | Note | nvarchar(300) | Có |  |  |
| 6 | CreatedAt | datetime2 | Không |  |  |
| 7 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (UserId, CreatedAt).

## Địa điểm

### 14. Provinces – 34 tỉnh/thành, có ranh giới geography để xác định tỉnh từ tọa độ

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | int | Không | PK |  |
| 2 | Name | nvarchar(100) | Không |  |  |
| 3 | Code | nvarchar(10) | Không |  | duy nhất |
| 4 | Boundary | geography | Có |  | SRID 4326 (X = kinh độ, Y = vĩ độ) |
| 5 | CreatedAt | datetime2 | Không |  |  |
| 6 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Duy nhất (Code).

### 15. Categories – Danh mục địa điểm (Tham quan, Ẩm thực, Cà phê, Lưu trú…; cơ sở khẩn cấp)

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | int | Không | PK |  |
| 2 | Name | nvarchar(100) | Không |  |  |
| 3 | Code | nvarchar(50) | Không |  | duy nhất |
| 4 | DisplayOrder | int | Không |  |  |
| 5 | CreatedAt | datetime2 | Không |  |  |
| 6 | UpdatedAt | datetime2 | Không |  |  |
| 7 | IsEmergency | bit | Không |  | mặc định 0 |

Chỉ mục: Duy nhất (Code).

### 16. Tags – Thẻ mô tả địa điểm, dùng cho sở thích và gợi ý

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | int | Không | PK |  |
| 2 | Code | nvarchar(50) | Không |  | duy nhất |
| 3 | Name | nvarchar(100) | Không |  |  |
| 4 | DisplayOrder | int | Không |  |  |
| 5 | CreatedAt | datetime2 | Không |  |  |
| 6 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Duy nhất (Code).

### 17. Places – Địa điểm du lịch và cơ sở hỗ trợ khẩn cấp; vị trí kiểu geography Point

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | Name | nvarchar(200) | Không |  |  |
| 3 | SearchName | nvarchar(200) | Không |  |  |
| 4 | Description | nvarchar(4000) | Có |  |  |
| 5 | Address | nvarchar(300) | Có |  |  |
| 6 | Location | geography | Không |  | SRID 4326 (X = kinh độ, Y = vĩ độ) |
| 7 | ProvinceId | int | Có | FK | → Provinces.Id (không tự xóa) |
| 8 | CategoryId | int | Không | FK | → Categories.Id (không tự xóa) |
| 9 | OpeningHours | nvarchar(2000) | Có |  |  |
| 10 | OpeningHoursText | nvarchar(500) | Có |  |  |
| 11 | IsOutdoor | bit | Không |  |  |
| 12 | Status | tinyint | Không |  | 0 = Chờ duyệt, 1 = Đã duyệt, 2 = Từ chối |
| 13 | Source | tinyint | Không |  | 0 = OSM, 1 = Quản trị viên nhập, 2 = Người dùng đề xuất |
| 14 | OsmId | nvarchar(40) | Có |  | duy nhất |
| 15 | IsManuallyEdited | bit | Không |  |  |
| 16 | CreatedByUserId | uniqueidentifier | Có | FK | → Users.Id (đặt NULL) |
| 17 | ModerationNote | nvarchar(500) | Có |  |  |
| 18 | ModeratedAt | datetime2 | Có |  |  |
| 19 | RatingCount | int | Không |  |  |
| 20 | RatingAverage | float | Không |  |  |
| 21 | IsDeleted | bit | Không |  |  |
| 22 | CreatedAt | datetime2 | Không |  |  |
| 23 | UpdatedAt | datetime2 | Không |  |  |
| 24 | Phone | nvarchar(50) | Có |  |  |
| 25 | SearchAliases | nvarchar(400) | Có |  |  |
| 26 | CoverAttribution | nvarchar(200) | Có |  |  |
| 27 | CoverImageUrl | nvarchar(1000) | Có |  |  |
| 28 | CoverKind | tinyint | Không |  | mặc định 0; 0 = Không có, 1 = Ảnh minh họa, 2 = Ảnh từ bài viết, 3 = Ảnh chính thức |
| 29 | CoverSourceUrl | nvarchar(1000) | Có |  |  |

Chỉ mục: Chỉ mục (CategoryId); Chỉ mục (CreatedByUserId); Chỉ mục (Location); Duy nhất (OsmId) khi OsmId IS NOT NULL; Chỉ mục (ProvinceId); Chỉ mục (SearchName); Chỉ mục (Status, IsDeleted, ProvinceId, CategoryId).

### 18. PlaceImages – Ảnh chính thức của địa điểm

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | PlaceId | uniqueidentifier | Không | FK | → Places.Id (xóa theo) |
| 3 | Url | nvarchar(1000) | Không |  |  |
| 4 | Attribution | nvarchar(200) | Có |  |  |
| 5 | SourceUrl | nvarchar(1000) | Có |  |  |
| 6 | DisplayOrder | int | Không |  |  |
| 7 | CreatedAt | datetime2 | Không |  |  |
| 8 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (PlaceId, DisplayOrder).

### 19. PlaceTags – Liên kết nhiều-nhiều địa điểm – thẻ

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | PlaceId | uniqueidentifier | Không | PK, FK | → Places.Id (xóa theo) |
| 2 | TagId | int | Không | PK, FK | → Tags.Id (xóa theo) |

Chỉ mục: Chỉ mục (TagId).

### 20. Reviews – Đánh giá địa điểm (mỗi người 1 đánh giá / 1 địa điểm)

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | PlaceId | uniqueidentifier | Không | FK | → Places.Id (xóa theo); duy nhất cùng (UserId, PlaceId) |
| 3 | UserId | uniqueidentifier | Không | FK | → Users.Id (xóa theo); duy nhất cùng (UserId, PlaceId) |
| 4 | Rating | int | Không |  |  |
| 5 | Content | nvarchar(2000) | Có |  |  |
| 6 | CreatedAt | datetime2 | Không |  |  |
| 7 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (PlaceId, CreatedAt); Duy nhất (UserId, PlaceId).

### 21. PlaceInfoReports – Báo sai thông tin địa điểm (DD06)

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | PlaceId | uniqueidentifier | Không | FK | → Places.Id (xóa theo) |
| 3 | UserId | uniqueidentifier | Không | FK | → Users.Id (xóa theo) |
| 4 | Field | tinyint | Không |  | 0 = Tên, 1 = Địa chỉ, 2 = Vị trí, 3 = Giờ mở cửa, 4 = Danh mục, 5 = Đã đóng cửa, 9 = Khác |
| 5 | Details | nvarchar(1000) | Có |  |  |
| 6 | Status | tinyint | Không |  | 0 = Chờ xử lý, 1 = Đã sửa, 2 = Bỏ qua |
| 7 | ResolvedAt | datetime2 | Có |  |  |
| 8 | CreatedAt | datetime2 | Không |  |  |
| 9 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (PlaceId, UserId, Field); Chỉ mục (Status, CreatedAt); Chỉ mục (UserId).

## Mạng xã hội

### 22. Posts – Bài viết (chế độ hiển thị, video, thẻ thời tiết, xóa mềm)

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | AuthorId | uniqueidentifier | Không | FK | → Users.Id (không tự xóa) |
| 3 | Content | nvarchar(max) | Không |  |  |
| 4 | Visibility | tinyint | Không |  | 0 = Công khai, 1 = Người theo dõi, 2 = Chỉ mình tôi |
| 5 | LikeCount | int | Không |  |  |
| 6 | CommentCount | int | Không |  |  |
| 7 | ShareCount | int | Không |  |  |
| 8 | IsDeleted | bit | Không |  |  |
| 9 | IsHidden | bit | Không |  |  |
| 10 | CreatedAt | datetime2 | Không |  |  |
| 11 | UpdatedAt | datetime2 | Không |  |  |
| 12 | VideoDurationSeconds | int | Có |  |  |
| 13 | VideoHeight | int | Có |  |  |
| 14 | VideoUrl | nvarchar(500) | Có |  |  |
| 15 | VideoWidth | int | Có |  |  |
| 16 | ItineraryId | uniqueidentifier | Có | FK | → Itineraries.Id (đặt NULL) |
| 17 | WeatherDescription | nvarchar(100) | Có |  |  |
| 18 | WeatherIcon | nvarchar(8) | Có |  |  |
| 19 | WeatherTemperature | float | Có |  |  |

Chỉ mục: Chỉ mục (AuthorId, CreatedAt); Chỉ mục (ItineraryId); Chỉ mục (Visibility, CreatedAt).

### 23. PostPlaces – Địa điểm gắn với bài viết (≥ 1)

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | PostId | uniqueidentifier | Không | PK, FK | → Posts.Id (xóa theo) |
| 2 | PlaceId | uniqueidentifier | Không | PK, FK | → Places.Id (không tự xóa) |
| 3 | Order | int | Không |  |  |

Chỉ mục: Chỉ mục (PlaceId).

### 24. PostImages – Ảnh của bài viết (tối đa 10)

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | PostId | uniqueidentifier | Không | FK | → Posts.Id (xóa theo) |
| 3 | Url | nvarchar(1000) | Không |  |  |
| 4 | Width | int | Không |  |  |
| 5 | Height | int | Không |  |  |
| 6 | Order | int | Không |  |  |
| 7 | CreatedAt | datetime2 | Không |  |  |
| 8 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (PostId, Order).

### 25. Hashtags – Hashtag

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | Tag | nvarchar(100) | Không |  | duy nhất |
| 3 | Display | nvarchar(100) | Không |  |  |
| 4 | PostCount | int | Không |  |  |
| 5 | CreatedAt | datetime2 | Không |  |  |
| 6 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Duy nhất (Tag).

### 26. PostHashtags – Liên kết bài viết – hashtag

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | PostId | uniqueidentifier | Không | PK, FK | → Posts.Id (xóa theo) |
| 2 | HashtagId | uniqueidentifier | Không | PK, FK | → Hashtags.Id (xóa theo) |

Chỉ mục: Chỉ mục (HashtagId).

### 27. Likes – Cảm xúc của người dùng với bài viết

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | UserId | uniqueidentifier | Không | PK, FK | → Users.Id (xóa theo) |
| 2 | PostId | uniqueidentifier | Không | PK, FK | → Posts.Id (không tự xóa) |
| 3 | CreatedAt | datetime2 | Không |  |  |
| 4 | UpdatedAt | datetime2 | Không |  |  |
| 5 | Reaction | tinyint | Không |  | mặc định 0; 0 = Thích, 1 = Yêu thích, 2 = Tò mò, 3 = Ngạc nhiên, 4 = Phẫn nộ, 5 = Buồn |

Chỉ mục: Chỉ mục (PostId).

### 28. SavedPosts – Bài viết đã lưu để đọc lại

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | UserId | uniqueidentifier | Không | PK, FK | → Users.Id (xóa theo) |
| 2 | PostId | uniqueidentifier | Không | PK, FK | → Posts.Id (không tự xóa) |
| 3 | CreatedAt | datetime2 | Không |  |  |
| 4 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (PostId); Chỉ mục (UserId, CreatedAt).

### 29. Comments – Bình luận (trả lời 1 cấp qua ParentId, xóa mềm)

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | PostId | uniqueidentifier | Không | FK | → Posts.Id (xóa theo) |
| 3 | AuthorId | uniqueidentifier | Không | FK | → Users.Id (không tự xóa) |
| 4 | ParentId | uniqueidentifier | Có | FK | → Comments.Id (không tự xóa) |
| 5 | Content | nvarchar(1000) | Không |  |  |
| 6 | IsDeleted | bit | Không |  |  |
| 7 | IsHidden | bit | Không |  |  |
| 8 | CreatedAt | datetime2 | Không |  |  |
| 9 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (AuthorId); Chỉ mục (ParentId); Chỉ mục (PostId, ParentId, CreatedAt).

### 30. Shares – Lượt đăng lại bài viết

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | UserId | uniqueidentifier | Không | FK | → Users.Id (xóa theo) |
| 3 | PostId | uniqueidentifier | Không | FK | → Posts.Id (không tự xóa) |
| 4 | Content | nvarchar(1000) | Có |  |  |
| 5 | Visibility | tinyint | Không |  | 0 = Công khai, 1 = Người theo dõi, 2 = Chỉ mình tôi |
| 6 | CreatedAt | datetime2 | Không |  |  |
| 7 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (PostId); Chỉ mục (UserId, CreatedAt).

### 31. Follows – Theo dõi một chiều

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | FollowerId | uniqueidentifier | Không | PK, FK | → Users.Id (xóa theo) |
| 2 | FolloweeId | uniqueidentifier | Không | PK, FK | → Users.Id (không tự xóa) |
| 3 | CreatedAt | datetime2 | Không |  |  |
| 4 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (FolloweeId).

### 32. Friendships – Kết bạn hai chiều (lời mời, đã chấp nhận)

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | RequesterId | uniqueidentifier | Không | PK, FK | → Users.Id (xóa theo) |
| 2 | AddresseeId | uniqueidentifier | Không | PK, FK | → Users.Id (không tự xóa) |
| 3 | Status | tinyint | Không |  | 0 = Đang chờ, 1 = Đã chấp nhận |
| 4 | AcceptedAt | datetime2 | Có |  |  |
| 5 | CreatedAt | datetime2 | Không |  |  |
| 6 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (AddresseeId, Status).

### 33. UserBlocks – Chặn người dùng (XH09)

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | BlockerId | uniqueidentifier | Không | PK, FK | → Users.Id (xóa theo) |
| 2 | BlockedId | uniqueidentifier | Không | PK, FK | → Users.Id (không tự xóa) |
| 3 | CreatedAt | datetime2 | Không |  |  |
| 4 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (BlockedId).

### 34. Reports – Báo cáo vi phạm (bài viết, bình luận, người dùng, đánh giá)

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | ReporterId | uniqueidentifier | Không | FK | → Users.Id (xóa theo) |
| 3 | TargetType | tinyint | Không |  | 0 = Bài viết, 1 = Bình luận, 2 = Người dùng, 3 = Đánh giá |
| 4 | TargetId | uniqueidentifier | Không |  |  |
| 5 | Reason | tinyint | Không |  | 0 = Spam, 1 = Không phù hợp, 2 = Quấy rối, 3 = Sai sự thật, 4 = Lừa đảo, 5 = Khác |
| 6 | Details | nvarchar(1000) | Có |  |  |
| 7 | Status | tinyint | Không |  | 0 = Chờ xử lý, 1 = Đã xử lý, 2 = Bỏ qua |
| 8 | HandledById | uniqueidentifier | Có |  |  |
| 9 | HandledAt | datetime2 | Có |  |  |
| 10 | Resolution | nvarchar(500) | Có |  |  |
| 11 | CreatedAt | datetime2 | Không |  |  |
| 12 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (ReporterId, TargetType, TargetId); Chỉ mục (Status, CreatedAt); Chỉ mục (TargetType, TargetId).

### 35. Notifications – Thông báo trong ứng dụng

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | UserId | uniqueidentifier | Không | FK | → Users.Id (xóa theo) |
| 3 | Type | tinyint | Không |  | 0–6: tương tác (thích, bình luận, trả lời, theo dõi, đăng lại, lời mời / chấp nhận kết bạn); 10–11: đề xuất địa điểm được duyệt / từ chối; 20–21: nhóm; 30–35: SOS và hẹn giờ an toàn; 40–41: mùa du lịch; 99: hệ thống |
| 4 | ActorId | uniqueidentifier | Có |  |  |
| 5 | PostId | uniqueidentifier | Có |  |  |
| 6 | CommentId | uniqueidentifier | Có |  |  |
| 7 | TargetId | uniqueidentifier | Có |  |  |
| 8 | Text | nvarchar(500) | Không |  |  |
| 9 | IsRead | bit | Không |  |  |
| 10 | ReadAt | datetime2 | Có |  |  |
| 11 | CreatedAt | datetime2 | Không |  |  |
| 12 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (UserId, CreatedAt); Chỉ mục (UserId, IsRead).

## Sổ tay

### 36. Collections – Bộ sưu tập địa điểm của người dùng (riêng tư)

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | OwnerId | uniqueidentifier | Không | FK | → Users.Id (xóa theo) |
| 3 | Name | nvarchar(100) | Không |  |  |
| 4 | Description | nvarchar(500) | Có |  |  |
| 5 | CreatedAt | datetime2 | Không |  |  |
| 6 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (OwnerId).

### 37. CollectionPlaces – Địa điểm trong bộ sưu tập + ghi chú riêng

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | CollectionId | uniqueidentifier | Không | PK, FK | → Collections.Id (xóa theo) |
| 2 | PlaceId | uniqueidentifier | Không | PK, FK | → Places.Id (xóa theo) |
| 3 | Note | nvarchar(2000) | Có |  |  |
| 4 | CreatedAt | datetime2 | Không |  |  |
| 5 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (PlaceId).

### 38. CheckIns – Check-in tại địa điểm (≤ 300 m, 1 lần/ngày)

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | UserId | uniqueidentifier | Không | FK | → Users.Id (xóa theo); duy nhất cùng (UserId, PlaceId, LocalDate) |
| 3 | PlaceId | uniqueidentifier | Không | FK | → Places.Id (xóa theo); duy nhất cùng (UserId, PlaceId, LocalDate) |
| 4 | CheckedInAt | datetime2 | Không |  |  |
| 5 | LocalDate | date | Không |  | duy nhất cùng (UserId, PlaceId, LocalDate) |
| 6 | Location | geography | Không |  | SRID 4326 (X = kinh độ, Y = vĩ độ) |
| 7 | DistanceMeters | float | Không |  |  |
| 8 | Visibility | tinyint | Không |  | 0 = Công khai, 1 = Người theo dõi, 2 = Chỉ mình tôi |
| 9 | Note | nvarchar(500) | Có |  |  |
| 10 | CreatedAt | datetime2 | Không |  |  |
| 11 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (PlaceId, CheckedInAt); Chỉ mục (UserId, CheckedInAt); Duy nhất (UserId, PlaceId, LocalDate).

## Lịch trình và nhóm chuyến đi

### 39. Itineraries – Lịch trình của cá nhân hoặc nhóm (thủ công hoặc AI)

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | OwnerId | uniqueidentifier | Có | FK | → Users.Id (xóa theo) |
| 3 | GroupId | uniqueidentifier | Có | FK | → TripGroups.Id (xóa theo) |
| 4 | CreatedById | uniqueidentifier | Không |  |  |
| 5 | Title | nvarchar(200) | Không |  |  |
| 6 | StartDate | date | Không |  |  |
| 7 | IsPublic | bit | Không |  |  |
| 8 | Source | tinyint | Không |  | 0 = Thủ công, 1 = AI |
| 9 | CreatedAt | datetime2 | Không |  |  |
| 10 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (GroupId); Chỉ mục (OwnerId).

### 40. ItineraryDays – Các ngày của lịch trình

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | ItineraryId | uniqueidentifier | Không | FK | → Itineraries.Id (xóa theo); duy nhất cùng (ItineraryId, DayNumber) |
| 3 | DayNumber | int | Không |  | duy nhất cùng (ItineraryId, DayNumber) |
| 4 | Note | nvarchar(500) | Có |  |  |
| 5 | CreatedAt | datetime2 | Không |  |  |
| 6 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Duy nhất (ItineraryId, DayNumber).

### 41. ItineraryItems – Địa điểm trong từng ngày, thứ tự, giờ dự kiến

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | DayId | uniqueidentifier | Không | FK | → ItineraryDays.Id (xóa theo) |
| 3 | PlaceId | uniqueidentifier | Không | FK | → Places.Id (không tự xóa) |
| 4 | Order | int | Không |  |  |
| 5 | PlannedTime | time | Có |  |  |
| 6 | StayMinutes | int | Không |  |  |
| 7 | Note | nvarchar(500) | Có |  |  |
| 8 | CreatedAt | datetime2 | Không |  |  |
| 9 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (DayId, Order); Chỉ mục (PlaceId).

### 42. TripGroups – Nhóm chuyến đi

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | Name | nvarchar(100) | Không |  |  |
| 3 | Description | nvarchar(500) | Có |  |  |
| 4 | ProvinceId | int | Có | FK | → Provinces.Id (đặt NULL) |
| 5 | StartDate | date | Có |  |  |
| 6 | EndDate | date | Có |  |  |
| 7 | CreatedAt | datetime2 | Không |  |  |
| 8 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (ProvinceId).

### 43. TripGroupMembers – Thành viên nhóm (trưởng nhóm / thành viên)

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | GroupId | uniqueidentifier | Không | PK, FK | → TripGroups.Id (xóa theo) |
| 2 | UserId | uniqueidentifier | Không | PK, FK | → Users.Id (xóa theo) |
| 3 | Role | tinyint | Không |  | 0 = Thành viên, 1 = Trưởng nhóm |
| 4 | CreatedAt | datetime2 | Không |  |  |
| 5 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (UserId).

### 44. GroupInvites – Mã mời vào nhóm có hạn dùng

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | GroupId | uniqueidentifier | Không | FK | → TripGroups.Id (xóa theo) |
| 3 | Code | nvarchar(8) | Không |  | duy nhất |
| 4 | ExpiresAt | datetime2 | Không |  |  |
| 5 | CreatedById | uniqueidentifier | Không |  |  |
| 6 | RevokedAt | datetime2 | Có |  |  |
| 7 | UseCount | int | Không |  |  |
| 8 | CreatedAt | datetime2 | Không |  |  |
| 9 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Duy nhất (Code); Chỉ mục (GroupId).

## An toàn

### 45. EmergencyContacts – Liên hệ khẩn cấp của người dùng

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | UserId | uniqueidentifier | Không | FK | → Users.Id (xóa theo) |
| 3 | ContactUserId | uniqueidentifier | Có | FK | → Users.Id (không tự xóa) |
| 4 | PhoneNumber | nvarchar(20) | Có |  |  |
| 5 | Name | nvarchar(100) | Không |  |  |
| 6 | Relation | nvarchar(50) | Có |  |  |
| 7 | CreatedAt | datetime2 | Không |  |  |
| 8 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (ContactUserId); Chỉ mục (UserId).

### 46. SosEvents – Sự kiện SOS

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | UserId | uniqueidentifier | Không | FK | → Users.Id (xóa theo) |
| 3 | Status | tinyint | Không |  | 0 = Đang bật, 1 = Đã có người thấy, 2 = Đã an toàn, 3 = Hết hạn, 4 = Đã hủy |
| 4 | StartedAt | datetime2 | Không |  |  |
| 5 | ExpiresAt | datetime2 | Không |  |  |
| 6 | AcknowledgedAt | datetime2 | Có |  |  |
| 7 | EndedAt | datetime2 | Có |  |  |
| 8 | ReminderSentAt | datetime2 | Có |  |  |
| 9 | CreatedOffline | bit | Không |  |  |
| 10 | Message | nvarchar(500) | Không |  |  |
| 11 | CreatedAt | datetime2 | Không |  |  |
| 12 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (Status, ExpiresAt); Chỉ mục (UserId, Status).

### 47. SosLocations – Vị trí chia sẻ trong lúc SOS (kèm % pin)

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | SosEventId | uniqueidentifier | Không | FK | → SosEvents.Id (xóa theo) |
| 3 | Location | geography | Không |  | SRID 4326 (X = kinh độ, Y = vĩ độ) |
| 4 | BatteryPercent | int | Có |  |  |
| 5 | RecordedAt | datetime2 | Không |  |  |
| 6 | IsLastKnown | bit | Không |  |  |
| 7 | CreatedAt | datetime2 | Không |  |  |
| 8 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (SosEventId, RecordedAt).

### 48. SosAcknowledgements – Xác nhận "Đã thấy" của người nhận SOS

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | SosEventId | uniqueidentifier | Không | PK, FK | → SosEvents.Id (xóa theo) |
| 2 | UserId | uniqueidentifier | Không | PK, FK | → Users.Id (không tự xóa) |
| 3 | CreatedAt | datetime2 | Không |  |  |
| 4 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (UserId).

### 49. SafetyTimers – Hẹn giờ an toàn (AT04)

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | UserId | uniqueidentifier | Không | FK | → Users.Id (xóa theo) |
| 3 | Note | nvarchar(300) | Không |  |  |
| 4 | DueAt | datetime2 | Không |  |  |
| 5 | Status | tinyint | Không |  | 0 = Đang chạy, 1 = Đã báo an toàn, 2 = Quá hạn, 3 = Đã hủy |
| 6 | Latitude | float | Có |  |  |
| 7 | Longitude | float | Có |  |  |
| 8 | RemindedAt | datetime2 | Có |  |  |
| 9 | AlertedAt | datetime2 | Có |  |  |
| 10 | EndedAt | datetime2 | Có |  |  |
| 11 | CreatedAt | datetime2 | Không |  |  |
| 12 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (Status, DueAt); Chỉ mục (UserId, Status).

### 50. Hotlines – Danh bạ khẩn cấp: 112, đường dây nóng du lịch, CSGT của tỉnh

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | int | Không | PK | tự tăng |
| 2 | Name | nvarchar(200) | Không |  |  |
| 3 | Number | nvarchar(20) | Không |  |  |
| 4 | Type | tinyint | Không |  | 0 = Quốc gia, 1 = Du lịch của tỉnh, 2 = Khác |
| 5 | ProvinceId | int | Có | FK | → Provinces.Id (đặt NULL) |
| 6 | SourceUrl | nvarchar(500) | Có |  |  |
| 7 | VerifiedAt | datetime2 | Có |  |  |
| 8 | DisplayOrder | int | Không |  |  |
| 9 | IsActive | bit | Không |  |  |
| 10 | CreatedAt | datetime2 | Không |  |  |
| 11 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (ProvinceId); Chỉ mục (Type, ProvinceId, DisplayOrder).

### 51. HotlineReports – Người dùng báo số điện thoại sai

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | HotlineId | int | Không | FK | → Hotlines.Id (xóa theo) |
| 3 | UserId | uniqueidentifier | Không | FK | → Users.Id (xóa theo) |
| 4 | Note | nvarchar(500) | Có |  |  |
| 5 | Status | tinyint | Không |  | 0 = Chờ xử lý, 1 = Đã sửa, 2 = Bỏ qua |
| 6 | CreatedAt | datetime2 | Không |  |  |
| 7 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (HotlineId); Chỉ mục (Status, CreatedAt); Chỉ mục (UserId).

### 52. HotlineVersion – Phiên bản danh bạ để đồng bộ offline

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | int | Không | PK |  |
| 2 | Version | int | Không |  |  |
| 3 | UpdatedAt | datetime2 | Không |  |  |

## Mùa du lịch (P2)

### 53. Seasons – Mùa du lịch / mùa thiên tai theo tỉnh và tháng

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | Name | nvarchar(150) | Không |  |  |
| 3 | Kind | tinyint | Không |  | 0 = Thiên nhiên, 1 = Hoa, 2 = Thu hoạch, 3 = Lễ hội, 4 = Ẩm thực, 9 = Thiên tai |
| 4 | ProvinceId | int | Không | FK | → Provinces.Id (không tự xóa) |
| 5 | StartMonth | int | Không |  |  |
| 6 | EndMonth | int | Không |  |  |
| 7 | Description | nvarchar(2000) | Có |  |  |
| 8 | Tips | nvarchar(1000) | Có |  |  |
| 9 | CoverImageUrl | nvarchar(500) | Có |  |  |
| 10 | SourceUrl | nvarchar(500) | Có |  |  |
| 11 | SourceNote | nvarchar(300) | Có |  |  |
| 12 | VerifiedAt | datetime2 | Có |  |  |
| 13 | IsActive | bit | Không |  |  |
| 14 | CreatedAt | datetime2 | Không |  |  |
| 15 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (ProvinceId, IsActive).

### 54. SeasonPlaces – Địa điểm gắn với mùa

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | SeasonId | uniqueidentifier | Không | PK, FK | → Seasons.Id (xóa theo) |
| 2 | PlaceId | uniqueidentifier | Không | PK, FK | → Places.Id (xóa theo) |

Chỉ mục: Chỉ mục (PlaceId).

### 55. SeasonReports – Báo hiện trạng mùa của người dùng

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | SeasonId | uniqueidentifier | Không | FK | → Seasons.Id (xóa theo) |
| 3 | UserId | uniqueidentifier | Không | FK | → Users.Id (không tự xóa) |
| 4 | Status | tinyint | Không |  | 0 = Chưa vào mùa, 1 = Bắt đầu, 2 = Cao điểm, 3 = Sắp hết, 4 = Đã hết |
| 5 | Note | nvarchar(500) | Có |  |  |
| 6 | ImageUrl | nvarchar(500) | Có |  |  |
| 7 | ObservedOn | date | Không |  |  |
| 8 | IsHidden | bit | Không |  |  |
| 9 | CreatedAt | datetime2 | Không |  |  |
| 10 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (SeasonId, ObservedOn); Chỉ mục (UserId).

### 56. SeasonSubscriptions – Theo dõi mùa để nhận thông báo

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | UserId | uniqueidentifier | Không | PK, FK | → Users.Id (xóa theo) |
| 2 | SeasonId | uniqueidentifier | Không | PK, FK | → Seasons.Id (xóa theo) |
| 3 | LastStartNotifiedYear | int | Có |  |  |
| 4 | CreatedAt | datetime2 | Không |  |  |
| 5 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (SeasonId).

## Bảng giá cộng đồng và AI

### 57. PriceReports – Báo giá của cộng đồng (vé, món ăn, phòng…)

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | PlaceId | uniqueidentifier | Không | FK | → Places.Id (xóa theo) |
| 3 | UserId | uniqueidentifier | Không | FK | → Users.Id (không tự xóa) |
| 4 | ItemType | tinyint | Không |  | 0 = Vé, 1 = Món ăn, 2 = Đồ uống, 3 = Gửi xe, 4 = Phòng, 5 = Di chuyển, 6 = Thuê đồ, 7 = Khác |
| 5 | ItemName | nvarchar(100) | Không |  |  |
| 6 | Price | bigint | Không |  |  |
| 7 | PaidAt | date | Không |  |  |
| 8 | ReceiptImageUrl | nvarchar(1000) | Có |  |  |
| 9 | Location | geography | Có |  | SRID 4326 (X = kinh độ, Y = vĩ độ) |
| 10 | DistanceMeters | float | Có |  |  |
| 11 | Status | tinyint | Không |  | 0 = Chờ duyệt, 1 = Đã duyệt, 2 = Từ chối |
| 12 | FlagReason | nvarchar(300) | Có |  |  |
| 13 | ModerationNote | nvarchar(500) | Có |  |  |
| 14 | ModeratedAt | datetime2 | Có |  |  |
| 15 | CreatedAt | datetime2 | Không |  |  |
| 16 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (PlaceId, ItemType, Status, PaidAt); Chỉ mục (Status, CreatedAt); Chỉ mục (UserId).

### 58. AiRequestLogs – Nhật ký gọi AI: thời gian phản hồi, số lần thử, tỉ lệ thành công

| # | Cột | Kiểu dữ liệu | Null | Khóa | Ghi chú |
|---|---|---|---|---|---|
| 1 | Id | uniqueidentifier | Không | PK |  |
| 2 | UserId | uniqueidentifier | Không | FK | → Users.Id (xóa theo) |
| 3 | Kind | nvarchar(30) | Không |  |  |
| 4 | Model | nvarchar(100) | Không |  |  |
| 5 | LatencyMs | int | Không |  |  |
| 6 | Attempts | int | Không |  |  |
| 7 | Success | bit | Không |  |  |
| 8 | JsonValidFirstTry | bit | Không |  |  |
| 9 | ItemsReturned | int | Không |  |  |
| 10 | ItemsRemoved | int | Không |  |  |
| 11 | Error | nvarchar(500) | Có |  |  |
| 12 | CreatedAt | datetime2 | Không |  |  |
| 13 | UpdatedAt | datetime2 | Không |  |  |

Chỉ mục: Chỉ mục (UserId, CreatedAt).

