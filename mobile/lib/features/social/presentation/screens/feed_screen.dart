import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/l10n/strings_vi.dart';
import '../../../auth/presentation/providers/auth_controller.dart';
import '../../../auth/presentation/widgets/require_login.dart';
import '../../domain/social_models.dart';
import '../providers/social_providers.dart';
import '../widgets/social_widgets.dart';
import '../../../../core/widgets/state_views.dart';
import '../../../../core/theme/app_theme.dart';

/// XH02: bảng tin. Khách chỉ xem tab Khám phá (bài công khai).
class FeedScreen extends ConsumerWidget {
  const FeedScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final signedIn = ref.watch(authControllerProvider.select((a) => a.value?.isSignedIn ?? false));
    final unread = ref.watch(unreadCountProvider);
    ref.watch(realtimeProvider);
    ref.listen(incomingNotificationProvider, (_, next) {
      final text = next.value;
      if (text != null) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(text)));
    });

    return DefaultTabController(
      length: signedIn ? 2 : 1,
      child: Scaffold(
        appBar: AppBar(
          title: const Text(S.tabFeed),
          actions: [
            IconButton(tooltip: S.search, onPressed: () => context.push('/search'), icon: const Icon(Icons.search)),
            if (signedIn)
              IconButton(
                tooltip: S.notifications,
                onPressed: () => context.push('/notifications'),
                icon: Badge(isLabelVisible: unread > 0, label: Text('$unread'), child: const Icon(Icons.notifications_outlined)),
              ),
          ],
          bottom: TabBar(tabs: [
            if (signedIn) const Tab(text: S.following),
            const Tab(text: S.explore),
          ]),
        ),
        floatingActionButton: FloatingActionButton(
          key: const Key('compose_post'),
          tooltip: S.newPost,
          onPressed: () async {
            if (await ensureSignedIn(context, ref) && context.mounted) context.push('/compose');
          },
          child: const Icon(Icons.edit_outlined),
        ),
        body: TabBarView(children: [
          if (signedIn) const _FeedList(explore: false),
          const _FeedList(explore: true),
        ]),
      ),
    );
  }
}

class _FeedList extends ConsumerWidget {
  const _FeedList({required this.explore});
  final bool explore;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final state = ref.watch(feedProvider(explore));
    final controller = ref.read(feedProvider(explore).notifier);
    return RefreshIndicator(
      onRefresh: controller.refresh,
      child: PagedListView<FeedItem>(
        state: state,
        onLoadMore: controller.loadMore,
        onRetry: controller.refresh,
        empty: explore ? S.emptyFeedExplore : S.emptyFeedFollowing,
        emptyIcon: explore ? Icons.travel_explore : Icons.people_outline,
        skeletonWithImage: true,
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
  }
}

/// Danh sách phân trang dùng chung: tải thêm khi cuộn gần cuối, hiện lỗi và nút thử lại.
class PagedListView<T> extends StatelessWidget {
  const PagedListView({
    super.key,
    required this.state,
    required this.onLoadMore,
    required this.onRetry,
    required this.itemBuilder,
    required this.empty,
    this.header,
    this.padding = const EdgeInsets.only(bottom: 96),
    this.emptyIcon = Icons.inbox_outlined,
    this.skeletonWithImage = false,
  });

  final PagedState<T> state;
  final VoidCallback onLoadMore;
  final Future<void> Function() onRetry;
  final Widget Function(T item) itemBuilder;
  final String empty;
  final Widget? header;
  final EdgeInsets padding;

  /// Biểu tượng của màn hình trống (hướng dẫn người dùng làm gì tiếp).
  final IconData emptyIcon;

  /// Khung xương có ô ảnh lớn (bảng tin) khi đang tải lần đầu.
  final bool skeletonWithImage;

  @override
  Widget build(BuildContext context) {
    final extra = header == null ? 0 : 1;
    return NotificationListener<ScrollNotification>(
      onNotification: (n) {
        if (n.metrics.pixels > n.metrics.maxScrollExtent - 600) onLoadMore();
        return false;
      },
      child: ListView.builder(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: padding,
        itemCount: state.items.length + 1 + extra,
        itemBuilder: (context, i) {
          if (header != null && i == 0) return header!;
          final index = i - extra;
          if (index < state.items.length) return itemBuilder(state.items[index]);
          if (state.error != null) {
            // Chưa có gì: lỗi chiếm cả màn hình; đã có bài: một dòng lỗi gọn ở cuối danh sách.
            return state.items.isEmpty
                ? EmptyState(
                    icon: Icons.cloud_off_outlined,
                    title: S.errorTitle,
                    message: state.error,
                    actionLabel: S.retry,
                    onAction: onRetry,
                  )
                : Padding(
                    padding: const EdgeInsets.symmetric(horizontal: TourVSpacing.l),
                    child: Row(children: [
                      Expanded(child: Text(state.error!, style: Theme.of(context).textTheme.bodySmall)),
                      TextButton(onPressed: onRetry, child: const Text(S.retry)),
                    ]),
                  );
          }
          if (state.loading) {
            return SkeletonList(
              itemCount: state.items.isEmpty ? 3 : 1,
              withImage: skeletonWithImage,
              shrinkWrap: true,
            );
          }
          if (state.items.isEmpty) return EmptyState(icon: emptyIcon, title: empty);
          return const SizedBox(height: 24);
        },
      ),
    );
  }
}
