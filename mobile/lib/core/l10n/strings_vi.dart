/// Chuỗi giao diện tiếng Việt, đặt tập trung một chỗ.
abstract final class S {
  static const appName = 'TourV';
  static const appTagline = 'Mạng xã hội chia sẻ địa điểm du lịch Việt Nam';

  // Chung
  static const loading = 'Đang tải...';
  static const retry = 'Thử lại';
  static const networkError = 'Không kết nối được máy chủ. Vui lòng kiểm tra mạng và thử lại.';
  static const timeoutError = 'Máy chủ phản hồi quá lâu. Vui lòng thử lại.';
  static const unknownError = 'Đã có lỗi xảy ra, vui lòng thử lại sau.';
  static const errorTitle = 'Chưa tải được dữ liệu';
  static const errorOfflineTitle = 'Bạn đang ngoại tuyến';
  static const sessionExpired = 'Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.';
  static const comingSoon = 'Chức năng đang được xây dựng';

  // Đăng nhập / đăng ký
  static const login = 'Đăng nhập';
  static const logout = 'Đăng xuất';
  static const register = 'Đăng ký';
  static const createAccount = 'Tạo tài khoản';
  static const noAccount = 'Chưa có tài khoản?';
  static const haveAccount = 'Đã có tài khoản?';
  static const continueAsGuest = 'Tiếp tục với tư cách khách';
  static const loginWithGoogle = 'Đăng nhập với Google';
  static const googleSignInFailed = 'Không đăng nhập được bằng Google. Vui lòng thử lại.';
  static const guest = 'Khách';
  static const guestHint = 'Đăng nhập để đăng bài, check-in, lập lịch trình và dùng SOS.';
  static const fullName = 'Họ và tên';
  static const email = 'Email';
  static const password = 'Mật khẩu';
  static const confirmPassword = 'Nhập lại mật khẩu';

  static const fullNameRequired = 'Vui lòng nhập họ tên';
  static const emailRequired = 'Vui lòng nhập email';
  static const emailInvalid = 'Email không hợp lệ';
  static const passwordRequired = 'Vui lòng nhập mật khẩu';
  static const passwordRule = 'Ít nhất 8 ký tự, gồm cả chữ và số';
  static const passwordMismatch = 'Mật khẩu nhập lại không khớp';

  // Xác thực email (TK01)
  static const verifyEmailTitle = 'Xác thực email';
  static String verifyEmailHint(String email) => 'Nhập mã 6 số đã gửi tới $email';
  static const otpCode = 'Mã xác thực';
  static const otpRule = 'Mã gồm 6 chữ số';
  static const verify = 'Xác thực';
  static const resendCode = 'Gửi lại mã';
  static String resendIn(int s) => 'Gửi lại mã sau ${s}s';
  static const codeSent = 'Đã gửi mã mới, vui lòng kiểm tra email.';

  // Tab chính
  static const tabFeed = 'Bảng tin';
  static const tabExplore = 'Khám phá';
  static const tabJournal = 'Sổ tay';
  static const tabSafety = 'An toàn';
  static const tabProfile = 'Cá nhân';

  // Chung
  static const cancel = 'Hủy';
  static const save = 'Lưu';
  static const delete = 'Xóa';
  static const close = 'Đóng';
  static const seeAll = 'Xem tất cả';
  static const loginRequiredTitle = 'Cần đăng nhập';
  static const loginRequiredBody = 'Bạn cần đăng nhập để dùng chức năng này.';
  static const goToLogin = 'Đăng nhập';

  // Khám phá (DD01, DD02)
  static const searchPlaces = 'Tìm địa điểm, ví dụ: cho ben thanh';
  static const allProvinces = 'Tỉnh/thành';
  static const allCategories = 'Danh mục';
  static const nearMe = 'Gần tôi';
  static String radiusKm(num km) => '${km.toString()} km';
  static const listView = 'Danh sách';
  static const mapView = 'Bản đồ';
  static const noPlaces = 'Không tìm thấy địa điểm phù hợp.';
  static const noPlacesHint = 'Thử bỏ bớt bộ lọc, đổi tỉnh hoặc gõ tên khác (vd: "chợ Đà Lạt", "khách sạn Nha Trang").';
  static const clearFilters = 'Bỏ lọc';
  static const chooseProvince = 'Chọn tỉnh/thành';
  static const chooseCategory = 'Chọn danh mục';
  static const chooseRadius = 'Bán kính tìm quanh vị trí của bạn';
  static const turnOffNearMe = 'Tắt lọc gần tôi';
  static String distance(double km) => km < 1 ? '${(km * 1000).round()} m' : '${km.toStringAsFixed(1)} km';
  static String ratingCount(int n) => n == 0 ? 'Chưa có đánh giá' : '$n đánh giá';
  static const mapNeedsKey = 'Bản đồ cần Google Maps API key (MAPS_API_KEY trong android/local.properties).';
  static String mapTooMany(int n) => 'Đang hiển thị $n địa điểm nổi bật trong vùng này. Phóng to để xem thêm.';
  static const osmCredit = '© OpenStreetMap contributors';

  // Vị trí (chỉ lấy khi người dùng bấm)
  static const locationOff = 'Dịch vụ vị trí đang tắt. Vui lòng bật GPS.';
  static const locationDenied = 'Bạn chưa cho phép TourV dùng vị trí.';
  static const locationDeniedForever = 'Quyền vị trí đã bị chặn. Hãy bật lại trong Cài đặt của máy.';
  static const locationTimeout = 'Không lấy được vị trí GPS. Vui lòng thử lại ở nơi thoáng hơn.';
  static const openSettings = 'Mở cài đặt';
  static const myLocation = 'Vị trí của tôi';
  static const locating = 'Đang lấy vị trí…';

  // Chi tiết địa điểm (DD03)
  static const openingHours = 'Giờ mở cửa';
  static const openNow = 'Đang mở cửa';
  static const closedNow = 'Đang đóng cửa';
  static const allDay = 'Cả ngày';
  static const closed = 'Nghỉ';
  static const alwaysOpen = 'Mở cửa 24/7';
  static const weekdays = ['Thứ Hai', 'Thứ Ba', 'Thứ Tư', 'Thứ Năm', 'Thứ Sáu', 'Thứ Bảy', 'Chủ Nhật'];
  static const directions = 'Chỉ đường';
  static const about = 'Giới thiệu';
  static const address = 'Địa chỉ';
  static const outdoor = 'Ngoài trời';
  static const weather = 'Thời tiết 5 ngày tới';
  static const weatherUnavailable = 'Chưa có thông tin thời tiết.';
  static String rainChance(double p) => 'Mưa ${(p * 100).round()}%';

  /// Lượng mưa dự báo cả ngày, dấu phẩy thập phân: 0 mm, 3,6 mm, 12 mm.
  static String rainAmount(double mm) {
    final v = (mm * 10).round() / 10;
    return '${v == v.roundToDouble() ? v.round() : v.toStringAsFixed(1).replaceAll('.', ',')} mm';
  }

  static String humidity(double h) => 'Độ ẩm ${h.round()}%';

  // Cảnh báo thời tiết cho lịch trình (P2). time: khung dự báo, ví dụ "13:00–16:00".
  static String weatherAlertsBanner(int n) => 'Thời tiết: $n cảnh báo cho các điểm trong 5 ngày tới';
  /// Dòng thời tiết của một điểm trong lịch trình, vd "29°C · Ít mây".
  static String itemWeather(double temperature, String description) {
    final d = description.trim();
    return d.isEmpty ? '${temperature.round()}°C' : '${temperature.round()}°C · ${d[0].toUpperCase()}${d.substring(1)}';
  }
  static String itemWeatherDetail(double? humidity, double? rainMm) => [
        if (humidity != null && humidity > 0) 'Độ ẩm ${humidity.round()}%',
        if (rainMm != null && rainMm > 0) 'Mưa ${rainMm.toStringAsFixed(1).replaceAll('.', ',')} mm',
      ].join(' · ');
  static const noForecastForDay = 'Chưa có dự báo cho ngày này (chỉ xem được 5 ngày tới).';
  static String dayForecast(double min, double max, double p) => 'Dự báo: ${min.round()}°–${max.round()}° · ${rainChance(p)}';
  static String alertRain(double p, String time) => 'Khả năng mưa ${(p * 100).round()}% ($time)';
  static String alertHeavyRain(double mm, String time) => 'Mưa to, khoảng ${rainAmount(mm)} ($time)';
  static String alertThunderstorm(String time) => 'Có dông ($time)';
  static String alertHeat(double c, String time) => 'Nắng nóng ${c.round()}°C ($time)';
  static String drierTime(String time) => 'Gợi ý: đổi sang khoảng $time để tránh mưa';
  static const today = 'Hôm nay';
  static const imageCredit = 'Ảnh: ';
  static const cannotOpenMaps = 'Không mở được ứng dụng bản đồ.';

  // Đánh giá (DD04)
  static const reviews = 'Đánh giá';
  static const writeReview = 'Viết đánh giá';
  static const editReview = 'Sửa đánh giá của bạn';
  static const yourReview = 'Đánh giá của bạn';
  static const reviewHint = 'Chia sẻ trải nghiệm của bạn (không bắt buộc)';
  static const chooseStars = 'Chọn số sao';
  static const reviewSaved = 'Đã lưu đánh giá.';
  static const reviewDeleted = 'Đã xóa đánh giá.';
  static const deleteReviewConfirm = 'Xóa đánh giá của bạn cho địa điểm này?';
  static const noReviews = 'Chưa có đánh giá nào. Hãy là người đầu tiên!';
  static const ratingExplain = 'Điểm hiển thị có tính đến số lượt đánh giá (trung bình Bayes).';

  // Đề xuất địa điểm (DD05)
  static const proposePlace = 'Đề xuất địa điểm';
  static const myProposals = 'Đề xuất của tôi';
  static const placeName = 'Tên địa điểm';
  static const placeNameRequired = 'Vui lòng nhập tên địa điểm';
  static const category = 'Danh mục';
  static const categoryRequired = 'Vui lòng chọn danh mục';
  static const province = 'Tỉnh/thành';
  static const location = 'Vị trí';
  static const pickOnMap = 'Chạm vào bản đồ để chọn vị trí';
  static const useMyLocation = 'Dùng vị trí hiện tại';
  static const locationRequired = 'Vui lòng chọn vị trí của địa điểm';
  static String locatedIn(String province) => 'Thuộc: $province';
  static const provinceNotLocated = 'Không xác định được tỉnh từ vị trí này, vui lòng chọn tỉnh/thành.';
  static const description = 'Mô tả';
  static const openingHoursOptional = 'Giờ mở cửa (không bắt buộc)';
  static const openingHoursHelper = 'Ví dụ: Mo-Su 07:00-22:00 (Mo=Thứ Hai … Su=Chủ Nhật)';
  static const submitProposal = 'Gửi đề xuất';
  static const proposalSent = 'Đã gửi đề xuất. Địa điểm sẽ hiển thị sau khi quản trị viên duyệt.';
  static const noProposals = 'Bạn chưa đề xuất địa điểm nào.';
  static const statusPending = 'Chờ duyệt';
  static const statusApproved = 'Đã duyệt';
  static const statusRejected = 'Bị từ chối';
  static String rejectReason(String r) => 'Lý do: $r';
  static const latLngLabel = 'Tọa độ';

  // Tài khoản (TK03-TK06)
  static const forgotPassword = 'Quên mật khẩu?';
  static const rememberPassword = 'Nhớ mật khẩu';
  static const savePasswordTitle = 'Nhớ mật khẩu?';
  static const savePasswordBody =
      'Lưu email và mật khẩu trên điện thoại này để lần sau đăng nhập nhanh hơn. Mật khẩu được mã hóa trong kho khóa '
      'của máy và không gửi đi đâu. Bạn bỏ chọn "Nhớ mật khẩu" ở màn hình đăng nhập để quên nó.';
  static const savePasswordYes = 'Lưu';
  static const savePasswordNo = 'Không';
  static const resetPasswordTitle = 'Đặt lại mật khẩu';
  static const resetPasswordHint = 'Nhập email đã đăng ký, chúng tôi sẽ gửi mã đặt lại mật khẩu.';
  static const sendCode = 'Gửi mã';
  static const newPassword = 'Mật khẩu mới';
  static const currentPassword = 'Mật khẩu hiện tại';
  static const resetDone = 'Đã đặt lại mật khẩu. Vui lòng đăng nhập lại.';
  static const changePassword = 'Đổi mật khẩu';
  static const passwordChanged = 'Đã đổi mật khẩu. Các thiết bị khác đã được đăng xuất.';
  static const editProfile = 'Sửa hồ sơ';
  static const bio = 'Giới thiệu bản thân';
  static const changeAvatar = 'Đổi ảnh đại diện';
  static const profileSaved = 'Đã lưu hồ sơ.';
  static const phoneOptional = 'Số điện thoại (không bắt buộc)';
  static const phoneHint = '0912 345 678';
  static const phonePrivate = 'Không hiện trên trang cá nhân. Chỉ người nhận SOS của bạn thấy để gọi lại. Đổi số hoặc xóa trong Sửa hồ sơ.';
  static const phoneInvalid = 'Nhập số di động Việt Nam 10 số, ví dụ 0912 345 678.';
  static const interestsTitle = 'Sở thích du lịch';
  static String interestsHint(int min) => 'Chọn ít nhất $min sở thích để TourV gợi ý địa điểm phù hợp với bạn.';
  static String interestsSelected(int n, int min) => 'Đã chọn $n/$min';
  static const continueText = 'Tiếp tục';
  static const privacyTitle = 'Quyền riêng tư';
  static const defaultPostVisibility = 'Ai xem được bài viết mới của bạn';
  static const defaultCheckInVisibility = 'Ai xem được check-in mới của bạn';
  static const footprintVisibility = 'Ai xem được dấu chân và thống kê của bạn';
  static const searchable = 'Cho phép người khác tìm thấy tôi';
  static const visibilityPublic = 'Công khai';
  static const visibilityFollowers = 'Người theo dõi';
  static const visibilityPrivate = 'Chỉ mình tôi';
  static const settings = 'Cài đặt';
  static const deleteAccount = 'Xóa tài khoản';
  static const deleteAccountWarning =
      'Tài khoản và dữ liệu cá nhân (hồ sơ, check-in, bộ sưu tập, liên hệ khẩn cấp...) sẽ bị xóa vĩnh viễn. '
      'Bài viết và bình luận còn lại sẽ hiển thị là "Người dùng đã xóa". Thao tác này không thể hoàn tác.';
  static const confirmDelete = 'Tôi hiểu, xóa tài khoản';
  static const accountDeleted = 'Tài khoản đã được xóa.';
  static const aboutApp = 'Giới thiệu';
  static const aboutText = 'TourV - Mạng xã hội chia sẻ địa điểm du lịch Việt Nam.\nĐồ án tốt nghiệp, Đại học Thủ Dầu Một.';
  static const dataCredits = 'Dữ liệu địa điểm: © OpenStreetMap contributors (ODbL). Ảnh và mô tả: Wikimedia Commons, Wikipedia tiếng Việt (CC BY-SA). '
      'Ảnh minh họa món ăn, quán cà phê, chỗ ở: Wikimedia Commons (CC0, CC BY, CC BY-SA), tác giả ghi ở trang từng địa điểm.';

  // Mạng xã hội (XH01-XH07)
  static const following = 'Đang theo dõi';
  static const explore = 'Khám phá';
  static const newPost = 'Bài viết mới';
  static const post = 'Đăng';
  static const postHint = 'Chia sẻ trải nghiệm của bạn... dùng #hashtag';
  static const tagPlaces = 'Gắn địa điểm';
  static const tagPlacesRequired = 'Bài viết phải gắn ít nhất 1 địa điểm.';
  static const addPhotos = 'Thêm ảnh';
  static String photosCount(int n, int max) => '$n/$max ảnh';
  static const exifNote = 'Thông tin vị trí (GPS) trong ảnh sẽ được xóa trước khi lưu.';

  // XH08: video ngắn
  static const addVideo = 'Thêm video';
  static const videoLimit = 'Tối đa 1 video, 60 giây. Vị trí (GPS) trong video cũng được xóa trước khi lưu.';
  static const videoTooLongLocal = 'Video dài hơn 60 giây. Hãy cắt ngắn rồi thử lại.';
  static const videoUnavailable = 'Không phát được video.';
  static String uploadingVideo(double p) => 'Đang tải video… ${(p * 100).round()}%';
  static String videoDuration(int seconds) => '${seconds ~/ 60}:${(seconds % 60).toString().padLeft(2, '0')}';

  // AI03: AI hỗ trợ viết bài
  static const aiWrite = 'Gợi ý bằng AI';
  static const aiWriting = 'AI đang viết...';
  static const aiWriteNeedsPlace = 'Hãy gắn ít nhất 1 địa điểm để AI gợi ý.';
  static const aiWriteTitle = 'Gợi ý bài viết';
  static const aiWriteNote =
      'AI dựa vào địa điểm đã gắn và nội dung bạn đang viết (không gửi tên, email). Hãy sửa lại cho đúng trải nghiệm của bạn.';
  static const aiWriteHashtags = 'Hashtag (bấm để bỏ chọn)';
  static const useSuggestion = 'Dùng gợi ý';

  // CB01: trợ lý tư vấn du lịch
  static const chatbot = 'Trợ lý du lịch';
  // Menu ⋯ của bài viết (chốt 05/12/2026): hỏi trợ lý về các địa điểm gắn trong bài; chỉ gửi tên địa điểm, không gửi nội dung bài.
  static const askAssistant = 'Hỏi trợ lý TourV';
  static String askAboutPlaces(List<String> names) {
    final shown = names.take(3).toList();
    final list = shown.length == 1 ? shown.first : '${shown.sublist(0, shown.length - 1).join(', ')} và ${shown.last}';
    return 'Kể cho mình về $list: nên đi lúc nào, giá cả ra sao, gần đó có gì hay?';
  }
  static const chatbotIntro = 'Hỏi nhanh: ăn gì, ở đâu, giá bao nhiêu, mấy giờ mở cửa. Trợ lý chỉ gợi ý địa điểm có trong TourV.';
  static const chatWelcome = 'Xin chào! Bạn muốn đi đâu, ăn gì, ở đâu? Hãy hỏi mình nhé.';
  static const chatPrivacy = 'Cuộc trò chuyện chỉ lưu trên máy của bạn. Đừng nhập thông tin cá nhân (số điện thoại, địa chỉ nhà...).';
  static const chatHint = 'Hỏi về du lịch...';
  static const chatThinking = 'Trợ lý đang trả lời...';
  static const chatNew = 'Cuộc trò chuyện mới';
  static const send = 'Gửi';
  static const chatExamples = [
    'Cuối tuần ở Sài Gòn nên đi cà phê ở đâu?',
    'Đi Đà Lạt nên ghé những đâu?',
    'Ở Hà Nội có điểm văn hóa, lịch sử nào hay?',
  ];
  static const uploading = 'Đang tải ảnh lên…';
  static const posted = 'Đã đăng bài.';
  static const emptyFeedFollowing = 'Chưa có bài viết nào. Hãy theo dõi thêm người dùng hoặc xem tab Khám phá.';
  static const emptyFeedExplore = 'Chưa có bài viết công khai nào.';
  static const like = 'Thích';

  /// XH03: tên 6 cảm xúc theo thứ tự trên thanh chọn: 👍 ❤️ 🤔 😮 😡 😢.
  static const reactionLabels = ['Thích', 'Yêu thích', 'Tò mò', 'Bất ngờ', 'Phẫn nộ', 'Tiếc nuối'];
  static const reactHint = 'Nhấn để thích, nhấn giữ để chọn cảm xúc khác';

  /// Lưu bài viết để đọc lại (chỉ mình thấy).
  static const savePost = 'Lưu bài viết';
  static const unsavePost = 'Bỏ lưu';
  static const postSaved = 'Đã lưu bài viết.';
  static const postUnsaved = 'Đã bỏ lưu bài viết.';
  static const savedPosts = 'Bài viết đã lưu';
  static const view = 'Xem';
  static const savedPostsHint = 'Chỉ mình bạn thấy danh sách này';
  static const noSavedPosts = 'Chưa lưu bài viết nào. Bấm biểu tượng 🔖 trên bài viết để lưu lại đọc sau.';
  static const chooseReaction = 'Chọn cảm xúc';
  static String reactionTotal(int n) => '$n lượt bày tỏ cảm xúc';
  static const comment = 'Bình luận';
  static const share = 'Chia sẻ';
  static const comments = 'Bình luận';
  static const writeComment = 'Viết bình luận…';
  static String replyingTo(String name) => 'Đang trả lời $name';
  static const reply = 'Trả lời';
  static const noComments = 'Chưa có bình luận nào.';
  static const deletePost = 'Xóa bài viết';
  static const deletePostConfirm = 'Xóa bài viết này?';
  static const deleteComment = 'Xóa bình luận';
  static const shareHint = 'Thêm lời nhắn (không bắt buộc)';
  static const repost = 'Đăng lại';
  static const shareOutside = 'Chia sẻ qua ứng dụng khác';
  static const shareOnlyPublic = 'Chỉ chia sẻ được bài viết công khai.';
  static String sharePostText({required String author, required String content, required List<String> places, String? weather, String? imageUrl}) =>
      [
        '$author trên TourV:',
        if (content.isNotEmpty) content,
        if (places.isNotEmpty) 'Địa điểm: ${places.join(', ')}',
        if (weather != null) 'Thời tiết lúc đăng: $weather',
        if (imageUrl != null) 'Ảnh: $imageUrl',
      ].join('\n');
  static String sharePostSubject(String author) => 'Bài viết của $author trên TourV';
  static const editPost = 'Chỉnh sửa bài viết';
  static const editPostNote = 'Địa điểm, ảnh và video không đổi được sau khi đăng.';
  static String postAudience(String label) => 'Chế độ: $label';
  static const postAudienceTitle = 'Ai xem được bài viết này?';
  static String postAudienceChanged(String label) => 'Đã đổi chế độ bài viết: $label.';
  static const hidePost = 'Ẩn bài viết';
  static const hidePostHint = 'Chỉ mình bạn xem được';
  static const unhidePost = 'Hiện lại bài viết';
  static const unhidePostHint = 'Chuyển về Công khai';
  static const postHidden = 'Đã ẩn bài viết, chỉ bạn xem được.';
  static const postUnhidden = 'Bài viết đã hiện lại (Công khai).';
  static const postUpdated = 'Đã cập nhật bài viết.';
  static const undo = 'Hoàn tác';
  static const weatherTag = 'Thời tiết';
  static String addWeatherTag(String temperature) => 'Thêm thời tiết: $temperature';
  static String weatherTagHint(String place) => 'Không bắt buộc. Thời tiết hiện tại ở $place, lấy từ dự báo OpenWeather.';
  static String keepWeatherTag(String weather) => 'Giữ thẻ thời tiết ($weather)';
  static String weatherTagTooltip(String temperature, String description) => 'Thời tiết lúc đăng: $temperature, $description';
  static const shared = 'Đã chia sẻ lên trang của bạn.';
  static String sharedBy(String name) => '$name đã chia sẻ';
  static const report = 'Báo cáo vi phạm';
  static const reportReason = 'Lý do báo cáo';
  static const reportDetails = 'Mô tả thêm';
  static const reportSent = 'Đã gửi báo cáo. Cảm ơn bạn!';
  static const reportReasons = ['Spam', 'Nội dung không phù hợp', 'Quấy rối', 'Thông tin sai sự thật', 'Lừa đảo', 'Khác'];
  static const follow = 'Theo dõi';
  static const unfollow = 'Bỏ theo dõi';
  // AT04: hẹn giờ an toàn
  static const safetyTimer = 'Hẹn giờ an toàn';
  static const safetyTimerIntro =
      'Đi một mình, leo núi, đi đêm? Đặt giờ về; nếu quá giờ mà bạn chưa bấm "Tôi đã an toàn", người thân và nhóm của bạn sẽ được báo.';
  static const startSafetyTimer = 'Đặt hẹn giờ';
  static const safetyTimerNote = 'Bạn đi đâu, với ai?';
  static const safetyTimerDuration = 'Về trong khoảng';
  static String hoursLabel(int minutes) =>
      minutes < 60 ? '$minutes phút' : (minutes % 60 == 0 ? '${minutes ~/ 60} giờ' : '${minutes ~/ 60} giờ ${minutes % 60} phút');
  static const shareStartLocation = 'Gửi kèm vị trí hiện tại (chỉ dùng khi báo người thân)';
  static String safetyTimerDue(String time) => 'Hẹn về trước $time';
  static const imSafe = 'Tôi đã an toàn';
  static const extend30 = 'Thêm 30 phút';
  static const safetyTimerOverdue = 'Đã quá giờ hẹn: người thân và nhóm của bạn đã được báo.';
  static const safetyTimerSafeDone = 'Đã xác nhận an toàn.';

  // XH09: chặn người dùng
  static const block = 'Chặn';
  static const unblock = 'Bỏ chặn';
  static String blockConfirm(String name) =>
      'Chặn $name? Hai bạn sẽ không thấy bài viết, bình luận của nhau; $name không tìm thấy và không xem được trang của bạn. Theo dõi và kết bạn giữa hai người sẽ bị gỡ.';
  static const blockedBanner = 'Bạn đã chặn người này.';
  static const blockedUsers = 'Người đã chặn';
  static const noBlockedUsers = 'Bạn chưa chặn ai.';
  static const blockedDone = 'Đã chặn.';
  static const unblockedDone = 'Đã bỏ chặn.';

  // DD06: báo sai thông tin địa điểm
  static const reportPlaceInfo = 'Báo sai thông tin';
  static const reportPlaceInfoTitle = 'Thông tin nào bị sai?';
  static const placeInfoFields = ['Tên', 'Địa chỉ', 'Vị trí trên bản đồ', 'Giờ mở cửa', 'Danh mục', 'Đã đóng cửa'];
  static const placeInfoOther = 'Khác';
  static const placeInfoDetails = 'Mô tả (ví dụ: giờ đúng là 7:00–21:00)';
  static const placeInfoSent = 'Cảm ơn bạn! Quản trị viên sẽ kiểm tra và sửa.';
  static const noPlacePhoto = 'Chưa có ảnh';
  // Ảnh bìa địa điểm (chốt 04/12/2026)
  // AI02: ghi chú và sửa bản nháp (chốt 04/12/2026)
  static const aiNote = 'Ghi chú (không bắt buộc)';
  static const aiNoteHint = 'VD: Ngày 1 đi Chợ Bến Thành, ngày 2 đi Địa đạo Củ Chi';
  static const aiNoteHelper = 'Ghi tên địa điểm và ngày muốn đến (ngày 1, ngày cuối, 12/12...). Không ghi số điện thoại, email.';
  static const placeSuggestTitle = 'Địa điểm có trong TourV (bấm để dùng đúng tên):';
  static String aiNotePlace(String name, int? day) => day == null ? name : '$name (ngày $day)';
  static String aiNotePlaces(String list) => 'Theo ghi chú: $list.';
  static const aiNoteNoPlace = 'Không thấy tên địa điểm nào của TourV trong ghi chú; AI vẫn tham khảo ghi chú của bạn.';
  static const aiReorderHint = 'Muốn đổi thứ tự: giữ ≡ rồi kéo; bấm ⋮ để chuyển điểm sang ngày khác. '
      'Giờ đến được ước tính lại (quãng đường × 1,3, 25 km/h).';
  static const aiItemMenu = 'Chuyển ngày hoặc bỏ';
  static String aiMoveToDay(int day) => 'Chuyển sang Ngày $day';
  static const aiRemoveItem = 'Bỏ khỏi lịch trình';
  static const aiDragToReorder = 'Kéo để đổi thứ tự';
  static const aiDayEmpty = 'Chưa có điểm nào trong ngày này.';
  static const coverIllustration = 'Ảnh minh họa';
  static const coverFromPost = 'Ảnh từ bài viết';
  static String illustrationCredit(String attribution) =>
      'Ảnh minh họa theo loại địa điểm, không chụp tại đây. Nguồn: $attribution';
  static const postCoverCredit = 'Ảnh bìa lấy từ một bài viết công khai về địa điểm này.';

  // XH10: kết bạn hai chiều
  static const friends = 'Bạn bè';
  static const addFriend = 'Kết bạn';
  static const friendRequestSent = 'Đã gửi lời mời';
  static const acceptFriend = 'Chấp nhận kết bạn';
  static const accept = 'Chấp nhận';
  static const confirm = 'Đồng ý';
  static const decline = 'Từ chối';
  static const unfriend = 'Hủy kết bạn';
  static const cancelFriendRequest = 'Hủy lời mời kết bạn';
  static String cancelFriendRequestConfirm(String name) => 'Hủy lời mời kết bạn đã gửi cho $name?';
  static String unfriendConfirm(String name) => 'Hủy kết bạn với $name? Việc theo dõi giữa hai bạn vẫn giữ nguyên.';
  static String friendRequestFrom(String name) => '$name đã gửi lời mời kết bạn cho bạn.';
  static const friendRequests = 'Lời mời kết bạn';
  static const friendRequestsReceived = 'Lời mời đã nhận';
  static const friendRequestsSent = 'Lời mời đã gửi';
  static const noFriendRequests = 'Chưa có lời mời kết bạn nào.';
  static const noFriends = 'Chưa có bạn bè.';
  static const followers = 'Người theo dõi';
  static const followingCount = 'Đang theo dõi';
  static const posts = 'Bài viết';
  static const noPosts = 'Chưa có bài viết nào.';
  // Hàng ngang trên trang cá nhân: Bài viết | Bài đăng lại | Bộ sưu tập (bộ sưu tập chỉ hiện trên trang của chính mình).
  static const reposts = 'Bài đăng lại';
  static const noReposts = 'Chưa có bài đăng lại nào.';
  static const noRepostsMine = 'Bạn chưa đăng lại bài viết nào. Bấm Chia sẻ dưới một bài viết để đăng lại lên trang cá nhân.';
  static const removeRepost = 'Gỡ bài đăng lại';
  static const removeRepostConfirm = 'Gỡ bài này khỏi trang cá nhân của bạn? Bài gốc vẫn còn.';
  static const repostRemoved = 'Đã gỡ bài đăng lại.';
  static const collectionsOnlyYou = 'Chỉ bạn thấy bộ sưu tập của mình.';
  static const search = 'Tìm kiếm';
  static const searchHint = 'Tìm người dùng, #hashtag hoặc địa điểm';
  static const searchPlacesSection = 'Địa điểm';
  static const searchNoResultsHint = 'Thử gõ tên khác, bỏ dấu, hoặc tìm địa điểm ở tab Khám phá.';
  static const users = 'Người dùng';
  static const hashtags = 'Hashtag';
  static String hashtagPosts(int n) => '$n bài viết';
  static const noResults = 'Không có kết quả.';
  static const notifications = 'Thông báo';
  static const markAllRead = 'Đánh dấu đã đọc';
  static const noNotifications = 'Chưa có thông báo nào.';
  static const postsAtPlace = 'Bài viết về địa điểm này';
  static String timeAgo(Duration d) => d.inMinutes < 1
      ? 'Vừa xong'
      : d.inHours < 1
          ? '${d.inMinutes} phút'
          : d.inDays < 1
              ? '${d.inHours} giờ'
              : d.inDays < 7
                  ? '${d.inDays} ngày'
                  : '';

  // Sổ tay (ST01-ST04)
  static const visited = 'Đã đến';
  static const checkIn = 'Check-in';
  static const checkedInToday = 'Đã check-in hôm nay';
  static String checkInDone(String place) => 'Đã check-in tại $place!';
  static String visitsCount(int n) => 'Bạn đã đến $n lần';
  static const save2 = 'Lưu';
  static const saveToCollection = 'Lưu vào bộ sưu tập';
  static const newCollection = 'Bộ sưu tập mới';
  static const collectionName = 'Tên bộ sưu tập';
  static const privateNote = 'Ghi chú riêng (chỉ bạn thấy)';
  static const savedToCollection = 'Đã lưu vào bộ sưu tập.';
  static const removedFromCollection = 'Đã bỏ khỏi bộ sưu tập.';
  static const footprints = 'Dấu chân';
  static const timeline = 'Dòng thời gian';
  static const collections = 'Bộ sưu tập';
  static const stats = 'Thống kê';
  static String footprintSummary(int provinces, int places, int checkins) =>
      '$provinces tỉnh/thành · $places địa điểm · $checkins lượt check-in';
  static const noFootprints = 'Chưa có dấu chân nào. Hãy check-in khi bạn đến một địa điểm!';
  static const noCollections = 'Chưa có bộ sưu tập nào.';
  static const emptyCollection = 'Bộ sưu tập trống. Lưu địa điểm từ trang chi tiết địa điểm.';
  static const deleteCollection = 'Xóa bộ sưu tập';
  static const deleteCheckIn = 'Xóa lượt check-in này?';
  static String placesCount(int n) => '$n địa điểm';
  static const checkInsLabel = 'Check-in';
  static const placesLabel = 'Địa điểm';
  static const provincesLabel = 'Tỉnh/thành';
  static const newPlacesLabel = 'Nơi mới';
  static const byCategory = 'Theo danh mục';
  static const topProvinces = 'Tỉnh/thành đến nhiều nhất';
  static const months = ['T1', 'T2', 'T3', 'T4', 'T5', 'T6', 'T7', 'T8', 'T9', 'T10', 'T11', 'T12'];
  static String monthTitle(int m, int y) => 'Tháng $m/$y';
  static String yearTitle(int y) => 'Năm $y';
  static String allTime(int places, int provinces) => 'Tổng cộng: $places địa điểm ở $provinces tỉnh/thành';
  static const journalLogin = 'Đăng nhập để lưu bộ sưu tập, check-in và xem dấu chân của bạn.';

  // Lịch trình (ST05) và nhóm (NH01, NH02)
  static const itineraries = 'Lịch trình';
  static const groups = 'Nhóm';
  static const newItinerary = 'Lịch trình mới';
  static const itineraryTitle = 'Tên lịch trình';
  static const startDate = 'Ngày bắt đầu';
  static const endDate = 'Ngày kết thúc';
  static const dayCount = 'Số ngày';
  static const plannedEndDate = 'Dự kiến kết thúc';
  static String tripLength(int days, int max) => '$days ngày (tối đa $max ngày)';
  static String dayLabel(int n) => 'Ngày $n';
  static String daysAndPlaces(int days, int places) => '$days ngày · $places điểm';
  static const noItineraries = 'Chưa có lịch trình nào.';
  // Chú thích biểu tượng trên danh sách lịch trình
  static const itineraryManual = 'Thủ công';
  static const itineraryByAi = 'AI đề xuất';
  static const addPlace = 'Thêm điểm đến';
  static const addDay = 'Thêm ngày';
  static const deleteDay = 'Xóa ngày này';
  static const optimize = 'Tối ưu thứ tự';
  static const optimizeTitle = 'Thứ tự đề xuất';
  static String kmBeforeAfter(double before, double after) =>
      '${before.toStringAsFixed(1)} km → ${after.toStringAsFixed(1)} km';
  static String saved(double km, double percent) => 'Tiết kiệm ${km.toStringAsFixed(1)} km (${percent.toStringAsFixed(0)}%)';
  static const alreadyOptimal = 'Thứ tự hiện tại đã tốt nhất.';
  static const apply = 'Áp dụng';
  static const optimizeApplied = 'Đã sắp xếp lại và đặt giờ cho các điểm.';
  static const needTwoPlaces = 'Cần ít nhất 2 điểm để tối ưu.';
  static String waitMinutes(int m) => 'chờ mở cửa $m phút';
  static const editItem = 'Sửa điểm đến';
  static const plannedTime = 'Giờ dự kiến';
  static const stayMinutes = 'Thời gian lưu lại (phút)';
  static const moveToDay = 'Chuyển sang ngày';
  static const note = 'Ghi chú';
  static const emptyDay = 'Chưa có điểm đến. Bấm "Thêm điểm đến".';
  static const deleteItinerary = 'Xóa lịch trình';

  // P2 phân hệ Mùa (MU01-MU06)
  static const seasons = 'Mùa du lịch';
  static const seasonsOpen = 'Xem lịch mùa du lịch';
  static const seasonMap = 'Bản đồ mùa';
  static const seasonsFollowing = 'Đang theo dõi';
  static const seasonsThisMonth = 'Theo tháng';
  static String monthLabel(int m) => 'Tháng $m';
  static String seasonMonths(int s, int e) => s == e ? 'Tháng $s' : 'Tháng $s – $e';
  static const inSeasonNow = 'Đang vào mùa';
  static String startsIn(int months) => months == 0 ? 'Bắt đầu tháng này' : 'Còn $months tháng nữa';
  static const seasonKinds = ['Thiên nhiên', 'Mùa hoa', 'Mùa vụ', 'Lễ hội', 'Ẩm thực', '', '', '', '', 'Thiên tai'];
  static const seasonStatuses = ['Chưa vào mùa', 'Bắt đầu', 'Cao điểm', 'Sắp hết', 'Đã hết'];
  static const followSeason = 'Theo dõi mùa';
  static const followingSeason = 'Đang theo dõi';
  static const unfollowSeason = 'Bỏ theo dõi mùa';
  static const currentMonth = 'Tháng hiện tại';
  static const followSeasonHint = 'Bấm chuông để nhận thông báo khi vào mùa và khi vào cao điểm.';
  static const reportSeason = 'Báo hiện trạng';
  static const reportSeasonTitle = 'Hôm nay ở đó thế nào?';
  static const reportNote = 'Ghi chú (không bắt buộc)';
  static const seasonReportSent = 'Cảm ơn bạn đã báo hiện trạng!';
  static const seasonTips = 'Kinh nghiệm';
  static const seasonSource = 'Nguồn';
  static const seasonUnverified = 'Thông tin mùa đang chờ quản trị viên kiểm tra với nguồn.';
  static const seasonPlaces = 'Địa điểm gợi ý trong mùa';
  static const hazardPlaces = 'Địa điểm trong vùng ảnh hưởng';
  static const noSeasonPlaces = 'Chưa có địa điểm gợi ý cho mùa này.';
  static const seasonReports = 'Hiện trạng cộng đồng';
  static const reportSeasonHint = 'Bạn đang ở đó? Báo cho mọi người: Chưa vào mùa, Bắt đầu, Cao điểm, Sắp hết hay Đã hết.';
  static const seasonCoverCredit = 'Ảnh: Wikimedia Commons';
  static const noSeasonReports = 'Chưa có ai báo hiện trạng. Bạn đang ở đó? Hãy báo cho mọi người.';
  static const noSeasons = 'Chưa có mùa nào trong tháng này.';
  static const noFollowedSeasons = 'Bạn chưa theo dõi mùa nào.';
  static String seasonFollowers(int n) => '$n người theo dõi';
  static String currentStatus(String status) => 'Hiện trạng: $status';
  static const placeSeasons = 'Mùa đẹp ở đây';
  static String hazardWarning(String name, String months) => '$name ($months): theo dõi tin thời tiết, bão lũ trước khi đi.';

  // ST06: chia sẻ, sao chép lịch trình
  static const makePublic = 'Công khai lịch trình';
  static const makePrivate = 'Chuyển về riêng tư';
  static const itineraryNowPublic = 'Lịch trình đã công khai: mọi người xem và sao chép được.';
  static const itineraryNowPrivate = 'Lịch trình chỉ còn bạn (và nhóm) xem được.';
  static const shareToFeed = 'Chia sẻ lên bảng tin';
  static const shareMakesPublic = 'Để mọi người mở được lịch trình, nó sẽ được chuyển sang công khai. Tiếp tục?';
  static const copyItinerary = 'Sao chép về lịch trình của tôi';
  static const copyStartDate = 'Ngày bắt đầu của bản sao';
  static const itineraryCopied = 'Đã sao chép vào lịch trình của bạn.';
  static const publicItineraries = 'Lịch trình công khai';
  static const noPublicItineraries = 'Chưa có lịch trình công khai.';

  // LT01: gợi ý chỗ ở từ dữ liệu cộng đồng
  static const lodgingSuggestions = 'Gợi ý chỗ ở';
  static const lodgingCategoryName = 'Lưu trú';
  static const lodgingIntro =
      'Nơi lưu trú gần các điểm của từng ngày, xếp theo đánh giá của cộng đồng và khoảng cách. Giá phòng là trung vị của bảng giá cộng đồng.';
  static const lodgingAnyPrice = 'Mọi giá';
  static String lodgingUpTo(String price) => '≤ $price';
  static String lodgingDay(int n, String date) => 'Ngày $n · $date';
  static const lodgingDayNoStops = 'Ngày này chưa có điểm nào nên chưa gợi ý được.';
  static const lodgingNoneNearby = 'Chưa có nơi lưu trú nào trong 10 km phù hợp.';
  static String lodgingRoomPrice(String price) => 'Phòng ~$price/đêm';
  static const lodgingNoPrice = 'Chưa đủ báo giá phòng';
  static String lodgingDefaultPrice(String min, String max) =>
      min == max ? 'Giá tham khảo ~$min/đêm' : 'Giá tham khảo $min – $max/đêm';
  static String lodgingDefaultPriceNote(String? source) =>
      'Theo loại chỗ ở, chưa có báo giá tại đây${source == null ? '' : ' · Nguồn: $source'}';
  static String lodgingRoomEstimate(String price, bool nearby) => 'Ước tính ~$price/đêm (${nearby ? 'nơi gần đây' : 'trong tỉnh'})';
  static String lodgingPosts(int n) => '$n bài viết';
  static String lodgingFromCentre(String distance) => 'Cách các điểm trong ngày $distance';
  static const publicBadge = 'Công khai';
  static const sourceAi = 'AI';
  static const newGroup = 'Nhóm mới';
  static const groupName = 'Tên nhóm';
  static const destination = 'Điểm đến (tỉnh/thành)';
  static const joinGroup = 'Tham gia bằng mã';
  static const inviteCode = 'Mã mời';
  static const noGroups = 'Bạn chưa tham gia nhóm nào.';
  static const members = 'Thành viên';
  static const leader = 'Trưởng nhóm';
  static const invite = 'Mời thành viên';
  static String inviteInfo(String code, String expires) => 'Mã mời: $code\nHết hạn: $expires';
  static const copied = 'Đã sao chép mã mời.';
  // Chốt 06/12/2026: mời bạn bè vào nhóm, chia sẻ mã mời
  static const inviteFriends = 'Mời bạn bè';
  static const inviteFriendAction = 'Mời';
  static const invitedFriend = 'Đã mời';
  static const noFriendsToInvite = 'Chưa có bạn bè nào để mời. Hãy kết bạn trước, hoặc gửi mã mời bên dưới.';
  static String friendInvited(String name) => 'Đã gửi lời mời tới $name.';
  static const inviteByCode = 'Hoặc gửi mã mời';
  static const getInviteCode = 'Lấy mã mời';
  static const shareCode = 'Chia sẻ';
  static String inviteExpires(String time) => 'Hết hạn: $time';
  static String groupInviteShare(String group, String code, String expires) =>
      'Mời bạn tham gia nhóm "$group" trên TourV.\nMở TourV → Sổ tay → Nhóm → Tham gia bằng mã, nhập mã: $code\nMã hết hạn lúc $expires.';
  static const groupInvites = 'Lời mời vào nhóm';
  static String groupInviteFrom(String name) => 'Lời mời từ $name';
  static const acceptInvite = 'Chấp nhận';
  static const declineInvite = 'Từ chối';
  static const noGroupInvites = 'Không có lời mời nào đang chờ.';
  static const inviteDeclined = 'Đã từ chối lời mời.';
  static const copy = 'Sao chép';
  static const leaveGroup = 'Rời nhóm';
  static const leaveGroupConfirm = 'Rời khỏi nhóm này? Nếu bạn là trưởng nhóm, quyền sẽ được chuyển cho thành viên khác.';
  static const removeMember = 'Mời ra khỏi nhóm';
  static const makeLeader = 'Chuyển quyền trưởng nhóm';
  static const groupItineraries = 'Lịch trình chung';
  static const shareItinerary = 'Lịch trình của nhóm (không bắt buộc)';
  static const personal = 'Cá nhân';

  // An toàn (AT01-AT03)
  static const sosHold = 'Giữ 3 giây để gửi SOS';
  static const sosHolding = 'Tiếp tục giữ…';
  static const sosSending = 'Đang gửi SOS…';
  static const sosSent = 'Đã gửi SOS tới người thân và nhóm của bạn.';
  static const sosActive = 'SOS đang bật';
  static const sosSafe = 'Tôi đã an toàn';
  static const sosAcknowledgedBy = 'Đã thấy:';
  static const sosNoAckYet = 'Chưa có ai xác nhận. Nếu nguy hiểm, hãy gọi 112.';
  static const sosSharing = 'Đang chia sẻ vị trí. SOS tự kết thúc sau 60 phút.';
  static String sosNextUpdate(int s) => 'Cập nhật vị trí mỗi ${s ~/ 60 > 0 ? '${s ~/ 60} phút' : '$s giây'}';
  static const sosOfflineTitle = 'Mất kết nối mạng';
  static const sosOfflineBody = 'Không gửi được SOS qua Internet. Ứng dụng tin nhắn sẽ mở với nội dung soạn sẵn, bạn bấm Gửi. '
      'SOS sẽ được gửi lại tự động khi có mạng.';
  static const sosPendingOffline = 'SOS đang chờ gửi khi có mạng';
  static const sosNoContacts = 'Bạn chưa có liên hệ khẩn cấp. Hãy thêm để người thân nhận được SOS.';
  static const callNumber = 'Gọi';
  static const incomingSos = 'Cần trợ giúp!';
  static const sosSeen = 'Đã thấy';
  static const openMap = 'Mở bản đồ';
  static String battery(int p) => 'Pin $p%';
  static String measuredAt(String t) => 'đo lúc $t';
  static String lastKnown(String t) => 'Vị trí gần nhất đã biết (đo lúc $t)';
  static const emergencyContacts = 'Liên hệ khẩn cấp';
  static const addContact = 'Thêm liên hệ';
  static const contactFromApp = 'Người dùng TourV';
  static const contactByPhone = 'Số điện thoại';
  static const relation = 'Quan hệ (vd: Mẹ, Bạn)';
  static const phone = 'Số điện thoại';
  static const directory = 'Danh bạ khẩn cấp';
  static const directoryOffline = 'Dùng được khi không có mạng';
  static const nationalNumbers = 'Số khẩn cấp quốc gia';
  static const provinceHotline = 'Đường dây nóng du lịch';
  static const noProvinceHotline = 'Chưa có số của tỉnh này.';
  static const nearestFacilities = '5 cơ sở hỗ trợ gần nhất';
  static const findNearest = 'Tìm quanh vị trí của tôi';
  static const chooseProvinceHint = 'Chọn tỉnh/thành bạn đang ở';
  static const reportWrongNumber = 'Báo số sai';
  static const directoryUpdated = 'Đã cập nhật danh bạ.';
  static const sosInfo = 'SOS gửi vị trí, giờ và % pin tới liên hệ khẩn cấp và thành viên các nhóm chuyến đi của bạn. '
      'Chỉ dùng khi thật sự cần.';
  static String sosSms(String name, String time, double lat, double lng, int? battery) =>
      '[TourV SOS] $name cần trợ giúp khẩn cấp lúc $time. Vị trí: https://maps.google.com/?q=${lat.toStringAsFixed(6)},${lng.toStringAsFixed(6)}'
      '${battery == null ? '' : '. Pin: $battery%'}.';
  static String callHotline(String number) => 'Gọi $number';
  static String sosCallBack(String name, String phone) => 'Gọi lại $name ($phone)';
  static const sosRetry = 'Gửi lại ngay';
  static const sosLoginRequired = 'Đăng nhập để dùng SOS và liên hệ khẩn cấp. Danh bạ khẩn cấp bên dưới vẫn dùng được khi không đăng nhập.';
  static String sosFrom(String name) => '$name cần trợ giúp';
  static const viewDetail = 'Xem chi tiết';
  static const myLocationProvince = 'Theo vị trí của tôi';
  static const contactSearchHint = 'Tìm người dùng TourV theo tên';
  static const manage = 'Quản lý';
  static String contactsCount(int n, int max) => '$n/$max liên hệ';
  static String sosStatus(String s) => switch (s) {
        'active' => 'Đang chờ trợ giúp',
        'acknowledged' => 'Đã có người thấy',
        'resolved' => 'Đã an toàn',
        'expired' => 'Đã tự kết thúc sau 60 phút',
        'cancelled' => 'Đã hủy',
        _ => s,
      };
  static String startedAt(String t) => 'Bắt đầu lúc $t';

  // SOS hai chế độ Online / Offline (chốt 05/12/2026)
  static const sosOnline = 'SOS Online';
  static const sosOffline = 'SOS Offline';
  static const sosChecking = 'Đang kiểm tra kết nối…';
  static const sosOnlineItems = [
    'Gửi cầu cứu tới người thân và nhóm',
    'Chia sẻ GPS trong 60 phút',
    'Báo bạn bè ngay (thông báo, realtime)',
    'Tìm cơ sở hỗ trợ gần nhất',
    'Gửi bù vị trí đã lưu lúc mất mạng',
  ];
  static const sosOfflineItems = [
    'Lấy GPS (không cần mạng)',
    'Lưu tọa độ trên máy, tự gửi khi có mạng',
    'Xem sơ đồ quanh bạn',
    'Xem cơ sở hỗ trợ đã tải sẵn',
    'Xem hướng dẫn xử lý',
  ];
  static const sosOnlineShort = 'Đã kết nối máy chủ: SOS gửi ngay tới người thân và nhóm.';
  static const sosOfflineShort = 'Mất mạng: SOS mở tin nhắn SMS soạn sẵn, vị trí được lưu trên máy.';
  static const sosModeMore = 'Chế độ này làm được gì?';
  static const sosModeLess = 'Thu gọn';
  static const sosOfflineHow = 'Mất mạng mà vẫn giữ nút SOS: app mở tin nhắn SMS soạn sẵn để bạn bấm Gửi.';
  static String sosSavedPoints(int n) => 'Đã lưu $n vị trí trên máy, sẽ tự gửi khi có mạng.';
  static const sosCheckAgain = 'Kiểm tra lại';
  static const sosTools = 'Vị trí & hỗ trợ quanh tôi';
  static const sosGuides = 'Hướng dẫn xử lý';
  static const getGps = 'Lấy GPS';
  static const copyCoordinates = 'Sao chép';
  static const coordinatesCopied = 'Đã sao chép tọa độ.';
  static String readToOperator(String lat, String lng) => 'Đọc cho tổng đài: vĩ độ $lat, kinh độ $lng.';
  static String gpsMeasuredAt(String t) => 'Đo lúc $t';
  static const gpsLastKnown = 'vị trí đã biết gần nhất';
  static const gpsOnPhoneOnly = 'Tọa độ chỉ lưu trên máy của bạn.';
  static const noGpsYet = 'Chưa có vị trí. Bấm "Lấy GPS" ở chỗ thoáng (GPS không cần mạng, có thể chậm hơn).';
  static const smsLatest = 'Gửi SMS vị trí mới';
  static const openGoogleMaps = 'Mở Google Maps';
  static const openGoogleMapsHint = 'Google Maps dùng được khi mất mạng nếu bạn đã tải bản đồ khu vực này trong Google Maps.';
  static const sketchMap = 'Sơ đồ quanh bạn';
  static const sketchNote = 'Không có đường phố: chỉ thể hiện hướng và khoảng cách đường chim bay. Phía trên là hướng Bắc.';
  static const sketchNorth = 'B';
  static const sketchMe = 'Bạn';
  static const facilitiesFromPack = 'Cơ sở hỗ trợ đã tải sẵn (không cần mạng)';
  static const noFacilityPack =
      'Chưa tải cơ sở hỗ trợ của tỉnh nào. Khi có mạng, chọn tỉnh trong Danh bạ khẩn cấp hoặc mở nhóm chuyến đi để tải sẵn.';
  static const noFacilityNear = 'Không có cơ sở hỗ trợ đã tải trong vòng 50 km.';
  static String facilityDirection(String distance, String direction) => '$distance · hướng $direction';
  static String facilityPackCount(int n) => 'Đã tải $n cơ sở hỗ trợ của tỉnh để dùng khi mất mạng.';
  static const guidesDisclaimer =
      'Hướng dẫn chung và sơ cứu ban đầu, không thay cho chỉ dẫn của tổng đài 112 hay chẩn đoán, điều trị của nhân viên y tế.';

  // Gợi ý (AI01) và lịch trình AI (AI02)
  static const tabRecommendations = 'Gợi ý';
  // Tab Gợi ý (chốt 13/12/2026): tự tải khi mở, dải "đang vào mùa", chip loại, dòng lý do gợi ý
  static const inSeasonThisMonth = 'Đang vào mùa đẹp tháng này';
  static const openMapToPick = 'Mở bản đồ để chọn';
  static const recommendPickProvince = 'Chọn tỉnh/thành để xem gợi ý.';
  static const recommendNoGpsHint = 'Chưa có vị trí GPS: đang gợi ý theo tỉnh đang vào mùa đẹp.';
  static const recommendChipAll = 'Tất cả';
  static const recommendChipSightseeing = 'Tham quan';
  static const recommendChipFood = 'Quán ăn';
  static const recommendChipCafe = 'Cà phê';
  static const recommendChipNature = 'Thiên nhiên';
  static const recommendChipCulture = 'Văn hóa';
  static String reasonInterest(String category) => 'Hợp sở thích $category';
  static String reasonRating(String rating) => '$rating★';
  static String reasonDistance(String distance) => 'Cách $distance';
  static const reasonSeason = 'Đang vào mùa';
  static const reasonFriends = 'Bạn bè từng đến';
  static const reasonSeparator = ' • ';
  static const addToItinerary = '+ Thêm vào lịch trình';
  static const addToItineraryTitle = 'Thêm vào lịch trình';
  static const addToItineraryPickItinerary = 'Chọn lịch trình';
  static String addToItineraryPickDay(String title) => 'Chọn ngày trong "$title"';
  static const addToItineraryNone = 'Bạn chưa có lịch trình nào';
  static const addToItineraryNoneHint = 'Tạo lịch trình ở tab Lịch trình của Sổ tay rồi thêm địa điểm này.';
  static const addToItineraryCannotEdit = 'Bạn chỉ xem được lịch trình này, không thêm điểm được.';
  static String addToItineraryDone(String title, int day) => 'Đã thêm vào "$title" · Ngày $day';
  static const addToItineraryAlready = 'Đã có';
  static const openItinerariesTab = 'Mở tab Lịch trình';
  static const placeDetails = 'Chi tiết';
  static String itineraryDayPlaces(int n) => '$n điểm';
  static const aroundMe = 'Quanh tôi';
  static const byProvince = 'Theo tỉnh/thành';
  static const byProvinceShort = 'Theo tỉnh';
  static const mapArea = 'Vùng bản đồ';
  static String recommendMapAreaHint(int km) => 'Gợi ý trong vùng bản đồ bạn vừa xem ở tab Khám phá (bán kính khoảng $km km).';
  static const recommendMapAreaNone = 'Chưa chọn vùng: mở bản đồ, kéo và phóng to tới khu vực muốn đi, rồi quay lại đây.';
  static const recommendAroundMeHint = 'Gợi ý quanh vị trí GPS hiện tại của điện thoại.';
  static const noRecommendations = 'Chưa có gợi ý. Hãy thử bán kính lớn hơn hoặc tỉnh khác.';
  static String matchScore(int percent) => 'Phù hợp $percent%';
  static const scoreParts = ['Sở thích', 'Khoảng cách', 'Chất lượng', 'Phổ biến', 'Bạn bè', 'Mùa'];
  static const aiItinerary = 'Lịch trình AI';
  static const aiIntro =
      'Chọn điểm đến, ngày đi, mục đích, chi phí: AI chọn địa điểm, TourV xếp theo bản đồ để mỗi ngày đi trong một khu vực. Bạn sửa được trước khi lưu.';
  // Mục đích chuyến đi (chốt 05/12/2026): quyết định mỗi ngày có mấy điểm tham quan, quán ăn, cà phê (backend TripMix).
  static const tripPurpose = 'Mục đích chuyến đi';
  static const purposeMixed = 'Kết hợp';
  static const purposeSightseeing = 'Tham quan';
  static const purposeFood = 'Ẩm thực';
  static const purposeNature = 'Thiên nhiên';
  static const purposeCulture = 'Văn hóa – lịch sử';
  static String purposeDayPlan(String? purpose) => 'Mỗi ngày: ${switch (purpose) {
        'sightseeing' => '3 điểm tham quan, 1 quán ăn',
        'food' => '2 quán ăn (trưa, tối), 1 điểm tham quan, 1 quán cà phê',
        'nature' => '2 điểm thiên nhiên, 1 quán ăn, 1 quán cà phê',
        'culture' => '2 điểm văn hóa – lịch sử, 1 điểm tham quan, 1 quán ăn',
        _ => '2 điểm tham quan, 1 quán ăn, 1 quán cà phê',
      }}.';
  static const aiHistory = 'Lịch sử';
  static const aiHistoryTitle = 'Lịch sử lịch trình AI';
  static const aiHistoryEmpty = 'Chưa có lịch trình AI nào. Mỗi lần bạn tạo lịch trình, yêu cầu và bản nháp sẽ được lưu ở đây.';
  static String aiHistoryOnDevice(int max) => 'Lịch sử chỉ lưu trên máy này (tối đa $max lần gần nhất). Bấm vào câu trả lời để mở lại bản nháp.';
  static const aiHistoryClear = 'Xóa lịch sử';
  static const aiHistoryClearConfirm = 'Xóa toàn bộ lịch sử lịch trình AI trên máy này? Lịch trình đã lưu không bị xóa.';
  static const aiHistoryDelete = 'Xóa khỏi lịch sử';
  static const aiHistoryReopen = 'Mở lại bản nháp';
  static const aiHistorySaved = 'Đã lưu thành lịch trình';
  static const aiHistoryOpenSaved = 'Mở lịch trình đã lưu từ bản nháp này';
  static const aiHistoryRestored = 'Đã mở lại bản nháp. Bạn có thể sửa rồi lưu, hoặc tạo lại.';
  static String aiHistoryDays(int days, String from, String to) => days == 1 ? '1 ngày ($from)' : '$days ngày ($from – $to)';
  static String aiHistoryReply(int places, String km) => '$places địa điểm · $km km';
  static const aiDraftMap = 'Bản đồ lịch trình';
  static const aiDraftMapHint = 'Các điểm gần nhau được xếp cùng một ngày. Bấm ghim để xem địa điểm.';
  static const specificPlace = 'Nơi cụ thể (không bắt buộc)';
  static const specificPlaceHint = 'vd: Mẫu Sơn, chợ Đông Kinh';
  static const budget = 'Chi phí (ngân sách cả chuyến, VND)';
  static const budgetHint = 'Để trống nếu không giới hạn';
  static const budgetMin = 'Ngân sách tối thiểu 50.000 đ.';
  static String aiFocusIncluded(String name) => 'Đã đưa "$name" vào ngày 1.';
  static String aiFocusNotFound(String text) => 'Chưa có "$text" trong dữ liệu TourV, AI chỉ dùng làm gợi ý.';
  /// "Ước tính: 170.000 đ/người · Tổng 3 người: 510.000 đ".
  static String costEstimate(String perPerson, int people, String total) => 'Ước tính: $perPerson/người · Tổng $people người: $total';
  static String costBudget(String budget) => 'Ngân sách: $budget';
  static const peopleCount = 'Số người tham gia';
  static String peopleCountValue(int n) => '$n người';
  static const peopleLess = 'Bớt một người';
  static const peopleMore = 'Thêm một người';
  static String unpricedItems(int n) => '$n địa điểm chưa có giá cộng đồng (không tính vào tổng).';
  static const overBudget = 'Vượt ngân sách: hãy bỏ bớt địa điểm hoặc tăng ngân sách.';
  static const costExplain =
      'Chi phí tham khảo theo đầu người (vé, ăn uống): giá trung vị người dùng báo trong 6 tháng. Tổng = giá mỗi người × số người, chưa gồm di chuyển.';
  static const createWithAi = 'Tạo lịch trình';
  static const aiWorking = 'AI đang lập lịch trình… có thể mất đến 1 phút.';
  static const saveAsItinerary = 'Lưu thành lịch trình';
  static String aiMeta(String model, int attempts, double seconds) =>
      'Mô hình $model · $attempts lần gọi · ${seconds.toStringAsFixed(1)} giây';
  static String aiRemoved(int n) => 'Đã loại $n địa điểm không có trong dữ liệu.';
  static const aiDisclaimer = 'Lịch trình do AI gợi ý, hãy kiểm tra giờ mở cửa trước khi đi.';

  // Bảng giá cộng đồng (PR)
  static const priceBoard = 'Bảng giá cộng đồng';
  static String priceBoardIntro(int months) =>
      'Giá người dùng đã trả trong $months tháng gần nhất. Hiển thị giá trung vị và khoảng phổ biến (P10–P90).';
  static const noPrices = 'Chưa có báo giá. Hãy chia sẻ giá bạn đã trả để giúp người đến sau.';
  static String priceNeedMore(int count, int min) => 'Mới có $count/$min báo giá, chưa đủ để thống kê.';
  static const priceMedian = 'Trung vị';
  static String priceRange(String low, String high) => 'Phổ biến: $low – $high';
  static String priceReports(int n) => '$n báo giá';
  static String recentPrices(int n) => '$n báo giá gần đây';
  static const reportPrice = 'Báo giá';
  static const reportPriceTitle = 'Báo giá bạn đã trả';
  static const priceType = 'Loại';
  static const priceItemName = 'Tên món / dịch vụ';
  static const priceItemNameHint = 'vd: Vé người lớn, Phở bò tái';
  static const priceAmount = 'Số tiền (VND)';
  static const pricePaidAt = 'Ngày trả tiền';
  static const priceProof = 'Bằng chứng (cần ít nhất một)';
  static const priceUseLocation = 'Dùng vị trí hiện tại';
  static const priceLocationHint = 'Vị trí chỉ được lấy khi bạn bấm và phải cách địa điểm không quá 300 m.';
  static String priceLocationOk(int m) => 'Đã lấy vị trí, cách địa điểm $m m';
  static String priceLocationFar(int m) => 'Bạn đang cách địa điểm $m m (cần ≤ 300 m). Hãy đính kèm ảnh hóa đơn.';
  static const priceTakeReceipt = 'Chụp hóa đơn';
  static const pricePickReceipt = 'Chọn ảnh';
  static const priceReceiptAttached = 'Đã đính kèm ảnh hóa đơn';
  static const priceNeedProof = 'Cần vị trí trong phạm vi 300 m hoặc ảnh hóa đơn.';
  static const priceNameRequired = 'Vui lòng nhập tên món/dịch vụ.';
  static const priceAmountRequired = 'Vui lòng nhập số tiền lớn hơn 0.';
  static const priceUnusual = 'Giá cao bất thường';
  static String priceUnusualBody(String median) =>
      'Cao hơn 1,5 lần giá trung vị cộng đồng ($median). Nếu bị ép giá, hãy gọi đường dây nóng du lịch của tỉnh.';
  static const priceNoHotline = 'Tỉnh này chưa có đường dây nóng du lịch trong danh bạ.';
  static const seeDirectory = 'Mở danh bạ khẩn cấp';
  static const priceSend = 'Gửi báo giá';
  static const priceSubmitted = 'Cảm ơn bạn! Báo giá đã được ghi nhận.';
  static const pricePending = 'Đã gửi. Giá chênh lệch nhiều so với mặt bằng nên sẽ được kiểm duyệt trước khi tính vào thống kê.';
  static const priceByGps = 'Xác minh vị trí';
  static const priceByReceipt = 'Có hóa đơn';
  static String priceItemType(String t) => switch (t) {
        'ticket' => 'Vé tham quan',
        'food' => 'Đồ ăn',
        'drink' => 'Đồ uống',
        'parking' => 'Gửi xe',
        'room' => 'Phòng nghỉ',
        'transport' => 'Di chuyển',
        'rental' => 'Thuê đồ',
        _ => 'Khác',
      };

  // Thời điểm lý tưởng (TI)
  static const idealTime = 'Thời điểm lý tưởng';
  static const notEnoughData = 'Chưa đủ dữ liệu';
  static String idealTimeNeed(int count, int min) => 'Cần ít nhất $min lượt check-in để thống kê (hiện có $count).';
  static String idealBasedOn(int n) => 'Dựa trên $n lượt check-in';
  static String idealBestMonths(String months) => 'Được ghé nhiều nhất: $months';
  static String idealBusiest(String day, String slot) => 'Đông nhất: $day, buổi $slot';
  static String idealQuietest(String day) => 'Vắng nhất: $day (hợp nếu bạn muốn tránh đông)';
  static const idealByMonth = 'Theo tháng';
  static const idealLegend = 'Cột: lượt check-in · số màu cam: điểm đánh giá trung bình';
  static const idealByWeekday = 'Theo thứ và khung giờ';
  static String monthShort(int m) => 'T$m';
  static String monthName(int m) => 'tháng $m';
  static const weekdaysShort = ['T2', 'T3', 'T4', 'T5', 'T6', 'T7', 'CN'];

  // Số hỗ trợ của tỉnh (DD03)
  static const provinceSupport = 'Số hỗ trợ';

  // ===== Chốt 06/12/2026: ước tính giá khu vực, OCR hóa đơn, bản đồ điểm giá cao, huy hiệu, chi tiêu nhóm, tóm tắt chuyến đi =====

  // Ước tính giá theo khu vực (PR)
  static const priceEstimateLabel = 'Ước tính khu vực';
  static String priceEstimateScope(bool nearby, num km) =>
      nearby ? 'Từ các nơi cùng loại trong bán kính ${km.toString()} km' : 'Từ các nơi cùng loại trong tỉnh';
  static String priceEstimateBasis(int count, int places) => '$count báo giá ở $places nơi · chỉ để tham khảo';

  // OCR hóa đơn (đọc trên máy)
  static const ocrReading = 'Đang đọc số tiền trên hóa đơn…';
  static String ocrFilled(String amount) => 'Đã đọc $amount trên hóa đơn và điền vào ô Giá. Hãy kiểm tra lại trước khi gửi.';
  static String ocrDiffers(String amount) => 'Hóa đơn ghi $amount, khác giá bạn đang nhập.';
  static const ocrUse = 'Dùng số này';
  static const ocrNotFound = 'Không đọc được tổng tiền trên hóa đơn, bạn hãy tự nhập giá.';

  // Bản đồ điểm giá cao
  static const priceHotspots = 'Điểm hay bị báo giá cao';
  static const nationwide = 'Toàn quốc';
  static String priceHotspotsIntro(int months, int minUnusual, int percent) =>
      'Nơi có từ $minUnusual báo giá và $percent% số báo giá trở lên cao hơn 1,5 lần giá thường gặp, trong $months tháng gần nhất. '
      'Dựa trên báo giá cộng đồng đã duyệt, chỉ để tham khảo.';
  static String hotspotLine(int unusual, int reports) => '$unusual/$reports báo giá cao bất thường';
  static const noHotspots = 'Chưa có nơi nào bị báo giá cao bất thường.';
  static const hotspotOpenPlace = 'Xem địa điểm';

  // Huy hiệu và bảng xếp hạng đóng góp
  static const badges = 'Huy hiệu';
  static String contributionScore(int n) => '$n điểm đóng góp';
  static String badgeName(String kind) => switch (kind) {
        'explorer' => 'Nhà thám hiểm',
        'checkIn' => 'Chăm check-in',
        'priceHunter' => 'Thợ săn giá',
        'reviewer' => 'Người đánh giá',
        'mapper' => 'Người vẽ bản đồ',
        _ => 'Người kể chuyện',
      };
  static String badgeMeasure(String kind) => switch (kind) {
        'explorer' => 'tỉnh/thành đã check-in',
        'checkIn' => 'lượt check-in',
        'priceHunter' => 'báo giá được duyệt',
        'reviewer' => 'đánh giá',
        'mapper' => 'đề xuất địa điểm được duyệt',
        _ => 'bài viết công khai',
      };
  static String badgeLevel(int level, int max) => 'Cấp $level/$max';
  static String badgeNext(int value, int target, String measure) => '$value/$target $measure để lên cấp';
  static const badgeMax = 'Đã đạt cấp cao nhất';
  static const badgesNote = 'Trang của người khác chỉ tính check-in công khai.';
  static const leaderboard = 'Bảng xếp hạng đóng góp';
  static const leaderboardMonth = '30 ngày qua';
  static const leaderboardAll = 'Mọi lúc';
  static const leaderboardIntro = 'Điểm: check-in công khai 1 · báo giá được duyệt 5 · đánh giá 3 · đề xuất địa điểm được duyệt 10 · '
      'bài viết công khai 2. Người tắt "Cho phép người khác tìm thấy tôi" không có trong bảng.';
  static const leaderboardEmpty = 'Chưa có ai đóng góp trong khoảng này.';
  static const leaderboardYou = 'Hạng của bạn';
  static String points(int n) => '$n điểm';
  static String contributionLine(int checkIns, int prices, int reviews) => '$checkIns check-in · $prices báo giá · $reviews đánh giá';

  // Chi tiêu nhóm (chỉ ghi sổ, không chuyển tiền)
  static const groupExpenses = 'Chi tiêu nhóm';
  static const groupExpensesIntro = 'Ghi lại ai đã trả gì và ai cần trả ai. TourV chỉ ghi sổ, không chuyển tiền hay thanh toán.';
  static String expenseTotal(String amount) => 'Tổng chi: $amount';
  static const expenseBalances = 'Số dư từng người';
  static String expenseGetsBack(String amount) => 'Được nhận lại $amount';
  static String expenseOwes(String amount) => 'Cần trả $amount';
  static const expenseEven = 'Đã cân bằng';
  static const expenseFormer = 'đã rời nhóm';
  static const expenseTransfers = 'Cách trả gọn nhất';
  static String expenseTransfer(String from, String to) => '$from trả $to';
  static const expenseMarkPaid = 'Đã trả';
  static String expenseSettleConfirm(String from, String to, String amount) =>
      'Ghi nhận $from đã trả $to $amount? TourV chỉ ghi sổ, không chuyển tiền.';
  static const expenseAllEven = 'Mọi người đã cân bằng, không ai nợ ai.';
  static const expenseItems = 'Các khoản chi';
  static const expenseNone = 'Chưa có khoản chi nào. Bấm "Thêm khoản chi" để ghi lại.';

  // Cộng tác trong nhóm (chốt 13/12/2026): điểm hẹn, bình chọn nhanh, danh sách việc chung
  static const meetup = 'Điểm hẹn';
  static const meetupPin = 'Ghim điểm hẹn';
  static const meetupEdit = 'Sửa điểm hẹn';
  static const meetupClear = 'Bỏ ghim';
  static const meetupClearConfirm = 'Bỏ ghim điểm hẹn của nhóm?';
  static const meetupDirections = 'Chỉ đường';
  static const meetupNone = 'Trưởng nhóm chưa ghim điểm hẹn.';
  static const meetupTitle = 'Tên điểm hẹn';
  static const meetupTitleHint = 'Ví dụ: Cổng chính chợ Bến Thành';
  static const meetupPlace = 'Địa điểm trong TourV (không bắt buộc)';
  static const meetupPickPlace = 'Chọn địa điểm';
  static const meetupNote = 'Ghi chú (không bắt buộc)';
  static const meetupDate = 'Ngày hẹn';
  static const meetupTime = 'Giờ hẹn';
  static const meetupTitleRequired = 'Vui lòng nhập tên điểm hẹn.';
  static const meetupSaved = 'Đã ghim điểm hẹn.';
  static const meetupDirectionsHint = 'Mở Google Maps để xem đường đi (cần có Google Maps trên máy).';
  static String meetupWhen(String time, String day) => '$time · $day';

  static const groupDiscussion = 'Thảo luận nhóm';
  static const discussionHint = 'Viết ghi chú cho cả nhóm…';
  static const discussionSend = 'Gửi';
  static const discussionEmpty = 'Chưa có tin thảo luận nào';
  static const discussionEmptyHint = 'Ghi chú cho cả nhóm: giờ xuất phát, đồ cần mang, số xe… Trưởng nhóm ghim được tin quan trọng.';
  static const discussionPinned = 'Tin đã ghim';
  static const discussionPin = 'Ghim tin';
  static const discussionUnpin = 'Bỏ ghim';
  static const discussionDelete = 'Xóa tin';
  static const discussionDeleteConfirm = 'Xóa tin thảo luận này?';
  static const discussionOlder = 'Xem tin cũ hơn';
  static const discussionInvalid = 'Nội dung cần từ 1 đến 500 ký tự.';
  static const discussionNotRealtime = 'Kéo xuống để xem tin mới.';

  static const groupPolls = 'Bình chọn nhanh';
  static const pollNew = 'Tạo bình chọn';
  static const pollQuestion = 'Câu hỏi';
  static const pollQuestionHint = 'Ví dụ: Tối nay ăn gì?';
  static String pollOption(int n) => 'Lựa chọn $n';
  static const pollAddOption = 'Thêm lựa chọn';
  static const pollOptionsInvalid = 'Cần từ 2 đến 6 lựa chọn khác nhau.';
  static const pollQuestionRequired = 'Vui lòng nhập câu hỏi.';
  static const pollCreate = 'Tạo';
  static const pollClose = 'Đóng bình chọn';
  static const pollCloseConfirm = 'Đóng bình chọn? Sau khi đóng không ai bình chọn được nữa.';
  static const pollDelete = 'Xóa bình chọn';
  static const pollDeleteConfirm = 'Xóa bình chọn này?';
  static const pollClosed = 'Đã đóng';
  static const pollEmpty = 'Chưa có bình chọn nào';
  static const pollEmptyHint = 'Hỏi cả nhóm một câu nhanh: đi đâu, ăn gì, mấy giờ xuất phát…';
  static const pollTapToVote = 'Bấm vào một lựa chọn để bình chọn, bấm lựa chọn khác để đổi.';
  static String pollVotes(int n) => '$n lượt bình chọn';
  static String pollBy(String name) => 'Tạo bởi $name';

  static const groupChecklist = 'Việc cần chuẩn bị';
  static const checklistAdd = 'Thêm việc';
  static const checklistAddHint = 'Ví dụ: Mang lều, đặt xe 16 chỗ';
  static const checklistRename = 'Sửa việc';
  static const checklistTake = 'Nhận việc';
  static const checklistRelease = 'Trả lại việc';
  static const checklistAssign = 'Giao cho…';
  static const checklistNobody = 'Không ai nhận';
  static const checklistUnassigned = 'Chưa ai nhận';
  static const checklistDelete = 'Xóa việc';
  static const checklistEmpty = 'Chưa có việc nào';
  static const checklistEmptyHint = 'Ghi lại những việc cần chuẩn bị, mỗi người nhận một phần rồi đánh dấu khi xong.';
  static const checklistTitleRequired = 'Vui lòng nhập việc cần làm.';
  static String checklistProgress(int done, int total) => 'Đã xong $done/$total việc';
  static String checklistAssignee(String name) => 'Người nhận: $name';
  static const expenseAdd = 'Thêm khoản chi';
  static const expenseEdit = 'Sửa khoản chi';
  static const expenseTitle = 'Nội dung (vd: Ăn tối, Thuê xe)';
  static const expenseAmount = 'Số tiền (đồng)';
  static const expensePaidBy = 'Người trả';
  static const expenseDate = 'Ngày chi';
  static const expenseNote = 'Ghi chú (không bắt buộc)';
  static const expenseSplitAmong = 'Chia đều cho';
  static String expensePaidLine(String name, int people) => '$name trả · chia $people người';
  static const expenseSettlement = 'Trả nợ';
  static const expenseDeleteConfirm = 'Xóa khoản chi này?';
  static const expenseTitleRequired = 'Nhập nội dung khoản chi.';
  static const expenseAmountRequired = 'Nhập số tiền lớn hơn 0.';
  static const expenseParticipantsRequired = 'Chọn ít nhất một người để chia.';
  static String expenseShare(String amount) => 'mỗi người ~$amount';

  // Tóm tắt chuyến đi
  static const tripRecap = 'Tóm tắt chuyến đi';
  static String recapStatus(String status) => switch (status) {
        'notStarted' => 'Chuyến đi chưa bắt đầu',
        'inProgress' => 'Chuyến đi đang diễn ra',
        _ => 'Chuyến đi đã kết thúc',
      };
  static const recapNote = 'Chỉ tính check-in và bài viết của chính bạn trong những ngày của lịch trình.';
  static String recapVisited(int visited, int planned) => '$visited/$planned điểm dự kiến';
  static String recapExtra(int n) => '+$n nơi ngoài kế hoạch';
  static String recapDistance(String km) => '≈ $km km';
  static const recapDistanceNote = 'Đường chim bay giữa các lần check-in × 1,3';
  static String recapDays(int n) => '$n ngày có check-in';
  static String recapPosts(int n) => '$n bài viết';
  static const recapProvinces = 'Tỉnh/thành đã đến';
  static const recapCheckIns = 'Hành trình check-in';
  static const recapPhotos = 'Ảnh từ bài viết của bạn';
  static const recapPlanned = 'Theo kế hoạch';
  static const recapUnplanned = 'Ngoài kế hoạch';
  static const recapEmpty = 'Chưa có check-in nào trong thời gian chuyến đi. Hãy check-in tại các điểm để có tóm tắt.';
  static String recapShareText({
    required String title,
    required String dates,
    required int visited,
    required int planned,
    required int extra,
    required String km,
    required String provinces,
  }) =>
      [
        'Chuyến đi "$title" ($dates)',
        'Đã đến $visited/$planned điểm dự kiến${extra > 0 ? ' và $extra nơi khác' : ''}',
        'Quãng đường ≈ $km km',
        if (provinces.isNotEmpty) 'Tỉnh/thành: $provinces',
        '— chia sẻ từ TourV',
      ].join('\n');
}
