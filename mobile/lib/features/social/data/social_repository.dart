import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';
import '../../../core/api/api_exception.dart';
import '../domain/social_models.dart';

final socialRepositoryProvider = Provider<SocialRepository>((ref) => SocialRepository(ref.watch(dioProvider)));

/// API mạng xã hội (XH01-XH07) và tài khoản (TK03-TK06).
class SocialRepository {
  SocialRepository(this._dio);
  final Dio _dio;

  // ---- Bảng tin, bài viết
  Future<PageResult<FeedItem>> feed({required bool explore, String? cursor}) async => PageResult.fromJson(
      await _get('/api/v1/feed', {'mode': explore ? 'explore' : 'following', 'cursor': ?cursor, 'limit': 10}),
      FeedItem.fromJson);

  Future<Post> post(String id) async => Post.fromJson(await _get('/api/v1/posts/$id'));

  Future<Post> createPost({
    required String content,
    required List<String> placeIds,
    required List<UploadedImage> images,
    required Audience visibility,
    PostVideo? video,
    String? itineraryId,
    bool addWeather = false,
  }) async =>
      Post.fromJson(await _send(() => _dio.post('/api/v1/posts', data: {
            'content': content,
            'placeIds': placeIds,
            'images': [for (final i in images) {'url': i.url, 'width': i.width, 'height': i.height}],
            'visibility': visibility.name,
            'video': ?video?.toJson(),
            'itineraryId': ?itineraryId,
            if (addWeather) 'addWeather': true,
          })));

  /// Sửa nội dung và chế độ hiển thị (ẩn bài = Chỉ mình tôi). [keepWeather] false gỡ thẻ thời tiết.
  /// Địa điểm, ảnh, video không đổi được sau khi đăng.
  Future<Post> updatePost(String id, {required String content, required Audience visibility, bool keepWeather = true}) async =>
      Post.fromJson(await _send(() => _dio.put('/api/v1/posts/$id',
          data: {'content': content, 'visibility': visibility.name, 'keepWeather': keepWeather})));

  Future<void> deletePost(String id) => _send(() => _dio.delete('/api/v1/posts/$id'));

  /// AI03: Llama gợi ý tiêu đề, mô tả, hashtag từ địa điểm đã gắn và nội dung đang viết. Có thể mất vài chục giây.
  Future<String> previewPost({required List<String> placeIds, String? draft}) async {
    final data = await _send(() => _dio.post('/api/v1/ai/post-suggestion/preview',
        data: {'placeIds': placeIds, 'draft': draft}));
    return data['content'] as String;
  }

  Future<PostSuggestion> suggestPost({required List<String> placeIds, String? draft, required String approvedContent}) async =>
      PostSuggestion.fromJson(await _send(() => _dio.post('/api/v1/ai/post-suggestion',
          data: {'placeIds': placeIds, 'draft': draft, 'approvedContent': approvedContent},
          options: Options(receiveTimeout: const Duration(minutes: 3), sendTimeout: const Duration(seconds: 30)))));

  /// XH03: thả cảm xúc (nhấn = Thích). Chọn cảm xúc khác thì thay cảm xúc cũ, tổng không đổi.
  Future<Post> react(String id, Reaction reaction) async => Post.fromJson(
      await _send(() => _dio.put('/api/v1/posts/$id/like', queryParameters: {'reaction': reaction.name})));

  /// XH03: bỏ cảm xúc đã thả.
  Future<Post> unreact(String id) async => Post.fromJson(await _send(() => _dio.delete('/api/v1/posts/$id/like')));

  Future<Post> share(String id, String? content) async =>
      Post.fromJson(await _send(() => _dio.post('/api/v1/posts/$id/share', data: {'content': content})));

  /// Bài người dùng đã đăng lại (chia sẻ), mới nhất trước; máy chủ lọc theo chế độ hiển thị của từng lần chia sẻ.
  Future<PageResult<FeedItem>> sharesOfUser(String userId, {String? cursor}) async =>
      PageResult.fromJson(await _get('/api/v1/users/$userId/shares', {'cursor': ?cursor}), FeedItem.fromJson);

  Future<void> deleteShare(String shareId) => _send(() => _dio.delete('/api/v1/shares/$shareId'));

  Future<PageResult<Post>> postsOfUser(String userId, {String? cursor}) async =>
      PageResult.fromJson(await _get('/api/v1/users/$userId/posts', {'cursor': ?cursor}), Post.fromJson);

  Future<PageResult<Post>> postsOfPlace(String placeId, {String? cursor}) async =>
      PageResult.fromJson(await _get('/api/v1/places/$placeId/posts', {'cursor': ?cursor}), Post.fromJson);

  /// Lưu bài viết để đọc lại; bỏ lưu. Danh sách chỉ mình người lưu thấy.
  Future<Post> savePost(String id) async => Post.fromJson(await _send(() => _dio.put('/api/v1/posts/$id/save')));

  Future<void> unsavePost(String id) => _send(() => _dio.delete('/api/v1/posts/$id/save'));

  /// Bài viết đã lưu, lưu gần nhất trước.
  Future<PageResult<Post>> savedPosts({String? cursor}) async =>
      PageResult.fromJson(await _get('/api/v1/me/saved-posts', {'cursor': ?cursor}), Post.fromJson);

  Future<PageResult<Post>> postsOfHashtag(String tag, {String? cursor}) async =>
      PageResult.fromJson(await _get('/api/v1/hashtags/${Uri.encodeComponent(tag)}/posts', {'cursor': ?cursor}), Post.fromJson);

  // ---- Bình luận
  Future<PageResult<CommentItem>> comments(String postId, {String? cursor}) async =>
      PageResult.fromJson(await _get('/api/v1/posts/$postId/comments', {'cursor': ?cursor, 'limit': 30}), CommentItem.fromJson);

  Future<CommentItem> addComment(String postId, String content, {String? parentId}) async => CommentItem.fromJson(
      await _send(() => _dio.post('/api/v1/posts/$postId/comments', data: {'content': content, 'parentId': parentId})));

  Future<void> deleteComment(String id) => _send(() => _dio.delete('/api/v1/comments/$id'));

  // ---- Người dùng, tìm kiếm
  Future<UserProfile> profile(String userId) async => UserProfile.fromJson(await _get('/api/v1/users/$userId'));

  Future<UserProfile> follow(String userId, {required bool follow}) async => UserProfile.fromJson(await _send(
      () => follow ? _dio.put('/api/v1/users/$userId/follow') : _dio.delete('/api/v1/users/$userId/follow')));

  /// XH10: add = gửi lời mời hoặc chấp nhận lời mời của họ; ngược lại = hủy lời mời, từ chối, hoặc hủy kết bạn.
  Future<UserProfile> friend(String userId, {required bool add}) async => UserProfile.fromJson(await _send(
      () => add ? _dio.put('/api/v1/users/$userId/friend') : _dio.delete('/api/v1/users/$userId/friend')));

  /// XH09: chặn (gỡ luôn theo dõi, kết bạn hai chiều) / bỏ chặn.
  Future<UserProfile> block(String userId, {required bool block}) async => UserProfile.fromJson(await _send(
      () => block ? _dio.put('/api/v1/users/$userId/block') : _dio.delete('/api/v1/users/$userId/block')));

  Future<List<UserSummary>> blockedUsers() async => (await _getList('/api/v1/me/blocks')).map(UserSummary.fromJson).toList();

  Future<List<UserSummary>> friends(String userId) async =>
      (await _getList('/api/v1/users/$userId/friends')).map(UserSummary.fromJson).toList();

  Future<({List<FriendRequest> incoming, List<FriendRequest> outgoing})> friendRequests() async {
    final j = await _get('/api/v1/me/friend-requests');
    List<FriendRequest> list(Object? v) =>
        (v as List? ?? const []).map((e) => FriendRequest.fromJson(Map<String, dynamic>.from(e as Map))).toList();
    return (incoming: list(j['incoming']), outgoing: list(j['outgoing']));
  }

  Future<List<UserSummary>> searchUsers(String q) async =>
      (await _getList('/api/v1/users', {'q': q})).map(UserSummary.fromJson).toList();

  Future<List<Hashtag>> searchHashtags(String q) async =>
      (await _getList('/api/v1/hashtags', {'q': q})).map(Hashtag.fromJson).toList();

  // ---- Báo cáo, thông báo
  /// targetType: post | comment | user | review; reason: index trong S.reportReasons.
  Future<void> report({required String targetType, required String targetId, required int reason, String? details}) => _send(() =>
      _dio.post('/api/v1/reports', data: {
        'targetType': targetType,
        'targetId': targetId,
        'reason': const ['spam', 'inappropriate', 'harassment', 'falseInformation', 'scam', 'other'][reason],
        'details': details,
      }));

  Future<PageResult<AppNotification>> notifications({String? cursor}) async =>
      PageResult.fromJson(await _get('/api/v1/notifications', {'cursor': ?cursor}), AppNotification.fromJson);

  Future<int> unreadCount() async => ((await _get('/api/v1/notifications/unread-count'))['count'] as num?)?.toInt() ?? 0;

  Future<void> markAllRead() => _send(() => _dio.post('/api/v1/notifications/read', data: {'ids': null}));

  // ---- Ảnh (EXIF/GPS bị xóa ở máy chủ trước khi lưu)
  /// XH08: tải video (MP4/MOV, tối đa 60 giây, 50 MB); máy chủ kiểm tra thời lượng và xóa vị trí GPS trong video.
  Future<PostVideo> uploadVideo(String filePath, {void Function(double progress)? onProgress}) async {
    final mov = filePath.toLowerCase().endsWith('.mov');
    final form = FormData.fromMap({
      'file': await MultipartFile.fromFile(filePath, contentType: DioMediaType('video', mov ? 'quicktime' : 'mp4')),
    });
    return PostVideo.fromJson(await _send(() => _dio.post('/api/v1/media/videos',
        data: form,
        onSendProgress: onProgress == null ? null : (sent, total) => total > 0 ? onProgress(sent / total) : null,
        options: Options(contentType: 'multipart/form-data', sendTimeout: const Duration(minutes: 5), receiveTimeout: const Duration(minutes: 2)))));
  }

  Future<UploadedImage> uploadImage(String filePath, {String folder = 'posts'}) async {
    final form = FormData.fromMap({
      'file': await MultipartFile.fromFile(filePath, contentType: DioMediaType('image', 'jpeg')),
    });
    return UploadedImage.fromJson(await _send(() => _dio.post('/api/v1/media/images',
        queryParameters: {'folder': folder}, data: form, options: Options(contentType: 'multipart/form-data'))));
  }

  // ---- Tài khoản (TK03-TK06)
  Future<MyProfile> myProfile() async => MyProfile.fromJson(await _get('/api/v1/me/profile'));

  /// phoneNumber rỗng hoặc null là xóa số (tài khoản vẫn giữ nguyên).
  Future<MyProfile> updateProfile({required String fullName, String? bio, String? avatarUrl, String? phoneNumber}) async =>
      MyProfile.fromJson(await _send(() => _dio.put('/api/v1/me/profile',
          data: {'fullName': fullName, 'bio': bio, 'avatarUrl': avatarUrl, 'phoneNumber': phoneNumber})));

  Future<MyProfile> updateInterests(List<int> tagIds) async =>
      MyProfile.fromJson(await _send(() => _dio.put('/api/v1/me/interests', data: {'tagIds': tagIds})));

  Future<Privacy> updatePrivacy(Privacy p) async =>
      Privacy.fromJson(await _send(() => _dio.put('/api/v1/me/privacy', data: p.toJson())));

  /// XH07: token FCM của máy, để backend gửi thông báo đẩy.
  Future<void> registerDevice(String token) async =>
      await _send(() => _dio.post('/api/v1/me/devices', data: {'token': token, 'platform': 'android'}));

  Future<void> unregisterDevice(String token) async =>
      await _send(() => _dio.delete('/api/v1/me/devices/${Uri.encodeComponent(token)}'));

  Future<void> changePassword(String current, String next) => _send(
      () => _dio.post('/api/v1/me/change-password', data: {'currentPassword': current, 'newPassword': next}));

  Future<void> deleteAccount({String? password}) =>
      _send(() => _dio.post('/api/v1/me/delete', data: {'password': password, 'confirm': true}));

  Future<void> forgotPassword(String email) => _send(() => _dio.post('/api/v1/auth/forgot-password', data: {'email': email}));

  Future<void> resetPassword({required String email, required String code, required String newPassword}) => _send(() =>
      _dio.post('/api/v1/auth/reset-password', data: {'email': email, 'code': code, 'newPassword': newPassword}));

  Future<Map<String, dynamic>> _get(String path, [Map<String, dynamic>? query]) =>
      _send(() => _dio.get(path, queryParameters: query));

  Future<List<Map<String, dynamic>>> _getList(String path, [Map<String, dynamic>? query]) async {
    try {
      final r = await _dio.get(path, queryParameters: query);
      return (r.data as List).map((e) => Map<String, dynamic>.from(e as Map)).toList();
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }

  Future<Map<String, dynamic>> _send(Future<Response<dynamic>> Function() request) async {
    try {
      final r = await request();
      return r.data is Map ? Map<String, dynamic>.from(r.data as Map) : <String, dynamic>{};
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }
}
