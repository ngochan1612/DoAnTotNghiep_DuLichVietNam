import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/api/api_exception.dart';
import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/theme/app_theme.dart';
import '../../data/social_repository.dart';
import '../providers/social_providers.dart';
import '../widgets/social_widgets.dart';
import '../../../../core/widgets/state_views.dart';

/// XH10: danh sách bạn bè của một người.
class FriendsScreen extends ConsumerWidget {
  const FriendsScreen({super.key, required this.userId, this.name});
  final String userId;
  final String? name;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final friends = ref.watch(friendsProvider(userId));
    return Scaffold(
      appBar: AppBar(title: Text(name == null ? S.friends : '${S.friends} · $name')),
      body: friends.when(
        loading: () => const SkeletonList(),
        error: (e, _) => ErrorState(error: e, onRetry: () => ref.invalidate(friendsProvider(userId))),
        data: (list) => list.isEmpty
            ? const Center(child: Text(S.noFriends))
            : ListView(children: [
                for (final u in list)
                  ListTile(
                    leading: UserAvatar(name: u.fullName, url: u.avatarUrl),
                    title: Text(u.fullName),
                    onTap: () => context.push('/users/${u.id}'),
                  ),
              ]),
      ),
    );
  }
}

/// XH10: lời mời đã nhận (chấp nhận / từ chối) và đã gửi (hủy).
class FriendRequestsScreen extends ConsumerStatefulWidget {
  const FriendRequestsScreen({super.key});
  @override
  ConsumerState<FriendRequestsScreen> createState() => _FriendRequestsScreenState();
}

class _FriendRequestsScreenState extends ConsumerState<FriendRequestsScreen> {
  final _busy = <String>{};

  Future<void> _answer(String userId, {required bool add}) async {
    setState(() => _busy.add(userId));
    try {
      await ref.read(socialRepositoryProvider).friend(userId, add: add);
      ref.invalidate(friendRequestsProvider);
      ref.invalidate(userProfileProvider(userId));
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    } finally {
      if (mounted) setState(() => _busy.remove(userId));
    }
  }

  @override
  Widget build(BuildContext context) {
    final requests = ref.watch(friendRequestsProvider);
    return Scaffold(
      appBar: AppBar(title: const Text(S.friendRequests)),
      body: requests.when(
        loading: () => const SkeletonList(),
        error: (e, _) => ErrorState(error: e, onRetry: () => ref.invalidate(friendRequestsProvider)),
        data: (r) => RefreshIndicator(
          onRefresh: () => ref.refresh(friendRequestsProvider.future),
          child: ListView(children: [
            if (r.incoming.isEmpty && r.outgoing.isEmpty)
              const Padding(padding: EdgeInsets.all(32), child: Text(S.noFriendRequests, textAlign: TextAlign.center)),
            if (r.incoming.isNotEmpty) const _Header(S.friendRequestsReceived),
            for (final q in r.incoming)
              ListTile(
                key: ValueKey('in-${q.user.id}'),
                leading: UserAvatar(name: q.user.fullName, url: q.user.avatarUrl),
                title: Text(q.user.fullName),
                subtitle: Text(timeLabel(q.since)),
                onTap: () => context.push('/users/${q.user.id}'),
                trailing: Row(mainAxisSize: MainAxisSize.min, children: [
                  TextButton(
                    onPressed: _busy.contains(q.user.id) ? null : () => _answer(q.user.id, add: false),
                    child: const Text(S.decline),
                  ),
                  FilledButton(
                    style: TourVTheme.compactFilled,
                    onPressed: _busy.contains(q.user.id) ? null : () => _answer(q.user.id, add: true),
                    child: const Text(S.accept),
                  ),
                ]),
              ),
            if (r.outgoing.isNotEmpty) const _Header(S.friendRequestsSent),
            for (final q in r.outgoing)
              ListTile(
                key: ValueKey('out-${q.user.id}'),
                leading: UserAvatar(name: q.user.fullName, url: q.user.avatarUrl),
                title: Text(q.user.fullName),
                subtitle: Text(timeLabel(q.since)),
                onTap: () => context.push('/users/${q.user.id}'),
                trailing: TextButton(
                  onPressed: _busy.contains(q.user.id) ? null : () => _answer(q.user.id, add: false),
                  child: const Text(S.cancel),
                ),
              ),
          ]),
        ),
      ),
    );
  }
}

class _Header extends StatelessWidget {
  const _Header(this.text);
  final String text;
  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.fromLTRB(16, 16, 16, 4),
        child: Text(text, style: Theme.of(context).textTheme.titleSmall),
      );
}

/// XH09: người mình đã chặn, bỏ chặn tại chỗ.
final blockedUsersProvider = FutureProvider.autoDispose((ref) => ref.watch(socialRepositoryProvider).blockedUsers());

class BlockedUsersScreen extends ConsumerWidget {
  const BlockedUsersScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final list = ref.watch(blockedUsersProvider);
    return Scaffold(
      appBar: AppBar(title: const Text(S.blockedUsers)),
      body: list.when(
        loading: () => const SkeletonList(),
        error: (e, _) => ErrorState(error: e, onRetry: () => ref.invalidate(blockedUsersProvider)),
        data: (users) => users.isEmpty
            ? const Center(child: Text(S.noBlockedUsers))
            : ListView(children: [
                for (final u in users)
                  ListTile(
                    leading: UserAvatar(name: u.fullName, url: u.avatarUrl),
                    title: Text(u.fullName),
                    trailing: TextButton(
                      onPressed: () async {
                        try {
                          await ref.read(socialRepositoryProvider).block(u.id, block: false);
                          ref.invalidate(blockedUsersProvider);
                          ref.invalidate(userProfileProvider(u.id));
                        } on ApiException catch (e) {
                          if (context.mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
                        }
                      },
                      child: const Text(S.unblock),
                    ),
                  ),
              ]),
      ),
    );
  }
}
