/// Model của phân hệ mạng xã hội và tài khoản (JSON từ /api/v1/posts, /feed, /users, /me...).
library;

List<Map<String, dynamic>> _list(Object? v) =>
    (v as List? ?? const []).map((e) => Map<String, dynamic>.from(e as Map)).toList();
int _i(Object? v) => (v as num?)?.toInt() ?? 0;

/// Chế độ hiển thị (TK05): API dùng camelCase "public" | "followers" | "private".
enum Audience { public, followers, private }

Audience visibilityFromJson(Object? v) =>
    Audience.values.firstWhere((x) => x.name == v, orElse: () => Audience.public);

/// XH03: sáu cảm xúc, theo thứ tự trên thanh chọn. API dùng camelCase "like" | "love" | "curious" | "surprised" | "angry" | "sad".
enum Reaction {
  like('👍'),
  love('❤️'),
  curious('🤔'),
  surprised('😮'),
  angry('😡'),
  sad('😢');

  const Reaction(this.emoji);
  final String emoji;
}

Reaction? reactionFromJson(Object? v) => Reaction.values.where((r) => r.name == v).firstOrNull;

class UserSummary {
  const UserSummary({required this.id, required this.fullName, this.avatarUrl});
  final String id;
  final String fullName;
  final String? avatarUrl;
  factory UserSummary.fromJson(Map<String, dynamic> j) =>
      UserSummary(id: j['id'] as String, fullName: j['fullName'] as String? ?? '', avatarUrl: j['avatarUrl'] as String?);
}

class PostPlace {
  const PostPlace({required this.id, required this.name, this.provinceName});
  final String id;
  final String name;
  final String? provinceName;
  factory PostPlace.fromJson(Map<String, dynamic> j) =>
      PostPlace(id: j['id'] as String, name: j['name'] as String, provinceName: j['provinceName'] as String?);
}

class PostImage {
  const PostImage({required this.url, required this.width, required this.height});
  final String url;
  final int width;
  final int height;
  factory PostImage.fromJson(Map<String, dynamic> j) =>
      PostImage(url: j['url'] as String, width: _i(j['width']), height: _i(j['height']));
  Map<String, dynamic> toJson() => {'url': url, 'width': width, 'height': height};
}

/// Thẻ thời tiết của bài viết (không bắt buộc): thời tiết tại địa điểm đầu tiên lúc đăng, do máy chủ lấy từ dự báo.
class PostWeather {
  const PostWeather({required this.icon, required this.temperature, required this.description});
  /// Mã biểu tượng của OpenWeather, ví dụ "01d" (nắng, ban ngày), "10n" (mưa, ban đêm).
  final String icon;
  final double temperature;
  final String description;

  String get temperatureLabel => '${temperature.round()}°C';

  factory PostWeather.fromJson(Map<String, dynamic> j) => PostWeather(
      icon: j['icon'] as String? ?? '01d', temperature: (j['temperature'] as num?)?.toDouble() ?? 0, description: j['description'] as String? ?? '');
}

class Post {
  const Post({
    required this.id,
    required this.author,
    required this.content,
    required this.visibility,
    required this.createdAt,
    required this.places,
    required this.images,
    required this.hashtags,
    required this.likeCount,
    required this.commentCount,
    required this.shareCount,
    required this.isMine,
    this.myReaction,
    this.topReactions = const [],
    this.savedByMe = false,
    this.video,
    this.itinerary,
    this.weather,
  });

  final String id;
  final UserSummary author;
  final String content;
  final Audience visibility;
  final DateTime createdAt;
  final List<PostPlace> places;
  final List<PostImage> images;
  final List<String> hashtags;
  /// Tổng số cảm xúc (mọi loại).
  final int likeCount;
  final int commentCount;
  final int shareCount;
  final bool isMine;

  /// XH03: cảm xúc người xem đã thả (null nếu chưa).
  final Reaction? myReaction;

  /// XH03: tối đa 3 cảm xúc được thả nhiều nhất, nhiều nhất trước.
  final List<Reaction> topReactions;

  bool get likedByMe => myReaction != null;

  /// Người xem đã lưu bài này để đọc lại (chỉ họ thấy).
  final bool savedByMe;

  /// XH08: video ngắn (tối đa 60 giây) của bài viết.
  final PostVideo? video;

  /// ST06: lịch trình công khai được chia sẻ trong bài (null nếu đã chuyển về riêng tư).
  final PostItinerary? itinerary;

  /// Thẻ thời tiết lúc đăng (null nếu người đăng không thêm).
  final PostWeather? weather;

  factory Post.fromJson(Map<String, dynamic> j) => Post(
        id: j['id'] as String,
        author: UserSummary.fromJson(Map<String, dynamic>.from(j['author'] as Map)),
        content: j['content'] as String? ?? '',
        visibility: visibilityFromJson(j['visibility']),
        createdAt: DateTime.parse(j['createdAt'] as String),
        places: _list(j['places']).map(PostPlace.fromJson).toList(),
        images: _list(j['images']).map(PostImage.fromJson).toList(),
        hashtags: (j['hashtags'] as List? ?? const []).map((e) => '$e').toList(),
        likeCount: _i(j['likeCount']),
        commentCount: _i(j['commentCount']),
        shareCount: _i(j['shareCount']),
        isMine: j['isMine'] as bool? ?? false,
        myReaction: reactionFromJson(j['myReaction']) ?? (j['likedByMe'] == true ? Reaction.like : null),
        topReactions: (j['topReactions'] as List? ?? const []).map(reactionFromJson).nonNulls.toList(),
        savedByMe: j['savedByMe'] as bool? ?? false,
        video: j['video'] == null ? null : PostVideo.fromJson(Map<String, dynamic>.from(j['video'] as Map)),
        itinerary: j['itinerary'] == null ? null : PostItinerary.fromJson(Map<String, dynamic>.from(j['itinerary'] as Map)),
        weather: j['weather'] == null ? null : PostWeather.fromJson(Map<String, dynamic>.from(j['weather'] as Map)),
      );

  Post copyWith({
    Reaction? Function()? myReaction,
    List<Reaction>? topReactions,
    bool? savedByMe,
    int? likeCount,
    int? commentCount,
    int? shareCount,
  }) =>
      Post(
        id: id,
        author: author,
        content: content,
        visibility: visibility,
        createdAt: createdAt,
        places: places,
        images: images,
        hashtags: hashtags,
        likeCount: likeCount ?? this.likeCount,
        commentCount: commentCount ?? this.commentCount,
        shareCount: shareCount ?? this.shareCount,
        isMine: isMine,
        myReaction: myReaction == null ? this.myReaction : myReaction(),
        topReactions: topReactions ?? this.topReactions,
        savedByMe: savedByMe ?? this.savedByMe,
        video: video,
        itinerary: itinerary,
        weather: weather,
      );

  /// XH03: bài viết ngay sau khi người xem chọn [reaction] (null = bỏ cảm xúc), trước khi máy chủ trả lời.
  /// Đổi từ cảm xúc này sang cảm xúc khác không làm tăng tổng.
  Post reacted(Reaction? reaction) {
    final count = likeCount + (reaction != null && !likedByMe ? 1 : 0) - (reaction == null && likedByMe ? 1 : 0);
    var top = topReactions;
    if (count <= 0) {
      top = const [];
    } else if (reaction != null && !top.contains(reaction) && top.length < 3) {
      top = [...top, reaction];
    }
    return copyWith(myReaction: () => reaction, likeCount: count < 0 ? 0 : count, topReactions: top);
  }
}

/// ST06: lịch trình được chia sẻ trong bài viết.
class PostItinerary {
  const PostItinerary({required this.id, required this.title, required this.dayCount, required this.placeCount});
  final String id;
  final String title;
  final int dayCount;
  final int placeCount;
  factory PostItinerary.fromJson(Map<String, dynamic> j) =>
      PostItinerary(id: j['id'] as String, title: j['title'] as String? ?? '', dayCount: _i(j['dayCount']), placeCount: _i(j['placeCount']));
}

/// XH08: video đã tải lên (đường dẫn của máy chủ), thời lượng và kích thước hiển thị (0 nếu không rõ).
class PostVideo {
  const PostVideo({required this.url, required this.durationSeconds, this.width = 0, this.height = 0});
  final String url;
  final int durationSeconds;
  final int width;
  final int height;
  factory PostVideo.fromJson(Map<String, dynamic> j) =>
      PostVideo(url: j['url'] as String, durationSeconds: _i(j['durationSeconds']), width: _i(j['width']), height: _i(j['height']));
  Map<String, dynamic> toJson() => {'url': url, 'durationSeconds': durationSeconds, 'width': width, 'height': height};

  /// Tỉ lệ khung hình để giữ chỗ trước khi tải video (16:9 nếu không rõ).
  double get aspectRatio => width > 0 && height > 0 ? width / height : 16 / 9;
}

class SharedBy {
  const SharedBy({required this.shareId, required this.user, this.content, required this.sharedAt});
  final String shareId;
  final UserSummary user;
  final String? content;
  final DateTime sharedAt;
  factory SharedBy.fromJson(Map<String, dynamic> j) => SharedBy(
        shareId: j['shareId'] as String,
        user: UserSummary.fromJson(Map<String, dynamic>.from(j['user'] as Map)),
        content: j['content'] as String?,
        sharedAt: DateTime.parse(j['sharedAt'] as String),
      );
}

class FeedItem {
  const FeedItem({required this.key, required this.post, this.sharedBy});
  final String key;
  final Post post;
  final SharedBy? sharedBy;
  factory FeedItem.fromJson(Map<String, dynamic> j) => FeedItem(
        key: j['key'] as String,
        post: Post.fromJson(Map<String, dynamic>.from(j['post'] as Map)),
        sharedBy: j['sharedBy'] == null ? null : SharedBy.fromJson(Map<String, dynamic>.from(j['sharedBy'] as Map)),
      );
  FeedItem withPost(Post p) => FeedItem(key: key, post: p, sharedBy: sharedBy);
}

class PageResult<T> {
  const PageResult(this.items, this.nextCursor);
  final List<T> items;
  final String? nextCursor;
  static PageResult<T> fromJson<T>(Map<String, dynamic> j, T Function(Map<String, dynamic>) item) =>
      PageResult(_list(j['items']).map(item).toList(), j['nextCursor'] as String?);
}

class CommentItem {
  const CommentItem({
    required this.id,
    this.parentId,
    required this.author,
    required this.content,
    required this.createdAt,
    required this.isMine,
    required this.replies,
  });
  final String id;
  final String? parentId;
  final UserSummary author;
  final String content;
  final DateTime createdAt;
  final bool isMine;
  final List<CommentItem> replies;
  factory CommentItem.fromJson(Map<String, dynamic> j) => CommentItem(
        id: j['id'] as String,
        parentId: j['parentId'] as String?,
        author: UserSummary.fromJson(Map<String, dynamic>.from(j['author'] as Map)),
        content: j['content'] as String? ?? '',
        createdAt: DateTime.parse(j['createdAt'] as String),
        isMine: j['isMine'] as bool? ?? false,
        replies: _list(j['replies']).map(CommentItem.fromJson).toList(),
      );
}

class UserProfile {
  const UserProfile({
    required this.id,
    required this.fullName,
    this.avatarUrl,
    this.bio,
    required this.followerCount,
    required this.followingCount,
    required this.postCount,
    required this.isFollowing,
    required this.isMe,
    required this.interests,
    this.friendCount = 0,
    this.friend = FriendState.none,
    this.isBlocked = false,
  });
  final String id;
  final String fullName;
  final String? avatarUrl;
  final String? bio;
  final int followerCount;
  final int followingCount;
  final int postCount;
  final bool isFollowing;
  final bool isMe;
  final List<String> interests;
  final int friendCount;

  /// XH10: quan hệ bạn bè giữa người đang xem và hồ sơ này.
  final FriendState friend;

  /// XH09: người đang xem đã chặn người này.
  final bool isBlocked;
  factory UserProfile.fromJson(Map<String, dynamic> j) => UserProfile(
        id: j['id'] as String,
        fullName: j['fullName'] as String? ?? '',
        avatarUrl: j['avatarUrl'] as String?,
        bio: j['bio'] as String?,
        followerCount: _i(j['followerCount']),
        followingCount: _i(j['followingCount']),
        postCount: _i(j['postCount']),
        isFollowing: j['isFollowing'] as bool? ?? false,
        isMe: j['isMe'] as bool? ?? false,
        interests: (j['interests'] as List? ?? const []).map((e) => '$e').toList(),
        friendCount: _i(j['friendCount']),
        friend: FriendState.values.asNameMap()[j['friend']] ?? FriendState.none,
        isBlocked: j['isBlocked'] as bool? ?? false,
      );
}

/// XH10: chưa là bạn / bạn bè / mình đã gửi lời mời / họ đã gửi lời mời cho mình.
enum FriendState { none, friends, requestSent, requestReceived }

class FriendRequest {
  const FriendRequest({required this.user, required this.since});
  final UserSummary user;
  final DateTime since;
  factory FriendRequest.fromJson(Map<String, dynamic> j) =>
      FriendRequest(user: UserSummary.fromJson(Map<String, dynamic>.from(j['user'] as Map)), since: DateTime.parse(j['since'] as String));
}

class Hashtag {
  const Hashtag({required this.tag, required this.display, required this.postCount});
  final String tag;
  final String display;
  final int postCount;
  factory Hashtag.fromJson(Map<String, dynamic> j) =>
      Hashtag(tag: j['tag'] as String, display: j['display'] as String, postCount: _i(j['postCount']));
}

class AppNotification {
  const AppNotification({
    required this.id,
    required this.type,
    required this.text,
    this.actor,
    this.postId,
    this.targetId,
    required this.isRead,
    required this.createdAt,
  });
  final String id;
  final String type;
  final String text;
  final UserSummary? actor;
  final String? postId;
  final String? targetId;
  final bool isRead;
  final DateTime createdAt;
  factory AppNotification.fromJson(Map<String, dynamic> j) => AppNotification(
        id: j['id'] as String,
        type: '${j['type']}',
        text: j['text'] as String? ?? '',
        actor: j['actor'] == null ? null : UserSummary.fromJson(Map<String, dynamic>.from(j['actor'] as Map)),
        postId: j['postId'] as String?,
        targetId: j['targetId'] as String?,
        isRead: j['isRead'] as bool? ?? false,
        createdAt: DateTime.parse(j['createdAt'] as String),
      );
}

class Privacy {
  const Privacy({required this.defaultPost, required this.defaultCheckIn, required this.footprint, required this.searchable});
  final Audience defaultPost;
  final Audience defaultCheckIn;
  final Audience footprint;
  final bool searchable;
  factory Privacy.fromJson(Map<String, dynamic> j) => Privacy(
        defaultPost: visibilityFromJson(j['defaultPostVisibility']),
        defaultCheckIn: visibilityFromJson(j['defaultCheckInVisibility']),
        footprint: visibilityFromJson(j['footprintVisibility']),
        searchable: j['searchable'] as bool? ?? true,
      );
  Map<String, dynamic> toJson() => {
        'defaultPostVisibility': defaultPost.name,
        'defaultCheckInVisibility': defaultCheckIn.name,
        'footprintVisibility': footprint.name,
        'searchable': searchable,
      };
  Privacy copyWith({Audience? defaultPost, Audience? defaultCheckIn, Audience? footprint, bool? searchable}) => Privacy(
        defaultPost: defaultPost ?? this.defaultPost,
        defaultCheckIn: defaultCheckIn ?? this.defaultCheckIn,
        footprint: footprint ?? this.footprint,
        searchable: searchable ?? this.searchable,
      );
}

class MyProfile {
  const MyProfile({
    required this.id,
    required this.email,
    required this.fullName,
    this.avatarUrl,
    this.bio,
    required this.interestTagIds,
    required this.privacy,
    required this.hasPassword,
    required this.needsInterests,
    this.phoneNumber,
  });
  final String id;
  final String email;
  final String fullName;
  final String? avatarUrl;
  final String? bio;
  final List<int> interestTagIds;
  final Privacy privacy;
  final bool hasPassword;
  final bool needsInterests;

  /// Riêng tư: chỉ có trong hồ sơ của chính mình (và cho người nhận khi mình gửi SOS).
  final String? phoneNumber;
  factory MyProfile.fromJson(Map<String, dynamic> j) => MyProfile(
        id: j['id'] as String,
        email: j['email'] as String? ?? '',
        fullName: j['fullName'] as String? ?? '',
        avatarUrl: j['avatarUrl'] as String?,
        bio: j['bio'] as String?,
        interestTagIds: (j['interestTagIds'] as List? ?? const []).map(_i).toList(),
        privacy: Privacy.fromJson(Map<String, dynamic>.from(j['privacy'] as Map)),
        hasPassword: j['hasPassword'] as bool? ?? true,
        needsInterests: j['needsInterests'] as bool? ?? false,
        phoneNumber: j['phoneNumber'] as String?,
      );
}

/// AI03: gợi ý tiêu đề, mô tả và hashtag cho bài viết (người dùng sửa lại trước khi đăng).
class PostSuggestion {
  const PostSuggestion({required this.title, required this.content, required this.hashtags});
  final String title;
  final String content;
  final List<String> hashtags;
  factory PostSuggestion.fromJson(Map<String, dynamic> j) => PostSuggestion(
        title: j['title'] as String? ?? '',
        content: j['content'] as String? ?? '',
        hashtags: (j['hashtags'] as List? ?? const []).map((e) => '$e').toList(),
      );

  /// Nội dung đưa vào ô soạn bài: tiêu đề, mô tả, rồi các hashtag được chọn.
  String compose(Iterable<String> tags) => [title, content, if (tags.isNotEmpty) tags.join(' ')].where((s) => s.isNotEmpty).join('\n\n');
}

class UploadedImage {
  const UploadedImage({required this.url, required this.width, required this.height});
  final String url;
  final int width;
  final int height;
  factory UploadedImage.fromJson(Map<String, dynamic> j) =>
      UploadedImage(url: j['url'] as String, width: _i(j['width']), height: _i(j['height']));
}
