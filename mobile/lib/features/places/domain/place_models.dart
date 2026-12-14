/// Model của phân hệ Địa điểm, ánh xạ từ JSON của API (/api/v1/places...).
library;

double _d(Object? v) => (v as num?)?.toDouble() ?? 0;
int _i(Object? v) => (v as num?)?.toInt() ?? 0;
List<Map<String, dynamic>> _list(Object? v) =>
    (v as List? ?? const []).map((e) => Map<String, dynamic>.from(e as Map)).toList();

/// Nguồn của ảnh bìa địa điểm (chốt 04/12/2026): ảnh chính thức, ảnh từ bài viết công khai, ảnh minh họa
/// (ảnh giấy phép tự do theo loại món/chỗ ở, không chụp tại địa điểm này). Ảnh minh họa và ảnh từ bài viết luôn có nhãn.
enum CoverKind {
  none,
  official,
  post,
  illustration;

  static CoverKind parse(Object? v) => switch (v) {
        'official' => CoverKind.official,
        'post' => CoverKind.post,
        'illustration' => CoverKind.illustration,
        _ => CoverKind.none,
      };
}

/// Ảnh bìa ở trang chi tiết; [attribution] là tác giả + giấy phép của ảnh minh họa (null với ảnh từ bài viết).
class PlaceCover {
  const PlaceCover({required this.url, required this.kind, this.attribution, this.sourceUrl});
  final String url;
  final CoverKind kind;
  final String? attribution;
  final String? sourceUrl;
  factory PlaceCover.fromJson(Map<String, dynamic> j) => PlaceCover(
      url: j['url'] as String, kind: CoverKind.parse(j['kind']), attribution: j['attribution'] as String?, sourceUrl: j['sourceUrl'] as String?);
}

class Province {
  const Province({required this.id, required this.name});
  final int id;
  final String name;
  factory Province.fromJson(Map<String, dynamic> j) => Province(id: _i(j['id']), name: j['name'] as String);
}

class Category {
  const Category({required this.id, required this.name, required this.code});
  final int id;
  final String name;
  final String code;
  factory Category.fromJson(Map<String, dynamic> j) =>
      Category(id: _i(j['id']), name: j['name'] as String, code: j['code'] as String);
}

class PlaceTag {
  const PlaceTag({required this.id, required this.code, required this.name});
  final int id;
  final String code;
  final String name;
  factory PlaceTag.fromJson(Map<String, dynamic> j) =>
      PlaceTag(id: _i(j['id']), code: j['code'] as String, name: j['name'] as String);
}

class PlaceSummary {
  const PlaceSummary({
    required this.id,
    required this.name,
    required this.categoryId,
    required this.categoryName,
    this.provinceName,
    this.address,
    required this.latitude,
    required this.longitude,
    required this.rating,
    required this.ratingCount,
    this.thumbnailUrl,
    this.distanceKm,
    this.thumbnailKind = CoverKind.none,
  });

  final String id;
  final String name;
  final int categoryId;
  final String categoryName;
  final String? provinceName;
  final String? address;
  final double latitude;
  final double longitude;
  final double rating;
  final int ratingCount;
  final String? thumbnailUrl;
  final double? distanceKm;
  final CoverKind thumbnailKind;

  factory PlaceSummary.fromJson(Map<String, dynamic> j) => PlaceSummary(
        id: j['id'] as String,
        name: j['name'] as String,
        categoryId: _i(j['categoryId']),
        categoryName: j['categoryName'] as String? ?? '',
        provinceName: j['provinceName'] as String?,
        address: j['address'] as String?,
        latitude: _d(j['latitude']),
        longitude: _d(j['longitude']),
        rating: _d(j['rating']),
        ratingCount: _i(j['ratingCount']),
        thumbnailUrl: j['thumbnailUrl'] as String?,
        distanceKm: (j['distanceKm'] as num?)?.toDouble(),
        thumbnailKind: CoverKind.parse(j['thumbnailKind']),
      );
}

class PlacePage {
  const PlacePage({required this.items, required this.page, required this.total, required this.hasMore});
  final List<PlaceSummary> items;
  final int page;
  final int total;
  final bool hasMore;

  factory PlacePage.fromJson(Map<String, dynamic> j) => PlacePage(
        items: _list(j['items']).map(PlaceSummary.fromJson).toList(),
        page: _i(j['page']),
        total: _i(j['total']),
        hasMore: j['hasMore'] as bool? ?? false,
      );
}

class PlaceMarker {
  const PlaceMarker({required this.id, required this.name, required this.categoryId, required this.latitude, required this.longitude, required this.rating});
  final String id;
  final String name;
  final int categoryId;
  final double latitude;
  final double longitude;
  final double rating;

  factory PlaceMarker.fromJson(Map<String, dynamic> j) => PlaceMarker(
        id: j['id'] as String,
        name: j['name'] as String,
        categoryId: _i(j['categoryId']),
        latitude: _d(j['latitude']),
        longitude: _d(j['longitude']),
        rating: _d(j['rating']),
      );
}

class PlaceImage {
  const PlaceImage({required this.url, this.attribution, this.sourceUrl});
  final String url;
  final String? attribution;
  final String? sourceUrl;
  factory PlaceImage.fromJson(Map<String, dynamic> j) =>
      PlaceImage(url: j['url'] as String, attribution: j['attribution'] as String?, sourceUrl: j['sourceUrl'] as String?);
}

/// dayOfWeek: 1 = Thứ Hai … 7 = Chủ Nhật. ranges: "08:00-17:00"; "00:00-00:00" nghĩa là cả ngày.
class OpeningDay {
  const OpeningDay({required this.dayOfWeek, required this.ranges, required this.isToday});
  final int dayOfWeek;
  final List<String> ranges;
  final bool isToday;
  factory OpeningDay.fromJson(Map<String, dynamic> j) => OpeningDay(
        dayOfWeek: _i(j['dayOfWeek']),
        ranges: (j['ranges'] as List? ?? const []).map((e) => '$e').toList(),
        isToday: j['isToday'] as bool? ?? false,
      );
}

class OpeningHours {
  const OpeningHours({this.text, required this.alwaysOpen, required this.days, this.isOpenNow});
  final String? text;
  final bool alwaysOpen;
  final List<OpeningDay> days;
  final bool? isOpenNow;
  factory OpeningHours.fromJson(Map<String, dynamic> j) => OpeningHours(
        text: j['text'] as String?,
        alwaysOpen: j['alwaysOpen'] as bool? ?? false,
        days: _list(j['days']).map(OpeningDay.fromJson).toList(),
        isOpenNow: j['isOpenNow'] as bool?,
      );
}

class Review {
  const Review({
    required this.id,
    required this.userId,
    required this.userName,
    this.userAvatarUrl,
    required this.rating,
    this.content,
    required this.createdAt,
    required this.updatedAt,
    required this.isMine,
    this.hasVisited = false,
  });

  final String id;
  final String userId;
  final String userName;
  final String? userAvatarUrl;
  final int rating;
  final String? content;
  final DateTime createdAt;
  final DateTime updatedAt;
  final bool isMine;

  /// "Đã đến": người viết đã check-in tại địa điểm.
  final bool hasVisited;

  factory Review.fromJson(Map<String, dynamic> j) => Review(
        id: j['id'] as String,
        userId: j['userId'] as String,
        userName: j['userName'] as String? ?? '',
        userAvatarUrl: j['userAvatarUrl'] as String?,
        rating: _i(j['rating']),
        content: j['content'] as String?,
        createdAt: DateTime.parse(j['createdAt'] as String),
        updatedAt: DateTime.parse(j['updatedAt'] as String),
        isMine: j['isMine'] as bool? ?? false,
        hasVisited: j['hasVisited'] as bool? ?? false,
      );
}

class ReviewPage {
  const ReviewPage({required this.items, this.nextCursor});
  final List<Review> items;
  final String? nextCursor;
  factory ReviewPage.fromJson(Map<String, dynamic> j) =>
      ReviewPage(items: _list(j['items']).map(Review.fromJson).toList(), nextCursor: j['nextCursor'] as String?);
}

class PlaceDetail {
  const PlaceDetail({
    required this.id,
    required this.name,
    this.description,
    this.address,
    required this.latitude,
    required this.longitude,
    this.categoryId,
    required this.categoryName,
    this.provinceId,
    this.provinceName,
    required this.isOutdoor,
    this.openingHours,
    required this.images,
    required this.tags,
    required this.rating,
    required this.ratingAverage,
    required this.ratingCount,
    required this.ratingDistribution,
    this.myReview,
    required this.latestReviews,
    this.checkedInToday = false,
    this.myVisits = 0,
    this.cover,
  });

  final String id;
  final String name;
  final String? description;
  final String? address;
  final double latitude;
  final double longitude;
  final int? categoryId;
  final String categoryName;
  final int? provinceId;
  final String? provinceName;
  final bool isOutdoor;
  final OpeningHours? openingHours;
  final List<PlaceImage> images;
  final List<PlaceTag> tags;
  final double rating;
  final double ratingAverage;
  final int ratingCount;
  final List<int> ratingDistribution;
  final Review? myReview;
  final List<Review> latestReviews;
  final bool checkedInToday;
  final int myVisits;
  /// Ảnh bìa; trang chi tiết dùng khi địa điểm chưa có ảnh chính thức ([images] rỗng).
  final PlaceCover? cover;

  factory PlaceDetail.fromJson(Map<String, dynamic> j) => PlaceDetail(
        id: j['id'] as String,
        name: j['name'] as String,
        description: j['description'] as String?,
        address: j['address'] as String?,
        latitude: _d(j['latitude']),
        longitude: _d(j['longitude']),
        categoryId: (j['categoryId'] as num?)?.toInt(),
        categoryName: j['categoryName'] as String? ?? '',
        provinceId: (j['provinceId'] as num?)?.toInt(),
        provinceName: j['provinceName'] as String?,
        isOutdoor: j['isOutdoor'] as bool? ?? false,
        openingHours: j['openingHours'] == null ? null : OpeningHours.fromJson(Map<String, dynamic>.from(j['openingHours'] as Map)),
        images: _list(j['images']).map(PlaceImage.fromJson).toList(),
        tags: _list(j['tags']).map(PlaceTag.fromJson).toList(),
        rating: _d(j['rating']),
        ratingAverage: _d(j['ratingAverage']),
        ratingCount: _i(j['ratingCount']),
        ratingDistribution: (j['ratingDistribution'] as List? ?? const [0, 0, 0, 0, 0]).map(_i).toList(),
        myReview: j['myReview'] == null ? null : Review.fromJson(Map<String, dynamic>.from(j['myReview'] as Map)),
        latestReviews: _list(j['latestReviews']).map(Review.fromJson).toList(),
        checkedInToday: j['checkedInToday'] as bool? ?? false,
        myVisits: _i(j['myVisits']),
        cover: j['cover'] == null ? null : PlaceCover.fromJson(Map<String, dynamic>.from(j['cover'] as Map)),
      );
}

class WeatherDay {
  const WeatherDay({
    required this.date,
    required this.min,
    required this.max,
    required this.description,
    required this.icon,
    required this.rainChance,
    required this.humidity,
    required this.rainMm,
  });
  final DateTime date;
  final double min;
  final double max;
  final String description;
  final String icon;
  final double rainChance;

  /// Độ ẩm trung bình trong ngày (%).
  final double humidity;

  /// Tổng lượng mưa dự báo trong ngày (mm).
  final double rainMm;
  factory WeatherDay.fromJson(Map<String, dynamic> j) => WeatherDay(
        date: DateTime.parse(j['date'] as String),
        min: _d(j['minTemperature']),
        max: _d(j['maxTemperature']),
        description: j['description'] as String? ?? '',
        icon: j['icon'] as String? ?? '01d',
        rainChance: _d(j['rainChance']),
        humidity: _d(j['humidity']),
        rainMm: _d(j['rainMm']),
      );

  /// Ảnh biểu tượng thời tiết của OpenWeather.
  String get iconUrl => 'https://openweathermap.org/img/wn/$icon@2x.png';
}

class Weather {
  const Weather({required this.nowTemperature, required this.nowDescription, required this.nowIcon, required this.days});
  final double nowTemperature;
  final String nowDescription;
  final String nowIcon;
  final List<WeatherDay> days;
  factory Weather.fromJson(Map<String, dynamic> j) {
    final now = Map<String, dynamic>.from(j['now'] as Map);
    return Weather(
      nowTemperature: _d(now['temperature']),
      nowDescription: now['description'] as String? ?? '',
      nowIcon: now['icon'] as String? ?? '01d',
      days: _list(j['days']).map(WeatherDay.fromJson).toList(),
    );
  }
}

class Proposal {
  const Proposal({
    required this.id,
    required this.name,
    required this.categoryName,
    this.provinceName,
    this.address,
    required this.status,
    this.moderationNote,
    required this.createdAt,
  });

  final String id;
  final String name;
  final String categoryName;
  final String? provinceName;
  final String? address;

  /// pending | approved | rejected
  final String status;
  final String? moderationNote;
  final DateTime createdAt;

  factory Proposal.fromJson(Map<String, dynamic> j) => Proposal(
        id: j['id'] as String,
        name: j['name'] as String,
        categoryName: j['categoryName'] as String? ?? '',
        provinceName: j['provinceName'] as String?,
        address: j['address'] as String?,
        status: j['status'] as String? ?? 'pending',
        moderationNote: j['moderationNote'] as String?,
        createdAt: DateTime.parse(j['createdAt'] as String),
      );
}

/// Bộ lọc tìm kiếm (DD01). Bán kính chỉ dùng khi có vị trí người dùng chủ động lấy.
class PlaceFilter {
  const PlaceFilter({this.q = '', this.provinceId, this.categoryId, this.lat, this.lng, this.radiusKm});

  final String q;
  final int? provinceId;
  final int? categoryId;
  final double? lat;
  final double? lng;
  final double? radiusKm;

  bool get nearMe => lat != null && lng != null && radiusKm != null;
  bool get isEmpty => q.trim().isEmpty && provinceId == null && categoryId == null && !nearMe;

  PlaceFilter copyWith({
    String? q,
    int? Function()? provinceId,
    int? Function()? categoryId,
    ({double lat, double lng, double radiusKm})? Function()? near,
  }) {
    final n = near == null ? (nearMe ? (lat: lat!, lng: lng!, radiusKm: radiusKm!) : null) : near();
    return PlaceFilter(
      q: q ?? this.q,
      provinceId: provinceId == null ? this.provinceId : provinceId(),
      categoryId: categoryId == null ? this.categoryId : categoryId(),
      lat: n?.lat,
      lng: n?.lng,
      radiusKm: n?.radiusKm,
    );
  }

  /// Gõ từ khóa: tìm trên toàn quốc, bỏ "Gần tôi" (bán kính) để không sót kết quả ở xa; bản đồ cũng bỏ khung đang xem
  /// và đưa camera tới kết quả. Xóa từ khóa thì giữ nguyên các bộ lọc khác.
  PlaceFilter withKeyword(String q) => q.trim().isEmpty ? copyWith(q: q) : copyWith(q: q, near: () => null);

  Map<String, dynamic> toQuery({int page = 1, int size = 20}) => {
        if (q.trim().isNotEmpty) 'q': q.trim(),
        'provinceId': ?provinceId,
        'categoryId': ?categoryId,
        if (nearMe) ...{'lat': lat, 'lng': lng, 'radiusKm': radiusKm},
        'page': page,
        'size': size,
      };
}
