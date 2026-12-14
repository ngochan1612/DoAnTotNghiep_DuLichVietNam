import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:signalr_netcore/signalr_client.dart';

import '../../../../core/api/api_client.dart';
import '../../../../core/api/api_exception.dart';
import '../../../../core/config/app_config.dart';
import '../../../auth/presentation/providers/auth_controller.dart';
import '../../data/social_repository.dart';
import '../../domain/social_models.dart';

/// Danh sách phân trang bằng cursor (bảng tin, bài viết, bình luận, thông báo).
class PagedState<T> {
  const PagedState({this.items = const [], this.cursor, this.loading = false, this.done = false, this.error});
  final List<T> items;
  final String? cursor;
  final bool loading;
  final bool done;
  final String? error;

  PagedState<T> copyWith({List<T>? items, String? cursor, bool? loading, bool? done, String? Function()? error}) => PagedState(
        items: items ?? this.items,
        cursor: cursor ?? this.cursor,
        loading: loading ?? this.loading,
        done: done ?? this.done,
        error: error == null ? this.error : error(),
      );
}

/// Bộ điều khiển chung: lớp con chỉ cần cài [fetch].
abstract class PagedController<T> extends Notifier<PagedState<T>> {
  int _generation = 0;
  bool _inFlight = false;

  Future<PageResult<T>> fetch(String? cursor);

  @override
  PagedState<T> build() {
    _inFlight = true;
    Future.microtask(_load);
    return PagedState<T>(loading: true);
  }

  Future<void> refresh() async {
    _generation++;
    _inFlight = true;
    state = PagedState<T>(loading: true);
    await _load();
  }

  Future<void> loadMore() async {
    if (state.done || _inFlight) return;
    _inFlight = true;
    state = state.copyWith(loading: true, error: () => null);
    await _load();
  }

  Future<void> _load() async {
    final generation = _generation;
    try {
      final page = await fetch(state.cursor);
      if (generation != _generation || !ref.mounted) return;
      state = PagedState<T>(
        items: [...state.items, ...page.items],
        cursor: page.nextCursor,
        done: page.nextCursor == null,
      );
    } on ApiException catch (e) {
      if (generation != _generation || !ref.mounted) return;
      state = state.copyWith(loading: false, error: () => e.message);
    } finally {
      if (generation == _generation) _inFlight = false;
    }
  }

  void replaceWhere(bool Function(T) test, T Function(T) update) =>
      state = state.copyWith(items: [for (final x in state.items) test(x) ? update(x) : x]);

  void removeWhere(bool Function(T) test) => state = state.copyWith(items: state.items.where((x) => !test(x)).toList());
}

/// XH02: true = Khám phá (bài công khai), false = Đang theo dõi.
final feedProvider = NotifierProvider.autoDispose.family<FeedController, PagedState<FeedItem>, bool>(FeedController.new);

class FeedController extends PagedController<FeedItem> {
  FeedController(this.explore);
  final bool explore;
  @override
  Future<PageResult<FeedItem>> fetch(String? cursor) => ref.read(socialRepositoryProvider).feed(explore: explore, cursor: cursor);

  void updatePost(Post p) => replaceWhere((i) => i.post.id == p.id, (i) => i.withPost(p));
}

/// Nguồn danh sách bài viết: bài của một người, của một địa điểm, của một hashtag, hoặc bài mình đã lưu (kind 'saved').
typedef PostSource = ({String kind, String id});

final postListProvider =
    NotifierProvider.autoDispose.family<PostListController, PagedState<Post>, PostSource>(PostListController.new);

class PostListController extends PagedController<Post> {
  PostListController(this.source);
  final PostSource source;
  @override
  Future<PageResult<Post>> fetch(String? cursor) {
    final repo = ref.read(socialRepositoryProvider);
    return switch (source.kind) {
      'user' => repo.postsOfUser(source.id, cursor: cursor),
      'place' => repo.postsOfPlace(source.id, cursor: cursor),
      'saved' => repo.savedPosts(cursor: cursor),
      _ => repo.postsOfHashtag(source.id, cursor: cursor),
    };
  }

  void updatePost(Post p) => replaceWhere((x) => x.id == p.id, (_) => p);
}

/// Tab "Bài đăng lại" trên trang cá nhân.
final userSharesProvider =
    NotifierProvider.autoDispose.family<UserSharesController, PagedState<FeedItem>, String>(UserSharesController.new);

class UserSharesController extends PagedController<FeedItem> {
  UserSharesController(this.userId);
  final String userId;
  @override
  Future<PageResult<FeedItem>> fetch(String? cursor) => ref.read(socialRepositoryProvider).sharesOfUser(userId, cursor: cursor);

  void updatePost(Post p) => replaceWhere((i) => i.post.id == p.id, (i) => i.withPost(p));
}

final commentsProvider = NotifierProvider.autoDispose.family<CommentsController, PagedState<CommentItem>, String>(CommentsController.new);

class CommentsController extends PagedController<CommentItem> {
  CommentsController(this.postId);
  final String postId;
  @override
  Future<PageResult<CommentItem>> fetch(String? cursor) => ref.read(socialRepositoryProvider).comments(postId, cursor: cursor);
}

final notificationsProvider =
    NotifierProvider.autoDispose<NotificationsController, PagedState<AppNotification>>(NotificationsController.new);

class NotificationsController extends PagedController<AppNotification> {
  @override
  Future<PageResult<AppNotification>> fetch(String? cursor) => ref.read(socialRepositoryProvider).notifications(cursor: cursor);
}

final postProvider = FutureProvider.autoDispose.family<Post, String>((ref, id) => ref.watch(socialRepositoryProvider).post(id));
final userProfileProvider =
    FutureProvider.autoDispose.family<UserProfile, String>((ref, id) => ref.watch(socialRepositoryProvider).profile(id));
final myProfileProvider = FutureProvider.autoDispose<MyProfile>((ref) => ref.watch(socialRepositoryProvider).myProfile());

/// XH10: bạn bè của một người, và lời mời kết bạn của mình.
final friendsProvider =
    FutureProvider.autoDispose.family<List<UserSummary>, String>((ref, id) => ref.watch(socialRepositoryProvider).friends(id));
final friendRequestsProvider = FutureProvider.autoDispose<({List<FriendRequest> incoming, List<FriendRequest> outgoing})>(
    (ref) => ref.watch(socialRepositoryProvider).friendRequests());

/// XH07: số thông báo chưa đọc, cập nhật realtime qua SignalR.
final unreadCountProvider = NotifierProvider<UnreadCount, int>(UnreadCount.new);

class UnreadCount extends Notifier<int> {
  @override
  int build() {
    final signedIn = ref.watch(authControllerProvider.select((a) => a.value?.isSignedIn ?? false));
    if (signedIn) Future.microtask(reload);
    return 0;
  }

  Future<void> reload() async {
    try {
      state = await ref.read(socialRepositoryProvider).unreadCount();
    } on ApiException {
      // giữ số cũ
    }
  }

  void increment() => state = state + 1;
  void clear() => state = 0;
}

/// Thông báo mới nhận realtime (để hiện SnackBar trong app).
final incomingNotificationProvider = StreamProvider<String>((ref) => ref.watch(realtimeProvider).incoming);

final realtimeProvider = Provider<NotificationRealtime>((ref) {
  final realtime = NotificationRealtime(ref);
  ref.listen(authControllerProvider.select((a) => a.value?.isSignedIn ?? false), (_, signedIn) {
    signedIn ? realtime.start() : realtime.stop();
  }, fireImmediately: true);
  ref.onDispose(realtime.stop);
  return realtime;
});

/// Kết nối SignalR tới /hubs/notifications khi đã đăng nhập (sự kiện "notification").
class NotificationRealtime {
  NotificationRealtime(this._ref);
  final Ref _ref;
  HubConnection? _connection;
  final _incoming = StreamController<String>.broadcast();
  Stream<String> get incoming => _incoming.stream;

  Future<void> start() async {
    if (_connection != null) return;
    final storage = _ref.read(tokenStorageProvider);
    final connection = HubConnectionBuilder()
        .withUrl('${AppConfig.apiBaseUrl}/hubs/notifications',
            options: HttpConnectionOptions(
              accessTokenFactory: () async => (await storage.read())?.accessToken ?? '',
              requestTimeout: 15000,
            ))
        .withAutomaticReconnect()
        .build();
    connection.on('notification', (args) {
      final payload = args?.isNotEmpty == true ? args!.first : null;
      final text = payload is Map ? '${payload['text'] ?? ''}' : '';
      _ref.read(unreadCountProvider.notifier).increment();
      if (text.isNotEmpty) _incoming.add(text);
    });
    _connection = connection;
    try {
      await connection.start();
    } catch (_) {
      if (_connection == connection) _connection = null;
      // Mất mạng hoặc token hết hạn: cho phép start() thử kết nối lại lần sau.
    }
  }

  Future<void> stop() async {
    final c = _connection;
    _connection = null;
    if (c != null) {
      try {
        await c.stop();
      } catch (_) {}
    }
  }
}
