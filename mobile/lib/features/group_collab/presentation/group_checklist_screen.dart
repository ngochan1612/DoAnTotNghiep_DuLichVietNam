import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_exception.dart';
import '../../../core/l10n/strings_vi.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/state_views.dart';
import '../../auth/presentation/providers/auth_controller.dart';
import '../../social/domain/social_models.dart' show UserSummary;
import '../../trips/data/trips_repository.dart' show GroupMember;
import '../../trips/presentation/screens/trips_screens.dart' show groupProvider;
import '../data/group_collab_repository.dart';

/// Danh sách việc chung của nhóm (chốt 13/12/2026): ai cũng thêm việc và đánh dấu xong; nhận việc chưa ai nhận, trả lại việc của mình;
/// trưởng nhóm giao việc cho bất kỳ thành viên nào; người thêm việc hoặc trưởng nhóm sửa, xóa.
class GroupChecklistScreen extends ConsumerWidget {
  const GroupChecklistScreen({super.key, required this.groupId});
  final String groupId;

  Future<void> _run(BuildContext context, WidgetRef ref, Future<void> Function() action) async {
    try {
      await action();
      ref.invalidate(groupChecklistProvider(groupId));
    } on ApiException catch (e) {
      if (context.mounted) showToast(context, e.message, error: true);
    }
  }

  Future<String?> _askTitle(BuildContext context, {String? initial, required String title}) {
    final c = TextEditingController(text: initial);
    return showDialog<String>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(title),
        content: TextField(
          key: const Key('checklist_title'),
          controller: c,
          autofocus: true,
          maxLength: 150,
          decoration: const InputDecoration(hintText: S.checklistAddHint),
          onSubmitted: (v) => Navigator.pop(ctx, v),
        ),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx), child: const Text(S.cancel)),
          FilledButton(onPressed: () => Navigator.pop(ctx, c.text), child: const Text(S.save)),
        ],
      ),
    );
  }

  Future<void> _add(BuildContext context, WidgetRef ref) async {
    final title = (await _askTitle(context, title: S.checklistAdd))?.trim();
    if (title == null || !context.mounted) return;
    if (title.isEmpty) return showToast(context, S.checklistTitleRequired, error: true);
    await _run(context, ref, () => ref.read(groupCollabRepositoryProvider).addItem(groupId, title));
  }

  Future<void> _assignTo(BuildContext context, WidgetRef ref, ChecklistItem item, List<UserSummary> members) async {
    // Giá trị '' = không ai nhận.
    final picked = await showModalBottomSheet<String>(
      context: context,
      showDragHandle: true,
      builder: (ctx) => SafeArea(
        child: ListView(shrinkWrap: true, children: [
          ListTile(leading: const Icon(Icons.person_off_outlined), title: const Text(S.checklistNobody), onTap: () => Navigator.pop(ctx, '')),
          for (final m in members)
            ListTile(
              leading: const Icon(Icons.person_outline),
              title: Text(m.fullName),
              selected: item.assignee?.id == m.id,
              onTap: () => Navigator.pop(ctx, m.id),
            ),
        ]),
      ),
    );
    if (picked == null || !context.mounted) return;
    await _run(context, ref, () => ref.read(groupCollabRepositoryProvider).assign(groupId, item.id, picked.isEmpty ? null : picked));
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final data = ref.watch(groupChecklistProvider(groupId));
    final me = ref.watch(authControllerProvider).value?.user?.id;
    final members = <UserSummary>[for (final m in ref.watch(groupProvider(groupId)).value?.members ?? const <GroupMember>[]) m.user];
    final repo = ref.read(groupCollabRepositoryProvider);
    final theme = Theme.of(context);
    return Scaffold(
      appBar: AppBar(title: const Text(S.groupChecklist)),
      floatingActionButton: FloatingActionButton.extended(
        key: const Key('checklist_add'),
        onPressed: () => _add(context, ref),
        icon: const Icon(Icons.add),
        label: const Text(S.checklistAdd),
      ),
      body: data.when(
        loading: () => const SkeletonList(),
        error: (e, _) => ErrorState(error: e, onRetry: () => ref.invalidate(groupChecklistProvider(groupId))),
        data: (list) => RefreshIndicator(
          onRefresh: () => ref.refresh(groupChecklistProvider(groupId).future),
          child: list.items.isEmpty
              ? ListView(children: const [
                  EmptyState(icon: Icons.checklist_outlined, title: S.checklistEmpty, message: S.checklistEmptyHint),
                ])
              : ListView(padding: const EdgeInsets.only(bottom: 96), children: [
                  Padding(
                    padding: const EdgeInsets.fromLTRB(TourVSpacing.l, TourVSpacing.m, TourVSpacing.l, TourVSpacing.s),
                    child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                      Text(S.checklistProgress(list.doneCount, list.items.length), style: theme.textTheme.titleSmall),
                      const SizedBox(height: TourVSpacing.s),
                      LinearProgressIndicator(
                        value: list.doneCount / list.items.length,
                        minHeight: 6,
                        borderRadius: BorderRadius.circular(3),
                        backgroundColor: TourVColors.field,
                      ),
                    ]),
                  ),
                  for (final item in list.items)
                    CheckboxListTile(
                      key: Key('checklist_${item.id}'),
                      controlAffinity: ListTileControlAffinity.leading,
                      value: item.isDone,
                      onChanged: (v) => _run(context, ref, () => repo.setDone(groupId, item.id, v ?? false)),
                      title: Text(item.title,
                          style: item.isDone
                              ? const TextStyle(decoration: TextDecoration.lineThrough, color: TourVColors.inkSecondary)
                              : null),
                      subtitle: Text(item.assignee == null ? S.checklistUnassigned : S.checklistAssignee(item.assignee!.fullName)),
                      secondary: PopupMenuButton<String>(
                        onSelected: (v) async {
                          switch (v) {
                            case 'take':
                              await _run(context, ref, () => repo.assign(groupId, item.id, me));
                            case 'release':
                              await _run(context, ref, () => repo.assign(groupId, item.id, null));
                            case 'assign':
                              await _assignTo(context, ref, item, members);
                            case 'rename':
                              final t = (await _askTitle(context, initial: item.title, title: S.checklistRename))?.trim();
                              if (t != null && t.isNotEmpty && context.mounted) {
                                await _run(context, ref, () => repo.renameItem(groupId, item.id, t));
                              }
                            case 'delete':
                              await _run(context, ref, () => repo.deleteItem(groupId, item.id));
                          }
                        },
                        itemBuilder: (_) => [
                          if (me != null && item.assignee == null) const PopupMenuItem(value: 'take', child: Text(S.checklistTake)),
                          if (me != null && item.assignee?.id == me) const PopupMenuItem(value: 'release', child: Text(S.checklistRelease)),
                          if (list.isLeader) const PopupMenuItem(value: 'assign', child: Text(S.checklistAssign)),
                          if (item.canEdit) const PopupMenuItem(value: 'rename', child: Text(S.checklistRename)),
                          if (item.canEdit) const PopupMenuItem(value: 'delete', child: Text(S.checklistDelete)),
                        ],
                      ),
                    ),
                ]),
        ),
      ),
    );
  }
}
