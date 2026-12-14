import 'dart:async';

import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/api/api_exception.dart';
import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/theme/app_theme.dart';
import '../../../auth/presentation/widgets/require_login.dart';
import '../../../journal/presentation/screens/journal_screen.dart' show collectionsProvider, collectionTiles, createCollection;
import '../../data/social_repository.dart';
import '../../domain/social_models.dart';
import '../../../community/presentation/badges_widgets.dart';
import '../providers/social_providers.dart';
import '../widgets/social_widgets.dart';
import '../../../../core/widgets/state_views.dart';
import '../../../places/data/places_repository.dart';
import '../../../places/domain/place_models.dart';
import 'feed_screen.dart';

/// XH04: trang cá nhân của một người dùng (theo dõi một chiều) và danh sách bài viết.
class UserProfileScreen extends ConsumerWidget {
  const UserProfileScreen({super.key, required this.userId});
  final String userId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final profile = ref.watch(userProfileProvider(userId));

    return Scaffold(
      appBar: AppBar(actions: [
        if (profile.value?.isMe == false)
          PopupMenuButton<String>(
            key: const Key('profile_menu'),
            onSelected: (v) async {
              if (!await ensureSignedIn(context, ref) || !context.mounted) return;
              if (v == 'report') {
                await showReportSheet(context, targetType: 'user', targetId: userId);
              } else if (v == 'block' || v == 'unblock') {
                await _block(context, ref, profile.value!, block: v == 'block');
              }
            },
            itemBuilder: (_) => [
              const PopupMenuItem(value: 'report', child: Text(S.report)),
              if (profile.value?.isBlocked == true)
                const PopupMenuItem(value: 'unblock', child: Text(S.unblock))
              else
                const PopupMenuItem(value: 'block', child: Text(S.block)),
            ],
          ),
      ]),
      body: profile.when(
        loading: () => const SkeletonList(),
        error: (e, _) => ErrorState(error: e, onRetry: () => ref.invalidate(userProfileProvider(userId))),
        data: (p) => ProfileTabsView(
          profile: p,
          header: ProfileHeader(
            profile: p,
            actions: p.isMe
                ? null
                : Align(
                    alignment: Alignment.centerLeft,
                    child: TextButton.icon(
                      key: const Key('public_itineraries'),
                      onPressed: () => context.push('/users/${p.id}/itineraries'),
                      icon: const Icon(Icons.route_outlined),
                      label: const Text(S.publicItineraries),
                    ),
                  ),
          ),
        ),
      ),
    );
  }
}

enum ProfileTab { posts, reposts, collections }

/// Trang cá nhân: đầu trang, hàng ngang Bài viết | Bài đăng lại | Bộ sưu tập, rồi danh sách của tab đang chọn.
/// Bộ sưu tập là riêng tư (ST01) nên tab đó chỉ có trên trang của chính mình.
class ProfileTabsView extends ConsumerStatefulWidget {
  const ProfileTabsView({super.key, required this.profile, required this.header});
  final UserProfile profile;
  final Widget header;

  @override
  ConsumerState<ProfileTabsView> createState() => _ProfileTabsViewState();
}

class _ProfileTabsViewState extends ConsumerState<ProfileTabsView> {
  var _tab = ProfileTab.posts;

  Widget get _top => Column(mainAxisSize: MainAxisSize.min, children: [
        widget.header,
        ProfileTabBar(selected: _tab, showCollections: widget.profile.isMe, onSelected: (t) => setState(() => _tab = t)),
      ]);

  void _refreshProfile() => ref.invalidate(userProfileProvider(widget.profile.id));

  @override
  Widget build(BuildContext context) {
    final id = widget.profile.id;
    switch (_tab) {
      case ProfileTab.posts:
        final source = (kind: 'user', id: id);
        final posts = ref.watch(postListProvider(source));
        final controller = ref.read(postListProvider(source).notifier);
        return RefreshIndicator(
          onRefresh: () async {
            _refreshProfile();
            await controller.refresh();
          },
          child: PagedListView<Post>(
            key: const Key('profile_posts'),
            state: posts,
            onLoadMore: controller.loadMore,
            onRetry: controller.refresh,
            empty: S.noPosts,
            emptyIcon: Icons.photo_library_outlined,
            header: _top,
            itemBuilder: (post) => PostCard(
              key: ValueKey(post.id),
              post: post,
              onChanged: controller.updatePost,
              onDeleted: () => controller.removeWhere((x) => x.id == post.id),
            ),
          ),
        );
      case ProfileTab.reposts:
        final shares = ref.watch(userSharesProvider(id));
        final controller = ref.read(userSharesProvider(id).notifier);
        return RefreshIndicator(
          onRefresh: () async {
            _refreshProfile();
            await controller.refresh();
          },
          child: PagedListView<FeedItem>(
            key: const Key('profile_reposts'),
            state: shares,
            onLoadMore: controller.loadMore,
            onRetry: controller.refresh,
            empty: widget.profile.isMe ? S.noRepostsMine : S.noReposts,
            emptyIcon: Icons.repeat,
            header: _top,
            itemBuilder: (item) => PostCard(
              key: ValueKey(item.key),
              post: item.post,
              sharedBy: item.sharedBy,
              onChanged: controller.updatePost,
              onDeleted: () => controller.removeWhere((x) => x.post.id == item.post.id),
              onUnshared: () => controller.removeWhere((x) => x.key == item.key),
            ),
          ),
        );
      case ProfileTab.collections:
        final data = ref.watch(collectionsProvider);
        return RefreshIndicator(
          onRefresh: () {
            _refreshProfile();
            return ref.refresh(collectionsProvider.future);
          },
          child: ListView(
            key: const Key('profile_collections'),
            physics: const AlwaysScrollableScrollPhysics(),
            padding: const EdgeInsets.only(bottom: 96),
            children: [
              _top,
              ...data.when(
                loading: () => const [SkeletonList(itemCount: 3, shrinkWrap: true)],
                error: (e, _) => [
                  Padding(padding: const EdgeInsets.all(24), child: Text(e is ApiException ? e.message : S.unknownError, textAlign: TextAlign.center)),
                ],
                data: (list) => [
                  Padding(
                    padding: const EdgeInsets.fromLTRB(16, 12, 8, 4),
                    child: Row(children: [
                      const Icon(Icons.lock_outline, size: 16, color: Colors.grey),
                      const SizedBox(width: 6),
                      Expanded(child: Text(S.collectionsOnlyYou, style: Theme.of(context).textTheme.bodySmall)),
                      TextButton.icon(
                        key: const Key('profile_new_collection'),
                        onPressed: () => createCollection(context, ref),
                        icon: const Icon(Icons.create_new_folder_outlined, size: 18),
                        label: const Text(S.newCollection),
                      ),
                    ]),
                  ),
                  ...collectionTiles(context, list),
                ],
              ),
            ],
          ),
        );
    }
  }
}

/// Hàng ngang chọn tab trên trang cá nhân (biểu tượng + chữ, gạch dưới tab đang chọn).
class ProfileTabBar extends StatelessWidget {
  const ProfileTabBar({super.key, required this.selected, required this.onSelected, this.showCollections = true});
  final ProfileTab selected;
  final ValueChanged<ProfileTab> onSelected;
  final bool showCollections;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final tabs = [
      (ProfileTab.posts, Icons.article_outlined, S.posts),
      (ProfileTab.reposts, Icons.repeat, S.reposts),
      if (showCollections) (ProfileTab.collections, Icons.collections_bookmark_outlined, S.collections),
    ];
    return Container(
      color: Colors.white,
      child: Column(mainAxisSize: MainAxisSize.min, children: [
        Divider(height: 1, color: Colors.grey.shade300),
        Row(children: [
          for (final (tab, icon, label) in tabs)
            Expanded(
              child: Semantics(
                selected: tab == selected,
                button: true,
                child: InkWell(
                  key: Key('profile_tab_${tab.name}'),
                  onTap: () => onSelected(tab),
                  child: Container(
                    padding: const EdgeInsets.symmetric(vertical: 10),
                    decoration: BoxDecoration(
                      border: Border(
                        bottom: BorderSide(color: tab == selected ? TourVColors.primary : Colors.transparent, width: 2.5),
                      ),
                    ),
                    child: Column(mainAxisSize: MainAxisSize.min, children: [
                      Icon(icon, size: 22, color: tab == selected ? TourVColors.primary : Colors.grey.shade600),
                      const SizedBox(height: 2),
                      Text(
                        label,
                        maxLines: 1,
                        overflow: TextOverflow.ellipsis,
                        style: theme.textTheme.labelMedium?.copyWith(
                          color: tab == selected ? TourVColors.primary : Colors.grey.shade700,
                          fontWeight: tab == selected ? FontWeight.w700 : FontWeight.w500,
                        ),
                      ),
                    ]),
                  ),
                ),
              ),
            ),
        ]),
      ]),
    );
  }
}

/// XH09: chặn (có hỏi lại) hoặc bỏ chặn.
Future<void> _block(BuildContext context, WidgetRef ref, UserProfile p, {required bool block}) async {
  if (block) {
    final ok = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        content: Text(S.blockConfirm(p.fullName)),
        actions: [
          TextButton(onPressed: () => Navigator.pop(context, false), child: const Text(S.cancel)),
          TextButton(
            style: TextButton.styleFrom(foregroundColor: TourVColors.danger),
            onPressed: () => Navigator.pop(context, true),
            child: const Text(S.block),
          ),
        ],
      ),
    );
    if (ok != true || !context.mounted) return;
  }
  try {
    await ref.read(socialRepositoryProvider).block(p.id, block: block);
    ref.invalidate(userProfileProvider(p.id));
    ref.invalidate(feedProvider(false));
    ref.invalidate(feedProvider(true));
    if (context.mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(block ? S.blockedDone : S.unblockedDone)));
  } on ApiException catch (e) {
    if (context.mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
  }
}

class ProfileHeader extends ConsumerStatefulWidget {
  const ProfileHeader({super.key, required this.profile, this.actions});
  final UserProfile profile;
  final Widget? actions;

  @override
  ConsumerState<ProfileHeader> createState() => _ProfileHeaderState();
}

class _ProfileHeaderState extends ConsumerState<ProfileHeader> {
  bool _busy = false;

  Future<void> _toggleFollow() async {
    if (!await ensureSignedIn(context, ref)) return;
    setState(() => _busy = true);
    try {
      await ref.read(socialRepositoryProvider).follow(widget.profile.id, follow: !widget.profile.isFollowing);
      ref.invalidate(userProfileProvider(widget.profile.id));
      ref.invalidate(feedProvider(false));
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  /// XH10: add = gửi/chấp nhận lời mời; ngược lại = hủy lời mời, từ chối, hủy kết bạn (có hỏi lại trừ khi từ chối).
  Future<void> _friend({required bool add, String? confirm}) async {
    if (!await ensureSignedIn(context, ref) || !mounted) return;
    if (confirm != null) {
      final ok = await showDialog<bool>(
        context: context,
        builder: (context) => AlertDialog(
          content: Text(confirm),
          actions: [
            TextButton(onPressed: () => Navigator.pop(context, false), child: const Text(S.cancel)),
            TextButton(onPressed: () => Navigator.pop(context, true), child: const Text(S.confirm)),
          ],
        ),
      );
      if (ok != true) return;
    }
    setState(() => _busy = true);
    try {
      await ref.read(socialRepositoryProvider).friend(widget.profile.id, add: add);
      ref.invalidate(userProfileProvider(widget.profile.id));
      ref.invalidate(friendRequestsProvider);
      ref.invalidate(feedProvider(false));
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Widget _friendButton(UserProfile p) => switch (p.friend) {
        FriendState.friends => OutlinedButton.icon(
            key: const Key('friend_button'),
            onPressed: _busy ? null : () => _friend(add: false, confirm: S.unfriendConfirm(p.fullName)),
            icon: const Icon(Icons.people_alt),
            label: const Text(S.friends),
          ),
        FriendState.requestSent => OutlinedButton.icon(
            key: const Key('friend_button'),
            onPressed: _busy ? null : () => _friend(add: false, confirm: S.cancelFriendRequestConfirm(p.fullName)),
            icon: const Icon(Icons.schedule_send_outlined),
            label: const Text(S.friendRequestSent),
          ),
        FriendState.requestReceived => FilledButton.icon(
            key: const Key('friend_button'),
            onPressed: _busy ? null : () => _friend(add: true),
            icon: const Icon(Icons.how_to_reg),
            label: const Text(S.accept),
          ),
        FriendState.none => OutlinedButton.icon(
            key: const Key('friend_button'),
            onPressed: _busy ? null : () => _friend(add: true),
            icon: const Icon(Icons.person_add_alt),
            label: const Text(S.addFriend),
          ),
      };

  Widget _count(int n, String label, {VoidCallback? onTap}) => Expanded(
        child: InkWell(
          onTap: onTap,
          borderRadius: BorderRadius.circular(8),
          child: Column(children: [
            Text('$n', style: Theme.of(context).textTheme.titleLarge?.copyWith(fontWeight: FontWeight.w700)),
            Text(label, style: Theme.of(context).textTheme.labelMedium),
          ]),
        ),
      );

  @override
  Widget build(BuildContext context) {
    final p = widget.profile;
    return Container(
      color: Colors.white,
      padding: const EdgeInsets.fromLTRB(16, 8, 16, 16),
      child: Column(children: [
        UserAvatar(name: p.fullName, url: p.avatarUrl, radius: 44),
        const SizedBox(height: 8),
        Text(p.fullName, style: Theme.of(context).textTheme.titleLarge?.copyWith(fontWeight: FontWeight.w700)),
        if (p.bio != null) Padding(padding: const EdgeInsets.only(top: 4), child: Text(p.bio!, textAlign: TextAlign.center)),
        if (p.interests.isNotEmpty)
          Padding(
            padding: const EdgeInsets.only(top: 8),
            child: Wrap(spacing: 6, runSpacing: 4, alignment: WrapAlignment.center, children: [
              for (final i in p.interests) Chip(label: Text(i), visualDensity: VisualDensity.compact),
            ]),
          ),
        const SizedBox(height: 12),
        Row(children: [
          _count(p.postCount, S.posts),
          _count(p.friendCount, S.friends, onTap: () => context.push('/users/${p.id}/friends', extra: p.fullName)),
          _count(p.followerCount, S.followers),
          _count(p.followingCount, S.followingCount),
        ]),
        // Huy hiệu + điểm đóng góp (chốt 06/12/2026).
        if (!p.isBlocked) ProfileBadgesRow(userId: p.id, isMe: p.isMe),
        const SizedBox(height: 12),
        if (p.isBlocked)
          Container(
            width: double.infinity,
            padding: const EdgeInsets.all(12),
            decoration: BoxDecoration(color: TourVColors.danger.withValues(alpha: 0.08), borderRadius: BorderRadius.circular(12)),
            child: Row(children: [
              const Icon(Icons.block, color: TourVColors.danger),
              const SizedBox(width: 8),
              const Expanded(child: Text(S.blockedBanner)),
              TextButton(onPressed: () => _block(context, ref, p, block: false), child: const Text(S.unblock)),
            ]),
          ),
        if (!p.isMe && !p.isBlocked && p.friend == FriendState.requestReceived)
          Padding(
            padding: const EdgeInsets.only(bottom: 8),
            child: Row(children: [
              Expanded(child: Text(S.friendRequestFrom(p.fullName))),
              TextButton(
                key: const Key('decline_friend'),
                onPressed: _busy ? null : () => _friend(add: false),
                child: const Text(S.decline),
              ),
            ]),
          ),
        if (!p.isMe && !p.isBlocked)
          Row(children: [
            Expanded(
              child: p.isFollowing
                  ? OutlinedButton(onPressed: _busy ? null : _toggleFollow, child: const Text(S.unfollow))
                  : FilledButton(key: const Key('follow_button'), onPressed: _busy ? null : _toggleFollow, child: const Text(S.follow)),
            ),
            const SizedBox(width: 8),
            Expanded(child: _friendButton(p)),
          ]),
        ?widget.actions,
      ]),
    );
  }
}

/// XH05: tìm người dùng (không cần dấu) và hashtag; kèm tối đa 5 địa điểm khớp (DD01) để gõ tên nơi không bị trống.
class SearchScreen extends ConsumerStatefulWidget {
  const SearchScreen({super.key});
  @override
  ConsumerState<SearchScreen> createState() => _SearchScreenState();
}

class _SearchScreenState extends ConsumerState<SearchScreen> {
  Timer? _debounce;
  List<UserSummary> _users = const [];
  List<Hashtag> _tags = const [];
  List<PlaceSummary> _places = const [];
  bool _loading = false;

  @override
  void dispose() {
    _debounce?.cancel();
    super.dispose();
  }

  void _onChanged(String q) {
    _debounce?.cancel();
    _debounce = Timer(const Duration(milliseconds: 350), () => _search(q.trim()));
  }

  Future<void> _search(String q) async {
    if (q.isEmpty) {
      setState(() {
        _users = const [];
        _tags = const [];
        _places = const [];
      });
      return;
    }
    setState(() => _loading = true);
    final repo = ref.read(socialRepositoryProvider);
    try {
      final tag = q.startsWith('#') ? q.substring(1) : q;
      final results = await Future.wait([
        q.startsWith('#') ? Future.value(<UserSummary>[]) : repo.searchUsers(q),
        repo.searchHashtags(tag),
        q.startsWith('#')
            ? Future.value(<PlaceSummary>[])
            : ref.read(placesRepositoryProvider).search(PlaceFilter(q: q), size: 5).then((p) => p.items),
      ]);
      if (!mounted) return;
      setState(() {
        _users = results[0] as List<UserSummary>;
        _tags = results[1] as List<Hashtag>;
        _places = results[2] as List<PlaceSummary>;
      });
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(
          title: TextField(
            key: const Key('search_input'),
            autofocus: true,
            onChanged: _onChanged,
            decoration: const InputDecoration(hintText: S.searchHint, border: InputBorder.none, filled: false),
          ),
        ),
        body: Column(children: [
          if (_loading) const LinearProgressIndicator(minHeight: 2),
          Expanded(
            child: ListView(children: [
              if (_users.isNotEmpty) ListTile(title: Text(S.users, style: Theme.of(context).textTheme.titleSmall)),
              for (final u in _users)
                ListTile(
                  leading: UserAvatar(name: u.fullName, url: u.avatarUrl),
                  title: Text(u.fullName),
                  onTap: () => context.push('/users/${u.id}'),
                ),
              if (_tags.isNotEmpty) ListTile(title: Text(S.hashtags, style: Theme.of(context).textTheme.titleSmall)),
              for (final t in _tags)
                ListTile(
                  leading: const CircleAvatar(backgroundColor: TourVColors.field, child: Text('#', style: TextStyle(color: TourVColors.primary))),
                  title: Text('#${t.display}'),
                  subtitle: Text(S.hashtagPosts(t.postCount)),
                  onTap: () => context.push('/hashtags/${Uri.encodeComponent(t.tag)}'),
                ),
              if (_places.isNotEmpty) ListTile(title: Text(S.searchPlacesSection, style: Theme.of(context).textTheme.titleSmall)),
              for (final p in _places)
                ListTile(
                  key: Key('search_place_${p.id}'),
                  leading: const CircleAvatar(backgroundColor: TourVColors.field, child: Icon(Icons.place_outlined, color: TourVColors.primary)),
                  title: Text(p.name),
                  subtitle: Text([p.categoryName, ?p.provinceName].join(' · ')),
                  onTap: () => context.push('/places/${p.id}'),
                ),
              if (!_loading && _users.isEmpty && _tags.isEmpty && _places.isEmpty)
                const EmptyState(icon: Icons.search_off_rounded, title: S.noResults, message: S.searchNoResultsHint),
            ]),
          ),
        ]),
      );
}

class HashtagScreen extends ConsumerWidget {
  const HashtagScreen({super.key, required this.tag});
  final String tag;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final source = (kind: 'hashtag', id: tag);
    final state = ref.watch(postListProvider(source));
    final controller = ref.read(postListProvider(source).notifier);
    return Scaffold(
      appBar: AppBar(title: Text('#$tag')),
      body: RefreshIndicator(
        onRefresh: controller.refresh,
        child: PagedListView<Post>(
          state: state,
          onLoadMore: controller.loadMore,
          onRetry: controller.refresh,
          empty: S.noPosts,
          emptyIcon: Icons.photo_library_outlined,
          itemBuilder: (p) => PostCard(key: ValueKey(p.id), post: p, onChanged: controller.updatePost),
        ),
      ),
    );
  }
}

/// XH07: danh sách thông báo; mở màn hình là đánh dấu đã đọc.
class NotificationsScreen extends ConsumerStatefulWidget {
  const NotificationsScreen({super.key});
  @override
  ConsumerState<NotificationsScreen> createState() => _NotificationsScreenState();
}

class _NotificationsScreenState extends ConsumerState<NotificationsScreen> {
  @override
  void initState() {
    super.initState();
    Future.microtask(() async {
      try {
        await ref.read(socialRepositoryProvider).markAllRead();
        ref.read(unreadCountProvider.notifier).clear();
      } on ApiException {
        // không quan trọng
      }
    });
  }

  void _open(AppNotification n) {
    if (n.postId != null) {
      context.push('/posts/${n.postId}');
    } else if (n.type.startsWith('season') && n.targetId != null) {
      context.push('/seasons/${n.targetId}');
    } else if (n.type.startsWith('safetyTimer')) {
      // AT04: someone else's timer -> their profile; my own reminder -> the Safety tab
      if (n.actor != null) {
        context.push('/users/${n.actor!.id}');
      } else {
        context.go('/safety');
      }
    } else if (n.type == 'friendRequest') {
      context.push('/friend-requests');
    } else if ((n.type == 'follow' || n.type == 'friendAccepted') && n.actor != null) {
      context.push('/users/${n.actor!.id}');
    } else if (n.type.startsWith('proposal')) {
      context.push('/my-proposals');
    } else if (n.type.startsWith('sos') && n.targetId != null) {
      context.push('/sos/${n.targetId}');
    } else if (n.type == 'groupItinerary' && n.targetId != null) {
      context.push('/itineraries/${n.targetId}');
    } else if (n.type == 'groupInvite' && n.targetId != null) {
      context.push('/groups/${n.targetId}');
    } else if (n.type == 'groupMemberInvite') {
      context.push('/group-invites');
    } else if (n.type == 'groupExpense' && n.targetId != null) {
      context.push('/groups/${n.targetId}/expenses');
    } else if (n.type == 'groupMeetup' && n.targetId != null) {
      context.push('/groups/${n.targetId}');
    } else if (n.type == 'groupPoll' && n.targetId != null) {
      context.push('/groups/${n.targetId}/polls');
    }
  }

  @override
  Widget build(BuildContext context) {
    final state = ref.watch(notificationsProvider);
    final controller = ref.read(notificationsProvider.notifier);
    return Scaffold(
      appBar: AppBar(title: const Text(S.notifications)),
      body: RefreshIndicator(
        onRefresh: controller.refresh,
        child: PagedListView<AppNotification>(
          state: state,
          onLoadMore: controller.loadMore,
          onRetry: controller.refresh,
          empty: S.noNotifications,
          emptyIcon: Icons.notifications_none,
          padding: EdgeInsets.zero,
          itemBuilder: (n) => ListTile(
            tileColor: n.isRead ? null : TourVColors.field,
            leading: n.actor == null
                ? const CircleAvatar(child: Icon(Icons.notifications_outlined))
                : UserAvatar(name: n.actor!.fullName, url: n.actor!.avatarUrl),
            title: Text(n.text),
            subtitle: Text(timeLabel(n.createdAt)),
            onTap: () => _open(n),
          ),
        ),
      ),
    );
  }
}
