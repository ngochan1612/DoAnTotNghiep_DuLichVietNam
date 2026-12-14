using TourV.Domain.Social;

namespace TourV.Application.Common;

/// <summary>Vietnamese messages shown to users. Kept in one place instead of scattered in services.</summary>
public static partial class Messages
{
    public const string ValidationFailed = "Dữ liệu không hợp lệ.";
    public const string UnexpectedError = "Đã có lỗi xảy ra, vui lòng thử lại sau.";
    public const string NotAuthenticated = "Bạn cần đăng nhập để tiếp tục.";
    public const string NoPermission = "Bạn không có quyền thực hiện thao tác này.";

    // Auth
    public const string FullNameRequired = "Vui lòng nhập họ tên.";
    public const string FullNameTooLong = "Họ tên tối đa 100 ký tự.";
    public const string EmailRequired = "Vui lòng nhập email.";
    public const string EmailInvalid = "Email không hợp lệ.";
    public const string PasswordRequired = "Vui lòng nhập mật khẩu.";
    public const string PasswordRule = "Mật khẩu phải có ít nhất 8 ký tự, gồm cả chữ và số.";
    public const string OtpFormat = "Mã xác thực gồm 6 chữ số.";
    public const string RefreshTokenRequired = "Thiếu refresh token.";

    public const string EmailTaken = "Email này đã được sử dụng.";
    public const string RegisterFailed = "Không thể tạo tài khoản. Vui lòng kiểm tra lại thông tin.";
    public const string InvalidCredentials = "Email hoặc mật khẩu không đúng.";
    public const string AccountLocked = "Tài khoản tạm thời bị khóa do đăng nhập sai nhiều lần. Vui lòng thử lại sau ít phút.";
    public const string EmailNotConfirmed = "Email chưa được xác thực. Vui lòng nhập mã đã gửi tới email của bạn.";
    public const string SessionExpired = "Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.";

    public const string OtpInvalid = "Mã xác thực không đúng.";
    public const string OtpExpired = "Mã xác thực đã hết hạn. Vui lòng yêu cầu mã mới.";
    public const string OtpTooManyAttempts = "Bạn đã nhập sai quá nhiều lần. Vui lòng yêu cầu mã mới.";
    public static string OtpResendWait(int seconds) => $"Vui lòng chờ {seconds} giây trước khi gửi lại mã.";

    public const string EmailSendFailed = "Không gửi được email chứa mã xác thực. Vui lòng thử lại sau ít phút.";
    public const string OtpEmailSubject = "Mã xác thực TourV";
    public static string OtpEmailBody(string fullName, string code, int minutes) =>
        $"Xin chào {fullName},\n\nMã xác thực tài khoản TourV của bạn là: {code}\n" +
        $"Mã có hiệu lực trong {minutes} phút. Không chia sẻ mã này cho bất kỳ ai.\n\nTourV";

    public const string InvalidCursor = "Tham số phân trang không hợp lệ.";

    // Places (DD01-DD05, QT04)
    public const string PlaceNotFound = "Không tìm thấy địa điểm.";
    public const string PlaceNameRequired = "Vui lòng nhập tên địa điểm.";
    public static string PlaceNameTooLong(int max) => $"Tên địa điểm tối đa {max} ký tự.";
    public static string TextTooLong(string field, int max) => $"{field} tối đa {max} ký tự.";
    public const string CategoryRequired = "Vui lòng chọn danh mục.";
    public const string CategoryNotFound = "Danh mục không tồn tại.";
    public const string ProvinceNotFound = "Tỉnh/thành không tồn tại.";
    public const string ProvinceRequired = "Không xác định được tỉnh/thành từ vị trí này. Vui lòng chọn tỉnh/thành.";
    public const string ProvinceNotLocated = "Vị trí này không thuộc tỉnh/thành nào của Việt Nam.";
    public const string CoordinatesInvalid = "Tọa độ không hợp lệ.";
    public const string CoordinatesPair = "Cần gửi cả vĩ độ và kinh độ.";
    public const string RadiusNeedsLocation = "Lọc theo bán kính cần vị trí hiện tại.";
    public static string RadiusRange(double min, double max) => $"Bán kính phải từ {min:0.#} đến {max:0} km.";
    public static string PageSizeRange(int max) => $"Số kết quả mỗi trang từ 1 đến {max}.";
    public const string MapBoundsInvalid = "Vùng bản đồ không hợp lệ.";
    public const string OpeningHoursInvalid = "Giờ mở cửa không đúng định dạng (ví dụ: Mo-Fr 08:00-17:00; Sa 08:00-12:00).";
    public const string PlaceDuplicate = "Địa điểm này có vẻ đã tồn tại (cùng tên, cách dưới 100 m).";
    public static string TooManyPendingProposals(int max) => $"Bạn đang có {max} đề xuất chờ duyệt. Vui lòng chờ quản trị viên xử lý trước khi đề xuất thêm.";
    public const string PlaceNotReviewable = "Chỉ đánh giá được địa điểm đã được duyệt.";
    public const string RatingRange = "Số sao từ 1 đến 5.";
    public const string ReviewConflict = "Đánh giá của bạn vừa được lưu ở một yêu cầu khác. Vui lòng tải lại.";
    public const string ReviewNotFound = "Bạn chưa đánh giá địa điểm này.";
    public const string RejectNoteRequired = "Vui lòng nhập lý do từ chối.";
    public const string WeatherUnavailable = "Chưa lấy được thông tin thời tiết.";
    public const string CategoryInUse = "Không thể xóa danh mục đang có địa điểm.";
    public const string CategoryCodeTaken = "Mã danh mục đã tồn tại.";
    public const string CategoryNameRequired = "Vui lòng nhập tên danh mục.";
    public const string CategoryCodeRequired = "Vui lòng nhập mã danh mục.";
    public const string CategoryCodeFormat = "Mã chỉ gồm chữ thường không dấu, số và dấu gạch ngang (2–50 ký tự).";
    public const string ImageUrlInvalid = "Đường dẫn ảnh không hợp lệ (cần bắt đầu bằng https://).";

    // Account (TK02-TK06)
    public const string PasswordResetSubject = "Đặt lại mật khẩu TourV";
    public static string PasswordResetBody(string fullName, string code, int minutes) =>
        $"Xin chào {fullName},\n\nMã đặt lại mật khẩu TourV của bạn là: {code}\n" +
        $"Mã có hiệu lực trong {minutes} phút. Nếu bạn không yêu cầu đặt lại mật khẩu, hãy bỏ qua email này.\n\nTourV";
    public const string CurrentPasswordWrong = "Mật khẩu hiện tại không đúng.";
    public const string NewPasswordSame = "Mật khẩu mới phải khác mật khẩu hiện tại.";
    public const string PasswordChanged = "Đã đổi mật khẩu.";
    public static string InterestsMinimum(int min) => $"Vui lòng chọn ít nhất {min} sở thích.";
    public const string TagNotFound = "Sở thích không hợp lệ.";
    public const string BioTooLong = "Giới thiệu tối đa 500 ký tự.";
    public const string LodgingMaxPriceInvalid = "Giá phòng tối đa không hợp lệ.";
    public const string MobilePhoneInvalid = "Số điện thoại không hợp lệ. Nhập số di động Việt Nam 10 số, ví dụ 0912 345 678.";
    public const string AccountDeleted = "Tài khoản này đã bị xóa.";
    public const string GoogleNotConfigured = "Đăng nhập Google chưa được cấu hình trên máy chủ.";
    public const string GoogleTokenInvalid = "Không xác thực được tài khoản Google. Vui lòng thử lại.";
    public const string DeleteAccountPasswordRequired = "Vui lòng nhập mật khẩu để xác nhận xóa tài khoản.";
    public const string UserNotFound = "Không tìm thấy người dùng.";

    // Media
    public const string ImageRequired = "Vui lòng chọn ảnh.";
    public static string ImageTooLarge(int mb) => $"Ảnh tối đa {mb} MB.";
    public const string ImageFormat = "Chỉ hỗ trợ ảnh JPEG, PNG, WebP hoặc GIF.";
    public const string ImageUnreadable = "Không đọc được tệp ảnh.";

    // Social (XH01-XH07)
    public const string PostNotFound = "Không tìm thấy bài viết.";
    public const string PostContentRequired = "Vui lòng nhập nội dung bài viết.";
    public static string PostContentTooLong(int max) => $"Nội dung tối đa {max} ký tự.";
    public const string PostNeedsPlace = "Bài viết phải gắn ít nhất 1 địa điểm.";
    public static string PostTooManyPlaces(int max) => $"Bài viết gắn tối đa {max} địa điểm.";
    public static string PostTooManyImages(int max) => $"Bài viết có tối đa {max} ảnh.";
    public const string PostPlaceNotApproved = "Chỉ gắn được địa điểm đã được duyệt.";
    public const string PostImageInvalid = "Ảnh không hợp lệ, vui lòng tải ảnh lên lại.";
    public const string CommentNotFound = "Không tìm thấy bình luận.";
    public const string CommentRequired = "Vui lòng nhập bình luận.";
    public static string CommentTooLong(int max) => $"Bình luận tối đa {max} ký tự.";
    public const string CannotFollowSelf = "Bạn không thể tự theo dõi chính mình.";
    public const string CannotShareOwnPost = "Bạn không thể chia sẻ lại bài viết của chính mình.";
    public const string ReportDuplicate = "Bạn đã báo cáo nội dung này, quản trị viên đang xem xét.";
    public const string ReportTargetNotFound = "Nội dung cần báo cáo không tồn tại.";
    public const string ReportDetailsRequired = "Vui lòng mô tả vi phạm khi chọn lý do Khác.";
    public const string NotYourContent = "Bạn chỉ có thể sửa hoặc xóa nội dung của mình.";

    // Journal (ST01-ST04)
    public const string CollectionNotFound = "Không tìm thấy bộ sưu tập.";
    public const string CollectionNameRequired = "Vui lòng nhập tên bộ sưu tập.";
    public static string CheckInTooFar(double meters, double max) =>
        $"Bạn đang cách địa điểm khoảng {meters:N0} m. Cần ở trong phạm vi {max:N0} m để check-in.";
    public const string CheckInAlreadyToday = "Hôm nay bạn đã check-in địa điểm này rồi.";
    public const string CheckInNotFound = "Không tìm thấy lượt check-in.";
    public const string FootprintPrivate = "Người dùng này không chia sẻ dấu chân.";

    // Itineraries (ST05) and trip groups (NH01, NH02)
    public const string ItineraryNotFound = "Không tìm thấy lịch trình.";
    public const string ItineraryTitleRequired = "Vui lòng nhập tên lịch trình.";
    public static string ItineraryDays(int max) => $"Lịch trình có từ 1 đến {max} ngày.";
    public const string ItineraryDayNotFound = "Không tìm thấy ngày trong lịch trình.";
    public const string ItineraryItemNotFound = "Không tìm thấy điểm đến trong lịch trình.";
    public static string ItineraryDayFull(int max) => $"Mỗi ngày có tối đa {max} điểm đến.";
    public const string ItineraryReorderMismatch = "Danh sách sắp xếp không khớp với các điểm trong ngày.";
    public const string StayMinutesRange = "Thời gian lưu lại từ 5 đến 720 phút.";
    public const string GroupNotFound = "Không tìm thấy nhóm.";
    public const string GroupNameRequired = "Vui lòng nhập tên nhóm.";
    public const string GroupLeaderOnly = "Chỉ trưởng nhóm được thực hiện thao tác này.";
    public const string GroupMemberOnly = "Bạn không phải thành viên của nhóm này.";
    public const string InviteInvalid = "Mã mời không đúng hoặc đã hết hạn.";
    public const string GroupDatesInvalid = "Ngày kết thúc phải sau ngày bắt đầu.";
    public const string CannotRemoveSelf = "Hãy dùng chức năng rời nhóm.";
    public static string InviteHours(int max) => $"Thời hạn mã mời từ 1 đến {max} giờ.";
    public static string NotifyGroupJoined(string actor, string group) => $"{actor} đã tham gia nhóm \"{group}\".";
    public static string NotifyGroupInvited(string actor, string group) => $"{actor} mời bạn tham gia nhóm \"{group}\".";
    public const string GroupInviteFriendsOnly = "Chỉ mời được người đang là bạn bè của bạn.";
    public const string GroupAlreadyMember = "Người này đã ở trong nhóm.";
    public const string GroupInviteClosed = "Lời mời đã hết hạn hoặc đã được trả lời.";
    public static string NotifyGroupItinerary(string actor, string title) => $"{actor} đã tạo lịch trình chung \"{title}\".";

    // Safety (AT01-AT03)
    public static string EmergencyContactsMax(int max) => $"Bạn chỉ có thể thêm tối đa {max} liên hệ khẩn cấp.";
    public const string EmergencyContactTarget = "Vui lòng chọn người dùng TourV hoặc nhập số điện thoại.";
    public const string PhoneInvalid = "Số điện thoại không hợp lệ.";
    public const string EmergencyContactNameRequired = "Vui lòng nhập tên người liên hệ.";
    public const string EmergencyContactDuplicate = "Người này đã có trong danh sách liên hệ khẩn cấp.";
    public const string EmergencyContactNotFound = "Không tìm thấy liên hệ khẩn cấp.";
    public const string SosNotFound = "Không tìm thấy tín hiệu SOS.";
    public const string SosClosed = "Tín hiệu SOS này đã kết thúc.";
    public static string SosSyncTooMany(int max) => $"Mỗi lần gửi tối đa {max} vị trí.";
    public const string SosRecordedAtRequired = "Vị trí đã lưu phải có thời điểm đo.";
    public const string HotlineNotFound = "Không tìm thấy số điện thoại.";
    public const string Hotline112Required = "Không thể ẩn số khẩn cấp chung 112: danh bạ khẩn cấp luôn phải có số này.";
    public const string HotlineDuplicate = "Số điện thoại này đã có trong cùng phạm vi (cùng loại, cùng tỉnh).";
    public const string SystemCategoryCode = "Không thể đổi mã của danh mục hệ thống (đang dùng cho bộ lọc, gợi ý và AI).";
    public const string HotlineReportThanks = "Cảm ơn bạn, quản trị viên sẽ kiểm tra lại số này.";
    public static string SosPushTitle(string name) => $"SOS - {name} cần trợ giúp!";
    public static string NotifySosAcknowledged(string name) => $"{name} đã thấy tín hiệu SOS của bạn.";
    public static string NotifySosResolved(string name) => $"{name} đã báo an toàn.";
    public const string SosReminder = "Chưa ai xác nhận tín hiệu SOS của bạn. Nếu nguy hiểm, hãy gọi ngay 112.";
    public const string SosExpired = "Tín hiệu SOS đã tự kết thúc sau 60 phút.";

    // Recommendations (AI01) and AI itinerary (AI02)
    public const string RecommendNeedArea = "Vui lòng chia sẻ vị trí hoặc chọn tỉnh/thành để nhận gợi ý.";
    public static string ReasonInterests(string tags) => $"Hợp sở thích: {tags}";
    public static string ReasonCategory(string category) => $"Bạn hay đến nơi kiểu {category}";
    public static string ReasonDistance(double km) => $"Cách bạn {km:0.#} km";
    public static string ReasonRating(double rating, int count) => $"Được đánh giá {rating:0.0}/5 ({count} lượt)";
    public static string ReasonSocial(int n) => $"{n} người bạn theo dõi đã đến hoặc thích nơi này";
    public static string ReasonPopular(int checkIns) => $"{checkIns} lượt check-in";
    public static string ReasonSeason(string season) => $"Đang vào mùa: {season}";
    public static string AiRateLimited(int max) => $"Bạn đã dùng gợi ý AI {max} lần trong 1 giờ qua. Vui lòng thử lại sau.";
    public const string AiUnavailable = "Dịch vụ AI đang bận hoặc chưa sẵn sàng. Vui lòng thử lại sau.";
    public const string AiNoValidPlan = "AI chưa tạo được lịch trình hợp lệ. Vui lòng thử lại.";
    public const string AiNotEnoughPlaces = "Tỉnh/thành này chưa có đủ địa điểm để lập lịch trình.";
    public const string SeasonNameRequired = "Vui lòng nhập tên mùa.";
    public const string SeasonProvinceRequired = "Vui lòng chọn tỉnh/thành.";
    public const string SeasonMonths = "Tháng từ 1 đến 12.";
    public const string SeasonUrl = "Đường dẫn phải bắt đầu bằng http:// hoặc https://.";
    public const string SeasonNotFound = "Không tìm thấy mùa du lịch.";
    public const string StatsPeriodInvalid = "Năm phải từ 2000 đến 2100, tháng từ 1 đến 12.";
    public const string SeasonHazardNoFollow = "Mùa thiên tai chỉ để cảnh báo, không theo dõi được.";
    public const string SeasonHazardNoReport = "Mùa thiên tai chỉ để cảnh báo, không nhận báo hiện trạng.";
    public static string SeasonReportDate(int days) => $"Ngày quan sát phải trong {days} ngày gần đây và không ở tương lai.";
    public const string SeasonReportOncePerDay = "Bạn đã báo hiện trạng mùa này cho ngày đó rồi.";
    public static string NotifySeasonStarted(string season) => $"Đã vào mùa: {season}. Xem hiện trạng mới nhất trước khi đi nhé.";
    public static string NotifySeasonPeak(string season) => $"{season} đang vào cao điểm (theo báo cáo mới của người đi).";
    public const string ItineraryNotPublic ="Hãy bật \"Công khai\" cho lịch trình trước khi chia sẻ.";
    public static string ItineraryCopyTitle(string title) => $"Bản sao: {title}";
    public const string VideoRequired ="Vui lòng chọn video.";
    public const string VideoFormat = "Chỉ nhận video MP4 hoặc MOV.";
    public const string VideoUnreadable = "Không đọc được video. Hãy thử video khác (MP4 hoặc MOV).";
    public static string VideoTooLarge(int mb) => $"Video tối đa {mb} MB.";
    public static string VideoTooLong(int seconds) => $"Video tối đa {seconds} giây.";
    public const string PostVideoInvalid = "Video không hợp lệ. Hãy tải video lên qua ứng dụng.";
    public const string AiNoValidPost ="AI chưa viết được gợi ý hợp lệ. Vui lòng thử lại.";
    public const string AiEmptyAnswer = "Trợ lý chưa trả lời được. Bạn thử hỏi lại theo cách khác nhé.";
    public const string ChatNoArea =
        "Hiện TourV chưa có dữ liệu chi tiết về khu vực này, hoặc mình chưa nhận ra nơi bạn nhắc tới. Bạn thử ghi tên một điểm đến " +
        "(ví dụ: Đà Lạt, Hội An, Lục Ngạn) để mình gợi ý các địa điểm có trong TourV nhé.";
    public static string ChatNoDataNearby(string area, string? kinds, string near) =>
        $"Hiện TourV chưa có dữ liệu chi tiết về {(kinds is null ? "" : kinds + " ở ")}khu vực {area}. " +
        $"Một số {kinds ?? "địa điểm"} gần đó có trong TourV: {near}. Bạn bấm vào thẻ bên dưới để xem chi tiết nhé.";
    public static string ChatNoPlacesOfKind(string kinds, string province, string others) =>
        $"Hiện TourV chưa có dữ liệu chi tiết về {kinds} ở {province}, nên mình không muốn gợi ý bừa. Một số địa điểm khác ở {province} có trên TourV: {others}. " +
        "Nếu bạn biết địa điểm hay, hãy đề xuất trong tab Khám phá nhé.";
    public static string ChatNoPlacesInProvince(string province) =>
        $"Hiện TourV chưa có dữ liệu chi tiết về khu vực {province}. Nếu bạn biết địa điểm hay ở đây, hãy đề xuất trong tab Khám phá nhé.";
    public const string ChatMessagesRange ="Cuộc trò chuyện gửi lên phải có từ 1 đến 20 tin nhắn.";
    public const string ChatLastMessageFromUser = "Tin nhắn cuối cùng phải là câu hỏi của bạn.";
    public const string ChatRole = "Vai trò tin nhắn không hợp lệ.";
    public static string ChatMessageLength(int max) => $"Mỗi tin nhắn từ 1 đến {max} ký tự.";
    public static string AiDraftTooLong(int max) => $"Ghi chú gửi cho AI tối đa {max} ký tự.";
    public const string AiBudgetRange = "Ngân sách từ 50.000 đ đến 1.000.000.000 đ.";
    public static string AiPeopleRange(int min, int max) => $"Số người tham gia từ {min} đến {max}.";
    public const string AiDestinationTooLong = "Nơi cụ thể tối đa 100 ký tự.";
    public static string AiNoteTooLong(int max) => $"Ghi chú tối đa {max} ký tự.";
    public const string AiFilledNote = "Hệ thống gợi ý thêm (gần các điểm trong ngày, theo sở thích của bạn).";
    public static string AiDays(int max) => $"Số ngày từ 1 đến {max}.";
    public static string AiDraftTitle(string province, int days) => $"Khám phá {province} {days} ngày";

    // Admin site (QT01-QT05)
    public const string AccountDisabled = "Tài khoản của bạn đã bị khóa do vi phạm quy định cộng đồng.";
    public const string CannotLockSelf = "Không thể tự khóa tài khoản của chính mình.";
    public const string CannotLockAdmin = "Hãy gỡ quyền quản trị trước khi khóa tài khoản này.";
    public const string CannotChangeOwnRole = "Không thể tự gỡ quyền quản trị của chính mình.";
    public const string UserAlreadyDeleted = "Tài khoản này đã bị xóa.";
    public const string UserLockedCannotBeAdmin = "Không thể cấp quyền quản trị cho tài khoản đang bị khóa.";
    public const string NoPendingReports = "Không có báo cáo nào đang chờ cho nội dung này.";
    public const string ContentHiddenPost = "Bài viết của bạn đã bị ẩn vì vi phạm quy định cộng đồng.";
    public const string ContentHiddenComment = "Bình luận của bạn đã bị ẩn vì vi phạm quy định cộng đồng.";
    public const string ContentHiddenReview = "Đánh giá của bạn đã bị gỡ vì vi phạm quy định cộng đồng.";
    public const string ReportResolvedDefault = "Đã ẩn nội dung vi phạm.";
    public const string ReportDismissedDefault = "Không vi phạm.";

    // QT08: content management and account warnings
    public const string ContentRestoredPost = "Bài viết của bạn đã được hiển thị lại sau khi quản trị viên xem xét.";
    public const string ContentRestoredComment = "Bình luận của bạn đã được hiển thị lại sau khi quản trị viên xem xét.";
    public const string AdminReviewNotFound = "Không tìm thấy đánh giá.";
    public const string CannotWarnSelf = "Không thể tự cảnh báo tài khoản của chính mình.";
    public const string CannotWarnAdmin = "Không cảnh báo tài khoản quản trị viên.";
    public static string WarningNoteTooLong(int max) => $"Nội dung cảnh báo tối đa {max} ký tự.";
    public static string AccountWarned(ReportReason reason, string? note) =>
        $"Tài khoản của bạn bị cảnh báo vì {ReasonText(reason).ToLowerInvariant()}." + (note is null ? "" : $" {note}")
        + " Nếu tiếp tục vi phạm quy định cộng đồng, tài khoản có thể bị khóa.";

    /// <summary>Vietnamese name of a report reason (XH06), shared by the admin site and the warning notification.</summary>
    public static string ReasonText(ReportReason r) => r switch
    {
        ReportReason.Spam => "Spam",
        ReportReason.Inappropriate => "Nội dung không phù hợp",
        ReportReason.Harassment => "Quấy rối",
        ReportReason.FalseInformation => "Thông tin sai sự thật",
        ReportReason.Scam => "Lừa đảo",
        _ => "Vi phạm khác",
    };
    public const string PriceAlreadyModerated = "Báo giá này đã được xử lý.";
    public const string HotlineNameRequired = "Vui lòng nhập tên.";
    public const string HotlineNumberInvalid = "Số điện thoại không hợp lệ (3–20 ký tự: chữ số, khoảng trắng, dấu chấm hoặc gạch ngang).";
    public const string HotlineProvinceRequired = "Đường dây nóng du lịch phải gắn với một tỉnh/thành.";
    public const string HotlineNationalNoProvince = "Số khẩn cấp quốc gia không gắn với tỉnh/thành.";
    public const string HotlineSourceInvalid = "Nguồn phải là đường dẫn http(s) hợp lệ.";
    public const string HotlineReportNotFound = "Không tìm thấy báo cáo số sai.";

    // Community prices (PR) and ideal time (TI)
    public static string PriceNeedsProof(double max) => $"Cần chia sẻ vị trí trong phạm vi {max:N0} m quanh địa điểm hoặc đính kèm ảnh hóa đơn.";
    public const string PriceItemNameRequired = "Vui lòng nhập tên món/dịch vụ.";
    public const string PriceInvalid = "Giá phải lớn hơn 0.";
    public const string PriceDateInvalid = "Ngày trả tiền không được ở tương lai hoặc quá 6 tháng.";
    public const string PriceUnusual = "Giá cao bất thường so với mặt bằng do cộng đồng báo cáo.";
    public static string PriceFlagReason(double factor) => $"Lệch hơn {factor:0.#} lần so với giá trung vị.";
    public const string PriceReportNotFound = "Không tìm thấy báo giá.";

    // Notification texts (shown in the app and in push notifications)
    public static string NotifyReaction(string actor, Reaction reaction) => reaction == Reaction.Like
        ? $"{actor} đã thích bài viết của bạn."
        : $"{actor} đã bày tỏ cảm xúc {ReactionLabel(reaction)} về bài viết của bạn.";

    /// <summary>XH03: emoji and name of a reaction, the same as in the app.</summary>
    public static string ReactionLabel(Reaction reaction) => reaction switch
    {
        Reaction.Love => "❤️ Yêu thích",
        Reaction.Curious => "🤔 Tò mò",
        Reaction.Surprised => "😮 Bất ngờ",
        Reaction.Angry => "😡 Phẫn nộ",
        Reaction.Sad => "😢 Tiếc nuối",
        _ => "👍 Thích",
    };

    public const string InvalidReaction = "Cảm xúc không hợp lệ.";
    public static string NotifyComment(string actor) => $"{actor} đã bình luận bài viết của bạn.";
    public static string NotifyReply(string actor) => $"{actor} đã trả lời bình luận của bạn.";
    public static string NotifyFollow(string actor) => $"{actor} đã bắt đầu theo dõi bạn.";
    public static string NotifyFriendRequest(string actor) => $"{actor} đã gửi lời mời kết bạn.";
    public static string NotifyFriendAccepted(string actor) => $"{actor} đã chấp nhận lời mời kết bạn. Hai bạn đã là bạn bè.";
    public const string PlaceInfoAlreadyReported = "Bạn đã báo sai mục này của địa điểm; quản trị viên đang kiểm tra.";
    public const string PlaceInfoReportNotFound = "Không tìm thấy báo cáo.";
    public const string PlaceInfoDetailsRequired = "Hãy mô tả thông tin nào bị sai.";
    public const string SafetyTimerAlreadyActive = "Bạn đang có một hẹn giờ an toàn. Hãy kết thúc hoặc gia hạn nó.";
    public const string SafetyTimerNotFound = "Không tìm thấy hẹn giờ an toàn đang chạy.";
    public const string SafetyTimerNoteRequired = "Hãy ghi bạn đi đâu, với ai.";
    public static string SafetyTimerDuration(int minMinutes, int maxHours) => $"Thời gian từ {minMinutes} phút đến {maxHours} giờ.";
    public static string SafetyTimerReminder(int graceMinutes) =>
        $"Đã đến giờ hẹn an toàn. Bạn ổn chứ? Bấm \"Tôi đã an toàn\" hoặc gia hạn; sau {graceMinutes} phút, người thân và nhóm của bạn sẽ được báo.";
    public static string SafetyTimerOverdue(string name, string note, string dueLocal, string? mapLink) =>
        $"{name} chưa xác nhận an toàn sau giờ hẹn ({dueLocal}): \"{note}\"." + (mapLink is null ? "" : $" Vị trí lúc bắt đầu: {mapLink}") +
        " Hãy liên lạc ngay; nếu không được, gọi 112.";
    public const string SafetyTimerOverdueSelf = "Người thân và nhóm của bạn vừa được báo vì bạn chưa xác nhận an toàn. Bấm \"Tôi đã an toàn\" nếu bạn ổn.";
    public static string SafetyTimerSafe(string name) => $"{name} đã xác nhận an toàn.";
    public const string CannotBlockSelf = "Bạn không thể tự chặn chính mình.";
    public const string UserBlockedAction = "Không thể thực hiện vì một trong hai người đã chặn người kia.";
    public const string CannotFriendSelf = "Bạn không thể tự kết bạn với chính mình.";
    public static string TooManyFriendRequests(int max) => $"Bạn đang có {max} lời mời kết bạn chưa được trả lời. Hãy chờ hoặc hủy bớt.";
    public static string NotifyShare(string actor) => $"{actor} đã chia sẻ bài viết của bạn.";
    public static string NotifyProposalApproved(string place) => $"Địa điểm \"{place}\" bạn đề xuất đã được duyệt.";
    public static string NotifyProposalRejected(string place) => $"Địa điểm \"{place}\" bạn đề xuất chưa được duyệt.";
    public const string PushTitle = "TourV";
}
