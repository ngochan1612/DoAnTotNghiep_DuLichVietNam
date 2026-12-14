import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_exception.dart';
import '../../../core/l10n/strings_vi.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/utils/format.dart';
import '../../auth/presentation/providers/auth_controller.dart';
import '../../social/domain/social_models.dart' show UserSummary;
import '../../social/presentation/widgets/social_widgets.dart';
import '../../trips/presentation/screens/trips_screens.dart' show groupProvider;
import '../data/community_repository.dart';
import '../domain/community_models.dart';
import '../../../core/widgets/state_views.dart';

/// Chi tiêu nhóm (chốt 06/12/2026): chỉ ghi sổ ai trả gì, chia đều, gợi ý cách trả gọn nhất. Không chuyển tiền.
class GroupExpensesScreen extends ConsumerWidget {
  const GroupExpensesScreen({super.key, required this.groupId});
  final String groupId;

  Future<void> _openForm(BuildContext context, GroupExpenses data, {GroupExpense? expense}) => showModalBottomSheet<void>(
        context: context,
        isScrollControlled: true,
        showDragHandle: true,
        builder: (_) => ExpenseFormSheet(groupId: groupId, members: data.members, expense: expense),
      );

  Future<void> _settle(BuildContext context, WidgetRef ref, ExpenseTransfer t) async {
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        content: Text(S.expenseSettleConfirm(t.from.fullName, t.to.fullName, formatVnd(t.amount))),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text(S.cancel)),
          FilledButton(onPressed: () => Navigator.pop(ctx, true), child: const Text(S.expenseMarkPaid)),
        ],
      ),
    );
    if (ok != true) return;
    try {
      await ref.read(communityRepositoryProvider).settle(groupId, fromUserId: t.from.id, toUserId: t.to.id, amount: t.amount);
      ref.invalidate(groupExpensesProvider(groupId));
    } on ApiException catch (e) {
      if (context.mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final data = ref.watch(groupExpensesProvider(groupId));
    final me = ref.watch(authControllerProvider).value?.user?.id;
    final isLeader = ref.watch(groupProvider(groupId)).value?.isLeader ?? false;
    final theme = Theme.of(context);
    return Scaffold(
      appBar: AppBar(title: Text(data.value?.groupName.isNotEmpty == true ? '${S.groupExpenses} · ${data.value!.groupName}' : S.groupExpenses)),
      floatingActionButton: data.value == null
          ? null
          : FloatingActionButton.extended(
              key: const Key('add_expense'),
              onPressed: () => _openForm(context, data.value!),
              icon: const Icon(Icons.add),
              label: const Text(S.expenseAdd),
            ),
      body: data.when(
        loading: () => const SkeletonList(),
        error: (e, _) => ErrorState(error: e, onRetry: () => ref.invalidate(groupExpensesProvider(groupId))),
        data: (d) => RefreshIndicator(
          onRefresh: () => ref.refresh(groupExpensesProvider(groupId).future),
          child: ListView(padding: const EdgeInsets.fromLTRB(16, 8, 16, 96), children: [
            Text(S.groupExpensesIntro, style: theme.textTheme.bodySmall?.copyWith(color: Colors.grey.shade700)),
            const SizedBox(height: 8),
            Text(S.expenseTotal(formatVnd(d.total)),
                key: const Key('expense_total'), style: theme.textTheme.titleLarge?.copyWith(fontWeight: FontWeight.w700)),
            const SizedBox(height: 12),
            Text(S.expenseBalances, style: theme.textTheme.titleSmall),
            for (final b in d.balances)
              ListTile(
                key: Key('balance_${b.user.id}'),
                contentPadding: EdgeInsets.zero,
                leading: UserAvatar(name: b.user.fullName, url: b.user.avatarUrl),
                title: Text(b.isMember ? b.user.fullName : '${b.user.fullName} (${S.expenseFormer})'),
                trailing: Text(
                  b.net > 0
                      ? S.expenseGetsBack(formatVnd(b.net))
                      : b.net < 0
                          ? S.expenseOwes(formatVnd(-b.net))
                          : S.expenseEven,
                  style: TextStyle(
                    fontWeight: FontWeight.w600,
                    color: b.net > 0 ? TourVColors.primary : (b.net < 0 ? TourVColors.danger : Colors.grey.shade700),
                  ),
                ),
              ),
            const SizedBox(height: 8),
            Text(S.expenseTransfers, style: theme.textTheme.titleSmall),
            if (d.transfers.isEmpty)
              Padding(
                padding: const EdgeInsets.symmetric(vertical: 8),
                child: Text(S.expenseAllEven, key: const Key('all_even'), style: theme.textTheme.bodyMedium),
              ),
            for (final t in d.transfers)
              ListTile(
                key: Key('transfer_${t.from.id}_${t.to.id}'),
                contentPadding: EdgeInsets.zero,
                leading: const Icon(Icons.swap_horiz),
                title: Text(S.expenseTransfer(t.from.fullName, t.to.fullName)),
                subtitle: Text(formatVnd(t.amount), style: const TextStyle(fontWeight: FontWeight.w600)),
                trailing: me == t.from.id || me == t.to.id || isLeader
                    ? OutlinedButton(onPressed: () => _settle(context, ref, t), child: const Text(S.expenseMarkPaid))
                    : null,
              ),
            const SizedBox(height: 8),
            Text(S.expenseItems, style: theme.textTheme.titleSmall),
            if (d.expenses.isEmpty) const Padding(padding: EdgeInsets.symmetric(vertical: 8), child: Text(S.expenseNone)),
            for (final e in d.expenses)
              ListTile(
                key: Key('expense_${e.id}'),
                contentPadding: EdgeInsets.zero,
                leading: Icon(e.isSettlement ? Icons.handshake_outlined : Icons.receipt_long_outlined,
                    color: e.isSettlement ? TourVColors.primary : null),
                title: Text(e.isSettlement ? '${S.expenseSettlement}: ${S.expenseTransfer(e.paidBy.fullName, e.shares.first.user.fullName)}' : e.title),
                subtitle: Text([
                  if (!e.isSettlement) S.expensePaidLine(e.paidBy.fullName, e.shares.length),
                  formatDay(e.spentOn),
                  ?e.note,
                ].join(' · ')),
                trailing: Text(formatVnd(e.amount), style: const TextStyle(fontWeight: FontWeight.w600)),
                onTap: e.canEdit && !e.isSettlement ? () => _openForm(context, d, expense: e) : null,
                onLongPress: e.canEdit ? () => _delete(context, ref, e) : null,
              ),
          ]),
        ),
      ),
    );
  }

  Future<void> _delete(BuildContext context, WidgetRef ref, GroupExpense e) async {
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        content: const Text(S.expenseDeleteConfirm),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text(S.cancel)),
          TextButton(onPressed: () => Navigator.pop(ctx, true), child: const Text(S.delete)),
        ],
      ),
    );
    if (ok != true) return;
    try {
      await ref.read(communityRepositoryProvider).deleteExpense(groupId, e.id);
      ref.invalidate(groupExpensesProvider(groupId));
    } on ApiException catch (err) {
      if (context.mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(err.message)));
    }
  }
}

/// Thêm hoặc sửa một khoản chi: người trả, số tiền, chia đều cho những ai (mặc định cả nhóm).
class ExpenseFormSheet extends ConsumerStatefulWidget {
  const ExpenseFormSheet({super.key, required this.groupId, required this.members, this.expense});
  final String groupId;
  final List<UserSummary> members;
  final GroupExpense? expense;

  @override
  ConsumerState<ExpenseFormSheet> createState() => _ExpenseFormSheetState();
}

class _ExpenseFormSheetState extends ConsumerState<ExpenseFormSheet> {
  late final _title = TextEditingController(text: widget.expense?.title);
  late final _amount = TextEditingController(text: widget.expense == null ? '' : '${widget.expense!.amount}');
  late final _note = TextEditingController(text: widget.expense?.note);
  late String? _paidBy = widget.expense?.paidBy.id ?? _defaultPayer;
  late DateTime _spentOn = widget.expense?.spentOn ?? DateTime.now();
  late final Set<String> _participants = widget.expense == null
      ? {for (final m in widget.members) m.id}
      : {for (final s in widget.expense!.shares) s.user.id};
  bool _busy = false;
  String? _error;

  String? get _defaultPayer {
    final me = ref.read(authControllerProvider).value?.user?.id;
    return widget.members.any((m) => m.id == me) ? me : widget.members.firstOrNull?.id;
  }

  int get _value => int.tryParse(_amount.text) ?? 0;

  /// Người trả trong khoản chi cũ đã rời nhóm vẫn được giữ trong dropdown để không crash khi sửa.
  List<UserSummary> get _payers => [
        ...widget.members,
        if (widget.expense != null && !widget.members.any((m) => m.id == widget.expense!.paidBy.id)) widget.expense!.paidBy,
      ];

  /// Người trong khoản chi cũ đã rời nhóm vẫn được giữ để không làm sai số dư.
  List<UserSummary> get _people => [
        ...widget.members,
        for (final s in widget.expense?.shares ?? const <ExpenseShare>[])
          if (!widget.members.any((m) => m.id == s.user.id)) s.user,
      ];

  @override
  void dispose() {
    _title.dispose();
    _amount.dispose();
    _note.dispose();
    super.dispose();
  }

  Future<void> _save() async {
    final error = _title.text.trim().isEmpty
        ? S.expenseTitleRequired
        : _value <= 0
            ? S.expenseAmountRequired
            : _participants.isEmpty
                ? S.expenseParticipantsRequired
                : null;
    if (error != null || _paidBy == null) {
      setState(() => _error = error ?? S.unknownError);
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    final repo = ref.read(communityRepositoryProvider);
    final note = _note.text.trim().isEmpty ? null : _note.text.trim();
    try {
      if (widget.expense == null) {
        await repo.addExpense(widget.groupId,
            title: _title.text.trim(), amount: _value, paidById: _paidBy!, spentOn: _spentOn, note: note, participantIds: _participants.toList());
      } else {
        await repo.updateExpense(widget.groupId, widget.expense!.id,
            title: _title.text.trim(), amount: _value, paidById: _paidBy!, spentOn: _spentOn, note: note, participantIds: _participants.toList());
      }
      ref.invalidate(groupExpensesProvider(widget.groupId));
      if (mounted) Navigator.of(context).pop();
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final shares = splitEqually(_value, _participants.length);
    return Padding(
      padding: EdgeInsets.fromLTRB(16, 0, 16, 16 + MediaQuery.viewInsetsOf(context).bottom),
      child: SingleChildScrollView(
        child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, mainAxisSize: MainAxisSize.min, children: [
          Text(widget.expense == null ? S.expenseAdd : S.expenseEdit, style: theme.textTheme.titleLarge),
          TextField(
            key: const Key('expense_title'),
            controller: _title,
            maxLength: 100,
            textCapitalization: TextCapitalization.sentences,
            decoration: const InputDecoration(labelText: S.expenseTitle),
          ),
          TextField(
            key: const Key('expense_amount'),
            controller: _amount,
            keyboardType: TextInputType.number,
            inputFormatters: [FilteringTextInputFormatter.digitsOnly, LengthLimitingTextInputFormatter(10)],
            decoration: InputDecoration(labelText: S.expenseAmount, helperText: _value > 0 ? formatVnd(_value) : null),
            onChanged: (_) => setState(() {}),
          ),
          const SizedBox(height: 8),
          DropdownButtonFormField<String>(
            initialValue: _payers.any((m) => m.id == _paidBy) ? _paidBy : null,
            isExpanded: true,
            decoration: const InputDecoration(labelText: S.expensePaidBy),
            items: [for (final m in _payers) DropdownMenuItem(value: m.id, child: Text(m.fullName))],
            onChanged: (v) => setState(() => _paidBy = v),
          ),
          ListTile(
            contentPadding: EdgeInsets.zero,
            leading: const Icon(Icons.event_outlined),
            title: const Text(S.expenseDate),
            subtitle: Text(formatDay(_spentOn)),
            onTap: () async {
              final now = DateTime.now();
              final d = await showDatePicker(
                  context: context, initialDate: _spentOn, firstDate: DateTime(now.year - 1), lastDate: DateTime(now.year + 1, 12, 31));
              if (d != null && mounted) setState(() => _spentOn = d);
            },
          ),
          Row(children: [
            Expanded(child: Text(S.expenseSplitAmong, style: theme.textTheme.labelLarge)),
            if (shares.isNotEmpty) Text(S.expenseShare(formatVnd(shares.last)), style: theme.textTheme.labelMedium),
          ]),
          const SizedBox(height: 4),
          Wrap(spacing: 6, runSpacing: 6, children: [
            for (final p in _people)
              FilterChip(
                key: Key('share_${p.id}'),
                label: Text(p.fullName),
                selected: _participants.contains(p.id),
                onSelected: (on) => setState(() => on ? _participants.add(p.id) : _participants.remove(p.id)),
              ),
          ]),
          TextField(controller: _note, maxLength: 300, decoration: const InputDecoration(labelText: S.expenseNote)),
          if (_error != null) Text(_error!, style: const TextStyle(color: TourVColors.danger)),
          const SizedBox(height: 8),
          FilledButton(
            key: const Key('expense_save'),
            onPressed: _busy ? null : _save,
            child: _busy ? const SizedBox(width: 18, height: 18, child: CircularProgressIndicator(strokeWidth: 2)) : const Text(S.save),
          ),
        ]),
      ),
    );
  }
}
