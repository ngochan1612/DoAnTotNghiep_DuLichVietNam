import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_exception.dart';
import '../../../core/l10n/strings_vi.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/state_views.dart';
import '../data/group_collab_repository.dart';

/// Bình chọn nhanh của nhóm (chốt 13/12/2026): 2–6 lựa chọn, mỗi người một phiếu, đổi được tới khi người tạo hoặc trưởng nhóm đóng.
/// Kết quả là thanh phần trăm. Không realtime: kéo xuống để tải lại.
class GroupPollsScreen extends ConsumerWidget {
  const GroupPollsScreen({super.key, required this.groupId});
  final String groupId;

  Future<void> _run(BuildContext context, WidgetRef ref, Future<void> Function() action) async {
    try {
      await action();
      ref.invalidate(groupPollsProvider(groupId));
    } on ApiException catch (e) {
      if (context.mounted) showToast(context, e.message, error: true);
    }
  }

  Future<bool> _confirm(BuildContext context, String text, String action) async =>
      await showDialog<bool>(
        context: context,
        builder: (ctx) => AlertDialog(
          content: Text(text),
          actions: [
            TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text(S.cancel)),
            TextButton(onPressed: () => Navigator.pop(ctx, true), child: Text(action)),
          ],
        ),
      ) ==
      true;

  Future<void> _create(BuildContext context, WidgetRef ref) async {
    final created = await showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => CreatePollSheet(groupId: groupId),
    );
    if (created == true) ref.invalidate(groupPollsProvider(groupId));
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final data = ref.watch(groupPollsProvider(groupId));
    final repo = ref.read(groupCollabRepositoryProvider);
    return Scaffold(
      appBar: AppBar(title: const Text(S.groupPolls)),
      floatingActionButton: FloatingActionButton.extended(
        key: const Key('poll_new'),
        onPressed: () => _create(context, ref),
        icon: const Icon(Icons.add),
        label: const Text(S.pollNew),
      ),
      body: data.when(
        loading: () => const SkeletonList(),
        error: (e, _) => ErrorState(error: e, onRetry: () => ref.invalidate(groupPollsProvider(groupId))),
        data: (polls) => RefreshIndicator(
          onRefresh: () => ref.refresh(groupPollsProvider(groupId).future),
          child: polls.isEmpty
              ? ListView(children: const [
                  EmptyState(icon: Icons.how_to_vote_outlined, title: S.pollEmpty, message: S.pollEmptyHint),
                ])
              : ListView(
                  padding: const EdgeInsets.fromLTRB(TourVSpacing.l, TourVSpacing.s, TourVSpacing.l, 96),
                  children: [
                    Text(S.pollTapToVote, style: Theme.of(context).textTheme.bodySmall?.copyWith(color: TourVColors.inkSecondary)),
                    const SizedBox(height: TourVSpacing.s),
                    for (final p in polls)
                      PollCard(
                        poll: p,
                        onVote: (optionId) => _run(context, ref, () => repo.vote(groupId, p.id, optionId)),
                        onClose: () async {
                          if (await _confirm(context, S.pollCloseConfirm, S.pollClose) && context.mounted) {
                            await _run(context, ref, () => repo.closePoll(groupId, p.id));
                          }
                        },
                        onDelete: () async {
                          if (await _confirm(context, S.pollDeleteConfirm, S.delete) && context.mounted) {
                            await _run(context, ref, () => repo.deletePoll(groupId, p.id));
                          }
                        },
                      ),
                  ],
                ),
        ),
      ),
    );
  }
}

/// Một bình chọn: mỗi lựa chọn là một thanh phần trăm, lựa chọn của mình có dấu tích.
class PollCard extends StatelessWidget {
  const PollCard({super.key, required this.poll, required this.onVote, required this.onClose, required this.onDelete});
  final GroupPoll poll;
  final ValueChanged<String> onVote;
  final VoidCallback onClose;
  final VoidCallback onDelete;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return Card(
      margin: const EdgeInsets.only(bottom: TourVSpacing.m),
      child: Padding(
        padding: const EdgeInsets.all(TourVSpacing.l),
        child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Expanded(child: Text(poll.question, style: theme.textTheme.titleMedium)),
            if (poll.isClosed)
              const Chip(label: Text(S.pollClosed), visualDensity: VisualDensity.compact, padding: EdgeInsets.zero),
            if (poll.canManage)
              PopupMenuButton<String>(
                onSelected: (v) => v == 'close' ? onClose() : onDelete(),
                itemBuilder: (_) => [
                  if (!poll.isClosed) const PopupMenuItem(value: 'close', child: Text(S.pollClose)),
                  const PopupMenuItem(value: 'delete', child: Text(S.pollDelete)),
                ],
              ),
          ]),
          Text('${S.pollBy(poll.createdBy.fullName)} · ${S.pollVotes(poll.totalVotes)}',
              style: theme.textTheme.bodySmall?.copyWith(color: TourVColors.inkSecondary)),
          const SizedBox(height: TourVSpacing.m),
          for (final o in poll.options) _OptionBar(option: o, mine: o.id == poll.myOptionId, onTap: poll.isClosed ? null : () => onVote(o.id)),
        ]),
      ),
    );
  }
}

class _OptionBar extends StatelessWidget {
  const _OptionBar({required this.option, required this.mine, this.onTap});
  final GroupPollOption option;
  final bool mine;
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return Padding(
      padding: const EdgeInsets.only(bottom: TourVSpacing.s),
      child: InkWell(
        borderRadius: TourVRadius.control,
        onTap: onTap,
        child: Container(
          constraints: const BoxConstraints(minHeight: 44),
          decoration: BoxDecoration(
            borderRadius: TourVRadius.control,
            border: Border.all(color: mine ? TourVColors.primary : TourVColors.border, width: mine ? 1.5 : 1),
          ),
          clipBehavior: Clip.antiAlias,
          child: Stack(children: [
            Positioned.fill(
              child: FractionallySizedBox(
                alignment: Alignment.centerLeft,
                widthFactor: option.percent / 100,
                child: Container(color: mine ? TourVColors.mint.withValues(alpha: 0.35) : TourVColors.field),
              ),
            ),
            Padding(
              padding: const EdgeInsets.symmetric(horizontal: TourVSpacing.m, vertical: TourVSpacing.m),
              child: Row(children: [
                if (mine) ...[
                  const Icon(Icons.check_circle, size: 18, color: TourVColors.primary),
                  const SizedBox(width: TourVSpacing.s),
                ],
                Expanded(child: Text(option.text, style: theme.textTheme.bodyMedium)),
                Text('${option.percent}%', style: theme.textTheme.labelLarge),
              ]),
            ),
          ]),
        ),
      ),
    );
  }
}

/// Tạo bình chọn: câu hỏi + 2–6 lựa chọn (bỏ ô trống và lựa chọn trùng, như backend).
class CreatePollSheet extends ConsumerStatefulWidget {
  const CreatePollSheet({super.key, required this.groupId});
  final String groupId;

  @override
  ConsumerState<CreatePollSheet> createState() => _CreatePollSheetState();
}

class _CreatePollSheetState extends ConsumerState<CreatePollSheet> {
  static const _max = 6;
  final _question = TextEditingController();
  final _options = [TextEditingController(), TextEditingController()];
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _question.dispose();
    for (final c in _options) {
      c.dispose();
    }
    super.dispose();
  }

  Future<void> _save() async {
    final question = _question.text.trim();
    final seen = <String>{};
    final options = [
      for (final c in _options)
        if (c.text.trim().isNotEmpty && seen.add(c.text.trim().toLowerCase())) c.text.trim(),
    ];
    if (question.isEmpty) return setState(() => _error = S.pollQuestionRequired);
    if (options.length < 2 || options.length > _max) return setState(() => _error = S.pollOptionsInvalid);
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await ref.read(groupCollabRepositoryProvider).createPoll(widget.groupId, question, options);
      if (mounted) Navigator.pop(context, true);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: EdgeInsets.fromLTRB(TourVSpacing.l, 0, TourVSpacing.l, MediaQuery.viewInsetsOf(context).bottom + TourVSpacing.l),
      child: SingleChildScrollView(
        child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, mainAxisSize: MainAxisSize.min, children: [
          Text(S.pollNew, style: Theme.of(context).textTheme.titleMedium),
          const SizedBox(height: TourVSpacing.m),
          TextField(
            key: const Key('poll_question'),
            controller: _question,
            maxLength: 200,
            decoration: const InputDecoration(labelText: S.pollQuestion, hintText: S.pollQuestionHint),
          ),
          for (var i = 0; i < _options.length; i++)
            Padding(
              padding: const EdgeInsets.only(bottom: TourVSpacing.s),
              child: TextField(
                key: Key('poll_option_$i'),
                controller: _options[i],
                maxLength: 100,
                decoration: InputDecoration(
                  labelText: S.pollOption(i + 1),
                  counterText: '',
                  suffixIcon: _options.length > 2
                      ? IconButton(
                          icon: const Icon(Icons.close),
                          onPressed: () => setState(() => _options.removeAt(i).dispose()),
                        )
                      : null,
                ),
              ),
            ),
          if (_options.length < _max)
            Align(
              alignment: Alignment.centerLeft,
              child: TextButton.icon(
                onPressed: () => setState(() => _options.add(TextEditingController())),
                icon: const Icon(Icons.add),
                label: const Text(S.pollAddOption),
              ),
            ),
          if (_error != null)
            Padding(
              padding: const EdgeInsets.only(bottom: TourVSpacing.s),
              child: Text(_error!, style: const TextStyle(color: TourVColors.danger)),
            ),
          FilledButton(key: const Key('poll_create'), onPressed: _busy ? null : _save, child: const Text(S.pollCreate)),
        ]),
      ),
    );
  }
}
