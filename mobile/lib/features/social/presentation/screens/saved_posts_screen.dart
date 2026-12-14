import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/l10n/strings_vi.dart';
import '../../domain/social_models.dart';
import '../providers/social_providers.dart';
import '../widgets/social_widgets.dart';
import 'feed_screen.dart' show PagedListView;

/// Bài viết đã lưu, lưu gần nhất trước. Chỉ mình người dùng thấy danh sách này.
/// Bỏ lưu ở đây thì bài vẫn còn trên màn hình (để lưu lại nếu lỡ tay), kéo xuống làm mới thì mất.
class SavedPostsScreen extends ConsumerWidget {
  const SavedPostsScreen({super.key});

  static const source = (kind: 'saved', id: '');

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final state = ref.watch(postListProvider(source));
    final controller = ref.read(postListProvider(source).notifier);
    return Scaffold(
      appBar: AppBar(
        title: const Text(S.savedPosts),
        bottom: const PreferredSize(
          preferredSize: Size.fromHeight(20),
          child: Padding(padding: EdgeInsets.only(bottom: 6), child: Text(S.savedPostsHint, style: TextStyle(fontSize: 12))),
        ),
      ),
      body: RefreshIndicator(
        onRefresh: controller.refresh,
        child: PagedListView<Post>(
          state: state,
          onLoadMore: controller.loadMore,
          onRetry: controller.refresh,
          empty: S.noSavedPosts,
          emptyIcon: Icons.bookmark_border,
          itemBuilder: (p) => PostCard(key: ValueKey(p.id), post: p, onChanged: controller.updatePost),
        ),
      ),
    );
  }
}
