import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_exception.dart';
import '../../../core/l10n/strings_vi.dart';
import '../../../core/location/location_service.dart';
import '../../../core/theme/app_theme.dart';
import '../data/safety_repository.dart';

/// AT04: hẹn giờ đang chạy của mình (null nếu không có).
final activeSafetyTimerProvider = FutureProvider.autoDispose<SafetyTimer?>((ref) => ref.watch(safetyRepositoryProvider).activeTimer());

String _hm(DateTime utc) {
  final l = utc.toUtc().add(const Duration(hours: 7));
  return '${l.hour.toString().padLeft(2, '0')}:${l.minute.toString().padLeft(2, '0')}';
}

/// AT04: thẻ trong tab An toàn: đặt hẹn giờ, hoặc hẹn giờ đang chạy với "Tôi đã an toàn", gia hạn, hủy.
class SafetyTimerCard extends ConsumerStatefulWidget {
  const SafetyTimerCard({super.key});
  @override
  ConsumerState<SafetyTimerCard> createState() => _SafetyTimerCardState();
}

class _SafetyTimerCardState extends ConsumerState<SafetyTimerCard> {
  bool _busy = false;

  Future<void> _run(Future<void> Function() action, {String? done}) async {
    setState(() => _busy = true);
    try {
      await action();
      ref.invalidate(activeSafetyTimerProvider);
      if (done != null && mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(done)));
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    } on LocationException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _start() async {
    final result = await showModalBottomSheet<({String note, int minutes, bool share})>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => const StartSafetyTimerSheet(),
    );
    if (result == null) return;
    await _run(() async {
      final pos = result.share ? await ref.read(locationServiceProvider).current() : null;
      await ref.read(safetyRepositoryProvider).startTimer(note: result.note, minutes: result.minutes, lat: pos?.lat, lng: pos?.lng);
    });
  }

  @override
  Widget build(BuildContext context) {
    final timer = ref.watch(activeSafetyTimerProvider).value;
    final repo = ref.read(safetyRepositoryProvider);
    final theme = Theme.of(context);
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          Row(children: [
            Icon(Icons.timer_outlined, color: timer?.status == 'overdue' ? TourVColors.danger : TourVColors.primary),
            const SizedBox(width: 8),
            Text(S.safetyTimer, style: theme.textTheme.titleMedium),
          ]),
          const SizedBox(height: 8),
          if (timer == null) ...[
            Text(S.safetyTimerIntro, style: theme.textTheme.bodySmall),
            const SizedBox(height: 8),
            OutlinedButton.icon(
              key: const Key('start_safety_timer'),
              onPressed: _busy ? null : _start,
              icon: const Icon(Icons.add_alarm),
              label: const Text(S.startSafetyTimer),
            ),
          ] else ...[
            Text(timer.note, style: theme.textTheme.bodyLarge),
            Text(S.safetyTimerDue(_hm(timer.dueAt)),
                style: TextStyle(color: timer.reminded ? TourVColors.danger : null, fontWeight: FontWeight.w600)),
            if (timer.alerted) const Text(S.safetyTimerOverdue, style: TextStyle(color: TourVColors.danger)),
            const SizedBox(height: 8),
            FilledButton.icon(
              key: const Key('im_safe'),
              onPressed: _busy ? null : () => _run(() => repo.checkInTimer(timer.id), done: S.safetyTimerSafeDone),
              icon: const Icon(Icons.verified_user),
              label: const Text(S.imSafe),
            ),
            if (timer.status == 'active')
              Row(children: [
                Expanded(
                  child: TextButton(onPressed: _busy ? null : () => _run(() => repo.extendTimer(timer.id, 30)), child: const Text(S.extend30)),
                ),
                Expanded(
                  child: TextButton(onPressed: _busy ? null : () => _run(() => repo.cancelTimer(timer.id)), child: const Text(S.cancel)),
                ),
              ]),
          ],
        ]),
      ),
    );
  }
}

/// Chọn ghi chú, thời gian và có gửi kèm vị trí lúc bắt đầu hay không.
class StartSafetyTimerSheet extends StatefulWidget {
  const StartSafetyTimerSheet({super.key});
  @override
  State<StartSafetyTimerSheet> createState() => _StartSafetyTimerSheetState();
}

class _StartSafetyTimerSheetState extends State<StartSafetyTimerSheet> {
  static const _durations = [60, 120, 180, 360, 720];
  final _note = TextEditingController();
  int _minutes = 120;
  bool _share = false;

  @override
  void dispose() {
    _note.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => SafeArea(
        child: Padding(
          padding: EdgeInsets.fromLTRB(16, 0, 16, 16 + MediaQuery.viewInsetsOf(context).bottom),
          child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            Text(S.safetyTimer, style: Theme.of(context).textTheme.titleLarge),
            TextField(
              key: const Key('safety_timer_note'),
              controller: _note,
              maxLength: 300,
              decoration: const InputDecoration(labelText: S.safetyTimerNote),
              onChanged: (_) => setState(() {}),
            ),
            Text(S.safetyTimerDuration, style: Theme.of(context).textTheme.labelLarge),
            Wrap(spacing: 6, runSpacing: 6, children: [
              for (final m in _durations)
                ChoiceChip(label: Text(S.hoursLabel(m)), selected: _minutes == m, onSelected: (_) => setState(() => _minutes = m)),
            ]),
            SwitchListTile(
              contentPadding: EdgeInsets.zero,
              value: _share,
              onChanged: (v) => setState(() => _share = v),
              title: const Text(S.shareStartLocation),
            ),
            Align(
              alignment: Alignment.centerRight,
              child: FilledButton(
                key: const Key('confirm_safety_timer'),
                style: TourVTheme.compactFilled,
                onPressed: _note.text.trim().isEmpty ? null : () => Navigator.pop(context, (note: _note.text.trim(), minutes: _minutes, share: _share)),
                child: const Text(S.startSafetyTimer),
              ),
            ),
          ]),
        ),
      );
}
