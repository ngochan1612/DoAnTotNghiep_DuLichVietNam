import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_exception.dart';
import '../../../core/l10n/strings_vi.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/utils/format.dart';
import '../../../core/widgets/state_views.dart';
import '../../social/presentation/widgets/social_widgets.dart' show UserAvatar;
import '../data/group_collab_repository.dart';

String _when(DateTime d) => '${d.hour.toString().padLeft(2, '0')}:${d.minute.toString().padLeft(2, '0')} · ${formatDay(d)}';

/// Thảo luận / ghi chú của nhóm (chốt 13/12/2026): chỉ REST, không realtime (kéo xuống để tải lại), không phải nhắn tin riêng.
/// Tin ≤ 500 ký tự; trưởng nhóm ghim tin quan trọng; người viết hoặc trưởng nhóm xóa tin.
class GroupDiscussionScreen extends ConsumerStatefulWidget {
  const GroupDiscussionScreen({super.key, required this.groupId});
  final String groupId;

  @override
  ConsumerState<GroupDiscussionScreen> createState() => _GroupDiscussionScreenState();
}

class _GroupDiscussionScreenState extends ConsumerState<GroupDiscussionScreen> {
  static const _max = 500;
  final _text = TextEditingController();
  GroupMessagesPage? _first;
  final _older = <GroupMessage>[];
  String? _cursor;
  Object? _error;
  bool _loadingMore = false;
  bool _sending = false;

  GroupCollabRepository get _repo => ref.read(groupCollabRepositoryProvider);

  @override
  void initState() {
    super.initState();
    _refresh();
  }

  @override
  void dispose() {
    _text.dispose();
    super.dispose();
  }

  Future<void> _refresh() async {
    try {
      final page = await _repo.messages(widget.groupId);
      if (!mounted) return;
      setState(() {
        _first = page;
        _older.clear();
        _cursor = page.nextCursor;
        _error = null;
      });
    } catch (e) {
      if (mounted) setState(() => _error = e);
    }
  }

  Future<void> _loadMore() async {
    if (_cursor == null || _loadingMore) return;
    setState(() => _loadingMore = true);
    try {
      final page = await _repo.messages(widget.groupId, cursor: _cursor);
      if (mounted) {
        setState(() {
          _older.addAll(page.items);
          _cursor = page.nextCursor;
        });
      }
    } on ApiException catch (e) {
      if (mounted) showToast(context, e.message, error: true);
    } finally {
      if (mounted) setState(() => _loadingMore = false);
    }
  }

  Future<void> _send() async {
    final content = _text.text.trim();
    if (content.isEmpty || content.length > _max) return showToast(context, S.discussionInvalid, error: true);
    setState(() => _sending = true);
    try {
      await _repo.postMessage(widget.groupId, content);
      _text.clear();
      await _refresh();
    } on ApiException catch (e) {
      if (mounted) showToast(context, e.message, error: true);
    } finally {
      if (mounted) setState(() => _sending = false);
    }
  }

  Future<void> _act(Future<void> Function() action) async {
    try {
      await action();
      await _refresh();
    } on ApiException catch (e) {
      if (mounted) showToast(context, e.message, error: true);
    }
  }

  Future<void> _delete(GroupMessage m) async {
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        content: const Text(S.discussionDeleteConfirm),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text(S.cancel)),
          TextButton(onPressed: () => Navigator.pop(ctx, true), child: const Text(S.delete)),
        ],
      ),
    );
    if (ok == true) await _act(() => _repo.deleteMessage(widget.groupId, m.id));
  }

  Widget _tile(GroupMessage m, bool isLeader) => MessageTile(
        message: m,
        canPin: isLeader,
        onPin: () => _act(() => _repo.pinMessage(widget.groupId, m.id, !m.isPinned)),
        onDelete: () => _delete(m),
      );

  @override
  Widget build(BuildContext context) {
    final first = _first;
    final theme = Theme.of(context);
    Widget body;
    if (first == null && _error != null) {
      body = ErrorState(error: _error!, onRetry: _refresh);
    } else if (first == null) {
      body = const SkeletonList();
    } else {
      final items = [...first.items, ..._older];
      body = RefreshIndicator(
        onRefresh: _refresh,
        child: items.isEmpty
            ? ListView(children: const [
                EmptyState(icon: Icons.forum_outlined, title: S.discussionEmpty, message: S.discussionEmptyHint),
              ])
            : ListView(padding: const EdgeInsets.only(bottom: TourVSpacing.l), children: [
                Padding(
                  padding: const EdgeInsets.fromLTRB(TourVSpacing.l, TourVSpacing.s, TourVSpacing.l, 0),
                  child: Text(S.discussionNotRealtime, style: theme.textTheme.bodySmall?.copyWith(color: TourVColors.inkSecondary)),
                ),
                if (first.pinned.isNotEmpty) ...[
                  Padding(
                    padding: const EdgeInsets.fromLTRB(TourVSpacing.l, TourVSpacing.m, TourVSpacing.l, TourVSpacing.xs),
                    child: Text(S.discussionPinned, style: theme.textTheme.titleSmall),
                  ),
                  Container(
                    margin: const EdgeInsets.symmetric(horizontal: TourVSpacing.l),
                    decoration: BoxDecoration(color: TourVColors.field, borderRadius: TourVRadius.card),
                    child: Column(children: [for (final m in first.pinned) _tile(m, first.isLeader)]),
                  ),
                  const Divider(height: TourVSpacing.xl),
                ],
                for (final m in items) _tile(m, first.isLeader),
                if (_cursor != null)
                  Center(
                    child: TextButton(
                      key: const Key('discussion_older'),
                      onPressed: _loadingMore ? null : _loadMore,
                      child: const Text(S.discussionOlder),
                    ),
                  ),
              ]),
      );
    }
    return Scaffold(
      appBar: AppBar(title: const Text(S.groupDiscussion)),
      body: Column(children: [
        Expanded(child: body),
        SafeArea(
          top: false,
          child: Padding(
            padding: const EdgeInsets.fromLTRB(TourVSpacing.l, TourVSpacing.s, TourVSpacing.s, TourVSpacing.s),
            child: Row(crossAxisAlignment: CrossAxisAlignment.end, children: [
              Expanded(
                child: TextField(
                  key: const Key('discussion_input'),
                  controller: _text,
                  minLines: 1,
                  maxLines: 4,
                  maxLength: _max,
                  textCapitalization: TextCapitalization.sentences,
                  decoration: const InputDecoration(hintText: S.discussionHint, counterText: ''),
                ),
              ),
              IconButton(
                key: const Key('discussion_send'),
                tooltip: S.discussionSend,
                onPressed: _sending ? null : _send,
                icon: const Icon(Icons.send, color: TourVColors.primary),
              ),
            ]),
          ),
        ),
      ]),
    );
  }
}

/// Một tin: ảnh đại diện, tên, giờ, nội dung; menu Ghim (trưởng nhóm) / Xóa (người viết hoặc trưởng nhóm).
class MessageTile extends StatelessWidget {
  const MessageTile({super.key, required this.message, required this.canPin, required this.onPin, required this.onDelete});
  final GroupMessage message;
  final bool canPin;
  final VoidCallback onPin;
  final VoidCallback onDelete;

  @override
  Widget build(BuildContext context) {
    final m = message;
    final theme = Theme.of(context);
    return ListTile(
      leading: UserAvatar(name: m.author.fullName, url: m.author.avatarUrl),
      title: Row(children: [
        Flexible(child: Text(m.author.fullName, overflow: TextOverflow.ellipsis, style: theme.textTheme.titleSmall)),
        if (m.isPinned) ...[
          const SizedBox(width: TourVSpacing.xs),
          const Icon(Icons.push_pin, size: 14, color: TourVColors.primary),
        ],
      ]),
      subtitle: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
        const SizedBox(height: 2),
        Text(m.content, style: theme.textTheme.bodyMedium?.copyWith(color: TourVColors.ink)),
        const SizedBox(height: 2),
        Text(_when(m.createdAt), style: theme.textTheme.bodySmall?.copyWith(color: TourVColors.inkSecondary)),
      ]),
      trailing: canPin || m.canDelete
          ? PopupMenuButton<String>(
              onSelected: (v) => v == 'pin' ? onPin() : onDelete(),
              itemBuilder: (_) => [
                if (canPin) PopupMenuItem(value: 'pin', child: Text(m.isPinned ? S.discussionUnpin : S.discussionPin)),
                if (m.canDelete) const PopupMenuItem(value: 'delete', child: Text(S.discussionDelete)),
              ],
            )
          : null,
    );
  }
}
