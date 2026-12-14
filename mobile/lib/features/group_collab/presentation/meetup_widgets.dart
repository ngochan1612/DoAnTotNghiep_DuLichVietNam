import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../../core/api/api_exception.dart';
import '../../../core/l10n/strings_vi.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/utils/format.dart';
import '../../../core/widgets/state_views.dart';
import '../../places/domain/place_models.dart' show PlaceSummary;
import '../../social/presentation/widgets/social_widgets.dart' show pickPlace;
import '../data/group_collab_repository.dart';

String _hm(DateTime d) => '${d.hour.toString().padLeft(2, '0')}:${d.minute.toString().padLeft(2, '0')}';

/// Thẻ điểm hẹn nổi bật ở đầu màn hình nhóm (chốt 13/12/2026). Nút Chỉ đường mở app Google Maps, không gọi API chỉ đường.
/// Trưởng nhóm thấy thêm Sửa / Bỏ ghim, hoặc nút "Ghim điểm hẹn" khi chưa có.
class MeetupCard extends ConsumerWidget {
  const MeetupCard({super.key, required this.groupId, required this.meetup, required this.isLeader, required this.onChanged});
  final String groupId;
  final GroupMeetup? meetup;
  final bool isLeader;
  final VoidCallback onChanged;

  Future<void> _edit(BuildContext context) async {
    final saved = await showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => MeetupEditorSheet(groupId: groupId, current: meetup),
    );
    if (saved == true) onChanged();
  }

  Future<void> _clear(BuildContext context, WidgetRef ref) async {
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        content: const Text(S.meetupClearConfirm),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text(S.cancel)),
          TextButton(onPressed: () => Navigator.pop(ctx, true), child: const Text(S.meetupClear)),
        ],
      ),
    );
    if (ok != true) return;
    try {
      await ref.read(groupCollabRepositoryProvider).clearMeetup(groupId);
      onChanged();
    } on ApiException catch (e) {
      if (context.mounted) showToast(context, e.message, error: true);
    }
  }

  Future<void> _directions(BuildContext context, GroupMeetup m) async {
    if (!await launchUrl(m.directionsUri, mode: LaunchMode.externalApplication) && context.mounted) {
      showToast(context, S.cannotOpenMaps, error: true);
    }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final m = meetup;
    final theme = Theme.of(context);
    if (m == null) {
      if (!isLeader) return const SizedBox.shrink();
      return Padding(
        padding: const EdgeInsets.fromLTRB(TourVSpacing.l, TourVSpacing.s, TourVSpacing.l, 0),
        child: OutlinedButton.icon(
          key: const Key('meetup_pin'),
          onPressed: () => _edit(context),
          icon: const Icon(Icons.push_pin_outlined),
          label: const Text(S.meetupPin),
        ),
      );
    }
    return Padding(
      padding: const EdgeInsets.fromLTRB(TourVSpacing.l, TourVSpacing.s, TourVSpacing.l, 0),
      child: Container(
        key: const Key('meetup_card'),
        padding: const EdgeInsets.all(TourVSpacing.l),
        decoration: BoxDecoration(
          color: TourVColors.field,
          borderRadius: TourVRadius.card,
          border: Border.all(color: TourVColors.primary.withValues(alpha: 0.35)),
        ),
        child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Row(children: [
            const Icon(Icons.push_pin, color: TourVColors.primary, size: 20),
            const SizedBox(width: TourVSpacing.s),
            Text(S.meetup, style: theme.textTheme.labelLarge?.copyWith(color: TourVColors.darkAccent)),
            const Spacer(),
            if (isLeader)
              PopupMenuButton<String>(
                tooltip: S.meetupEdit,
                onSelected: (v) => v == 'edit' ? _edit(context) : _clear(context, ref),
                itemBuilder: (_) => const [
                  PopupMenuItem(value: 'edit', child: Text(S.meetupEdit)),
                  PopupMenuItem(value: 'clear', child: Text(S.meetupClear)),
                ],
              ),
          ]),
          const SizedBox(height: TourVSpacing.xs),
          Text(m.title, style: theme.textTheme.titleMedium),
          const SizedBox(height: TourVSpacing.xs),
          Row(children: [
            const Icon(Icons.schedule, size: 16, color: TourVColors.inkSecondary),
            const SizedBox(width: TourVSpacing.xs),
            Text(S.meetupWhen(_hm(m.at), formatDay(m.at)), style: theme.textTheme.bodyMedium),
          ]),
          if (m.placeName != null && m.placeName != m.title || m.address != null) ...[
            const SizedBox(height: TourVSpacing.xs),
            Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
              const Icon(Icons.place_outlined, size: 16, color: TourVColors.inkSecondary),
              const SizedBox(width: TourVSpacing.xs),
              Expanded(
                child: Text([?m.placeName, ?m.address].join(' · '),
                    style: theme.textTheme.bodySmall?.copyWith(color: TourVColors.inkSecondary)),
              ),
            ]),
          ],
          if (m.note != null) ...[
            const SizedBox(height: TourVSpacing.s),
            Text(m.note!, style: theme.textTheme.bodyMedium),
          ],
          const SizedBox(height: TourVSpacing.m),
          FilledButton.icon(
            key: const Key('meetup_directions'),
            style: TourVTheme.compactFilled,
            onPressed: () => _directions(context, m),
            icon: const Icon(Icons.directions),
            label: const Text(S.meetupDirections),
          ),
        ]),
      ),
    );
  }
}

/// Bảng ghim / sửa điểm hẹn của trưởng nhóm: tên, ngày giờ, địa điểm trong TourV (không bắt buộc), ghi chú.
class MeetupEditorSheet extends ConsumerStatefulWidget {
  const MeetupEditorSheet({super.key, required this.groupId, this.current});
  final String groupId;
  final GroupMeetup? current;

  @override
  ConsumerState<MeetupEditorSheet> createState() => _MeetupEditorSheetState();
}

class _MeetupEditorSheetState extends ConsumerState<MeetupEditorSheet> {
  late final _title = TextEditingController(text: widget.current?.title ?? '');
  late final _note = TextEditingController(text: widget.current?.note ?? '');
  late DateTime _at = widget.current?.at ?? DateTime.now().add(const Duration(hours: 1));
  String? _placeId;
  String? _placeName;
  bool _busy = false;
  String? _error;

  @override
  void initState() {
    super.initState();
    _placeId = widget.current?.placeId;
    _placeName = widget.current?.placeName;
  }

  @override
  void dispose() {
    _title.dispose();
    _note.dispose();
    super.dispose();
  }

  Future<void> _pickDate() async {
    final now = DateTime.now();
    final d = await showDatePicker(
        context: context, initialDate: _at.isBefore(now) ? now : _at, firstDate: DateTime(now.year, now.month, now.day),
        lastDate: now.add(const Duration(days: 365)));
    if (d != null) setState(() => _at = DateTime(d.year, d.month, d.day, _at.hour, _at.minute));
  }

  Future<void> _pickTime() async {
    final t = await showTimePicker(context: context, initialTime: TimeOfDay.fromDateTime(_at));
    if (t != null) setState(() => _at = DateTime(_at.year, _at.month, _at.day, t.hour, t.minute));
  }

  Future<void> _pickPlace() async {
    final PlaceSummary? p = await pickPlace(context);
    if (p == null) return;
    setState(() {
      _placeId = p.id;
      _placeName = p.name;
      if (_title.text.trim().isEmpty) _title.text = p.name;
    });
  }

  Future<void> _save() async {
    final title = _title.text.trim();
    if (title.isEmpty) {
      setState(() => _error = S.meetupTitleRequired);
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await ref.read(groupCollabRepositoryProvider).setMeetup(widget.groupId,
          title: title, at: _at, note: _note.text.trim().isEmpty ? null : _note.text.trim(), placeId: _placeId);
      if (mounted) {
        showToast(context, S.meetupSaved);
        Navigator.pop(context, true);
      }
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
          Text(widget.current == null ? S.meetupPin : S.meetupEdit, style: Theme.of(context).textTheme.titleMedium),
          const SizedBox(height: TourVSpacing.m),
          ListTile(
            contentPadding: EdgeInsets.zero,
            leading: const Icon(Icons.place_outlined),
            title: Text(_placeName ?? S.meetupPlace),
            trailing: _placeId == null
                ? TextButton(onPressed: _pickPlace, child: const Text(S.meetupPickPlace))
                : IconButton(icon: const Icon(Icons.close), onPressed: () => setState(() => _placeId = _placeName = null)),
            onTap: _pickPlace,
          ),
          TextField(
            key: const Key('meetup_title'),
            controller: _title,
            maxLength: 100,
            decoration: const InputDecoration(labelText: S.meetupTitle, hintText: S.meetupTitleHint),
          ),
          Row(children: [
            Expanded(
              child: OutlinedButton.icon(onPressed: _pickDate, icon: const Icon(Icons.event), label: Text(formatDay(_at))),
            ),
            const SizedBox(width: TourVSpacing.s),
            Expanded(
              child: OutlinedButton.icon(onPressed: _pickTime, icon: const Icon(Icons.schedule), label: Text(_hm(_at))),
            ),
          ]),
          const SizedBox(height: TourVSpacing.m),
          TextField(
            controller: _note,
            maxLength: 300,
            maxLines: 3,
            minLines: 1,
            decoration: const InputDecoration(labelText: S.meetupNote),
          ),
          if (_error != null)
            Padding(
              padding: const EdgeInsets.only(bottom: TourVSpacing.s),
              child: Text(_error!, style: const TextStyle(color: TourVColors.danger)),
            ),
          Text(S.meetupDirectionsHint, style: Theme.of(context).textTheme.bodySmall?.copyWith(color: TourVColors.inkSecondary)),
          const SizedBox(height: TourVSpacing.m),
          FilledButton(
            key: const Key('meetup_save'),
            onPressed: _busy ? null : _save,
            child: Text(widget.current == null ? S.meetupPin : S.save),
          ),
        ]),
      ),
    );
  }
}
