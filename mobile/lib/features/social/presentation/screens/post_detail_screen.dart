import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/api/api_exception.dart';
import '../../../../core/l10n/strings_vi.dart';
import '../../../auth/presentation/widgets/require_login.dart';
import '../../data/social_repository.dart';
import '../../domain/social_models.dart';
import '../providers/social_providers.dart';
import '../widgets/social_widgets.dart';
import '../../../../core/widgets/state_views.dart';
import 'feed_screen.dart';

/// XH03: bài viết và bình luận (một cấp trả lời).
class PostDetailScreen extends ConsumerStatefulWidget {
  const PostDetailScreen({super.key, required this.postId});
  final String postId;

  @override
  ConsumerState<PostDetailScreen> createState() => _PostDetailScreenState();
}

class _PostDetailScreenState extends ConsumerState<PostDetailScreen> {
  final _input = TextEditingController();
  final _focus = FocusNode();
  CommentItem? _replyTo;
  bool _sending = false;

  @override
  void dispose() {
    _input.dispose();
    _focus.dispose();
    super.dispose();
  }

  Future<void> _send() async {
    final text = _input.text.trim();
    if (text.isEmpty || !await ensureSignedIn(context, ref)) return;
    setState(() => _sending = true);
    try {
      await ref.read(socialRepositoryProvider).addComment(widget.postId, text, parentId: _replyTo?.id);
      _input.clear();
      setState(() => _replyTo = null);
      ref.invalidate(postProvider(widget.postId));
      await ref.read(commentsProvider(widget.postId).notifier).refresh();
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.fieldError('content') ?? e.message)));
    } finally {
      if (mounted) setState(() => _sending = false);
    }
  }

  Future<void> _delete(CommentItem c) async {
    try {
      await ref.read(socialRepositoryProvider).deleteComment(c.id);
      ref.invalidate(postProvider(widget.postId));
      await ref.read(commentsProvider(widget.postId).notifier).refresh();
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    }
  }

  Widget _comment(CommentItem c, {bool isReply = false}) => Padding(
        padding: EdgeInsets.fromLTRB(isReply ? 56 : 16, 6, 8, 6),
        child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
          GestureDetector(
            onTap: () => context.push('/users/${c.author.id}'),
            child: UserAvatar(name: c.author.fullName, url: c.author.avatarUrl, radius: isReply ? 14 : 18),
          ),
          const SizedBox(width: 10),
          Expanded(
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Container(
                padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
                decoration: BoxDecoration(color: Colors.grey.shade100, borderRadius: BorderRadius.circular(14)),
                child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text(c.author.fullName, style: const TextStyle(fontWeight: FontWeight.w600)),
                  Text(c.content),
                ]),
              ),
              Row(children: [
                Text(timeLabel(c.createdAt), style: Theme.of(context).textTheme.labelSmall),
                TextButton(
                  onPressed: () {
                    setState(() => _replyTo = c);
                    _focus.requestFocus();
                  },
                  child: const Text(S.reply),
                ),
                if (c.isMine) TextButton(onPressed: () => _delete(c), child: const Text(S.delete)),
              ]),
            ]),
          ),
        ]),
      );

  @override
  Widget build(BuildContext context) {
    final post = ref.watch(postProvider(widget.postId));
    final comments = ref.watch(commentsProvider(widget.postId));
    final controller = ref.read(commentsProvider(widget.postId).notifier);

    return Scaffold(
      appBar: AppBar(title: const Text(S.comments)),
      body: Column(children: [
        Expanded(
          child: post.when(
            loading: () => const SkeletonList(),
            error: (e, _) => ErrorState(error: e, onRetry: () => ref.invalidate(postProvider(widget.postId))),
            data: (p) => RefreshIndicator(
              onRefresh: () async {
                ref.invalidate(postProvider(widget.postId));
                await controller.refresh();
              },
              child: PagedListView<CommentItem>(
                state: comments,
                onLoadMore: controller.loadMore,
                onRetry: controller.refresh,
                empty: S.noComments,
                emptyIcon: Icons.chat_bubble_outline,
                padding: const EdgeInsets.only(bottom: 16),
                header: PostCard(
                  post: p,
                  openOnTap: false,
                  onChanged: (_) => ref.invalidate(postProvider(widget.postId)),
                  onDeleted: () => context.pop(),
                ),
                itemBuilder: (c) => Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  _comment(c),
                  for (final r in c.replies) _comment(r, isReply: true),
                ]),
              ),
            ),
          ),
        ),
        SafeArea(
          top: false,
          child: Container(
            color: Colors.white,
            padding: const EdgeInsets.fromLTRB(12, 6, 6, 6),
            child: Column(mainAxisSize: MainAxisSize.min, children: [
              if (_replyTo != null)
                Row(children: [
                  Expanded(child: Text(S.replyingTo(_replyTo!.author.fullName), style: Theme.of(context).textTheme.labelMedium)),
                  IconButton(icon: const Icon(Icons.close, size: 18), onPressed: () => setState(() => _replyTo = null)),
                ]),
              Row(children: [
                Expanded(
                  child: TextField(
                    key: const Key('comment_input'),
                    controller: _input,
                    focusNode: _focus,
                    maxLength: 1000,
                    minLines: 1,
                    maxLines: 4,
                    decoration: const InputDecoration(hintText: S.writeComment, counterText: ''),
                  ),
                ),
                IconButton(
                  key: const Key('send_comment'),
                  onPressed: _sending ? null : _send,
                  icon: const Icon(Icons.send),
                ),
              ]),
            ]),
          ),
        ),
      ]),
    );
  }
}
