import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/api/api_exception.dart';
import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/location/location_service.dart';
import '../../../../core/theme/app_theme.dart';
import '../../../auth/presentation/widgets/require_login.dart';
import '../../../places/domain/place_models.dart';
import '../../../places/presentation/providers/places_providers.dart';
import '../../data/journal_repository.dart';
import 'journal_screen.dart';

/// Nút Check-in (ST02) và Lưu vào bộ sưu tập (ST01) ở trang chi tiết địa điểm.
class PlaceJournalActions extends ConsumerStatefulWidget {
  const PlaceJournalActions({super.key, required this.place});
  final PlaceDetail place;

  @override
  ConsumerState<PlaceJournalActions> createState() => _PlaceJournalActionsState();
}

class _PlaceJournalActionsState extends ConsumerState<PlaceJournalActions> {
  bool _busy = false;

  void _snack(String text, {bool error = false}) => ScaffoldMessenger.of(context)
    ..hideCurrentSnackBar()
    ..showSnackBar(SnackBar(content: Text(text), backgroundColor: error ? TourVColors.danger : null));

  /// Vị trí chỉ được lấy khi người dùng bấm Check-in (Luật 91/2025/QH15).
  Future<void> _checkIn() async {
    if (!await ensureSignedIn(context, ref)) return;
    setState(() => _busy = true);
    try {
      final pos = await ref.read(locationServiceProvider).current();
      await ref.read(journalRepositoryProvider).checkIn(placeId: widget.place.id, lat: pos.lat, lng: pos.lng);
      ref.invalidate(placeDetailProvider(widget.place.id));
      if (mounted) _snack(S.checkInDone(widget.place.name));
    } on LocationException catch (e) {
      if (mounted) _snack(e.message, error: true);
    } on ApiException catch (e) {
      if (mounted) _snack(e.message, error: true);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _save() => showSaveToCollectionSheet(context, ref, widget.place.id);

  @override
  Widget build(BuildContext context) {
    final done = widget.place.checkedInToday;
    return Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
      Row(children: [
        Expanded(
          child: FilledButton.icon(
            key: const Key('check_in'),
            onPressed: _busy || done ? null : _checkIn,
            icon: _busy
                ? const SizedBox(width: 18, height: 18, child: CircularProgressIndicator(strokeWidth: 2))
                : Icon(done ? Icons.check_circle : Icons.where_to_vote_outlined),
            label: Text(done ? S.checkedInToday : S.checkIn),
          ),
        ),
        const SizedBox(width: 8),
        OutlinedButton.icon(onPressed: _save, icon: const Icon(Icons.bookmark_add_outlined), label: const Text(S.save2)),
      ]),
      if (widget.place.myVisits > 0)
        Padding(
          padding: const EdgeInsets.only(top: 4),
          child: Text(S.visitsCount(widget.place.myVisits), style: Theme.of(context).textTheme.labelMedium?.copyWith(color: TourVColors.primary)),
        ),
    ]);
  }
}

/// Báº£ng "LÆ°u vĂ o bá»™ sÆ°u táº­p" (ST01), dĂ¹ng á»Ÿ trang chi tiáº¿t Ä‘á»‹a Ä‘iá»ƒm vĂ  tháº» gá»£i Ă½ AI01.
Future<void> showSaveToCollectionSheet(BuildContext context, WidgetRef ref, String placeId) async {
  if (!await ensureSignedIn(context, ref) || !context.mounted) return;
  await showModalBottomSheet(
    context: context,
    showDragHandle: true,
    isScrollControlled: true,
    builder: (_) => _SaveSheet(placeId: placeId),
  );
}

class _SaveSheet extends ConsumerStatefulWidget {
  const _SaveSheet({required this.placeId});
  final String placeId;
  @override
  ConsumerState<_SaveSheet> createState() => _SaveSheetState();
}

class _SaveSheetState extends ConsumerState<_SaveSheet> {
  List<SavedIn>? _items;
  String? _error;
  final _note = TextEditingController();

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    _note.dispose();
    super.dispose();
  }

  Future<void> _load() async {
    if (mounted) setState(() => _error = null);
    try {
      final items = await ref.read(journalRepositoryProvider).savedIn(widget.placeId);
      if (mounted) setState(() => _items = items);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  Future<void> _toggle(SavedIn s) async {
    final repo = ref.read(journalRepositoryProvider);
    try {
      if (s.contains) {
        await repo.removePlace(s.collectionId, widget.placeId);
      } else {
        await repo.savePlace(s.collectionId, widget.placeId, _note.text.trim().isEmpty ? null : _note.text.trim());
      }
      ref.invalidate(collectionsProvider);
      await _load();
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(s.contains ? S.removedFromCollection : S.savedToCollection)));
      }
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    }
  }

  Future<void> _create() async {
    final name = await promptText(context, S.newCollection, S.collectionName);
    if (name == null || name.trim().isEmpty) return;
    try {
      final c = await ref.read(journalRepositoryProvider).createCollection(name.trim());
      await _toggle(SavedIn(collectionId: c.id, name: c.name, contains: false));
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    }
  }

  @override
  Widget build(BuildContext context) => Padding(
        padding: EdgeInsets.fromLTRB(16, 0, 16, MediaQuery.viewInsetsOf(context).bottom + 16),
        child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          Text(S.saveToCollection, style: Theme.of(context).textTheme.titleLarge, textAlign: TextAlign.center),
          TextField(controller: _note, maxLength: 2000, decoration: const InputDecoration(labelText: S.privateNote)),
          if (_items == null && _error == null)
            const Padding(padding: EdgeInsets.all(16), child: Center(child: CircularProgressIndicator())),
          if (_items == null && _error != null)
            Padding(
              padding: const EdgeInsets.all(16),
              child: Column(mainAxisSize: MainAxisSize.min, children: [
                Text(_error!, textAlign: TextAlign.center),
                const SizedBox(height: 8),
                OutlinedButton(onPressed: _load, child: const Text(S.retry)),
              ]),
            ),
          for (final s in _items ?? const <SavedIn>[])
            CheckboxListTile(value: s.contains, title: Text(s.name), onChanged: (_) => _toggle(s)),
          TextButton.icon(onPressed: _create, icon: const Icon(Icons.add), label: const Text(S.newCollection)),
        ]),
      );
}
