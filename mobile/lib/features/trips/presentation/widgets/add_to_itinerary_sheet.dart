import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../../core/api/api_exception.dart';
import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/theme/app_theme.dart';
import '../../../../core/utils/format.dart';
import '../../../../core/widgets/state_views.dart';
import '../../../auth/presentation/widgets/require_login.dart';
import '../../data/trips_repository.dart';
import '../screens/trips_screens.dart' show itinerariesProvider;

/// "+ Thêm vào lịch trình" (thẻ gợi ý AI01, chốt 13/12/2026): chọn lịch trình → chọn ngày,
/// rồi gọi API thêm điểm sẵn có (POST /itineraries/{id}/days/{dayId}/items). Không đổi backend.
/// [onOpenItineraries]: mở tab Lịch trình (khi chưa có lịch trình). Bảng không bao giờ tự tạo lịch trình.
Future<void> showAddToItinerarySheet(BuildContext context, WidgetRef ref, {required String placeId, VoidCallback? onOpenItineraries}) async {
  if (!await ensureSignedIn(context, ref) || !context.mounted) return;
  await showModalBottomSheet(
    context: context,
    showDragHandle: true,
    isScrollControlled: true,
    builder: (_) => AddToItinerarySheet(placeId: placeId, onOpenItineraries: onOpenItineraries),
  );
}

class AddToItinerarySheet extends ConsumerStatefulWidget {
  const AddToItinerarySheet({super.key, required this.placeId, this.onOpenItineraries});
  final String placeId;
  final VoidCallback? onOpenItineraries;
  @override
  ConsumerState<AddToItinerarySheet> createState() => _AddToItinerarySheetState();
}

class _AddToItinerarySheetState extends ConsumerState<AddToItinerarySheet> {
  /// Lịch trình đã chọn (bước 2); null = đang ở bước chọn lịch trình.
  Itinerary? _itinerary;
  bool _busy = false;
  Object? _error;

  Future<void> _open(ItinerarySummary s) async {
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final it = await ref.read(tripsRepositoryProvider).itinerary(s.id);
      if (mounted) setState(() => _itinerary = it);
    } catch (e) {
      if (mounted) setState(() => _error = e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _add(ItineraryDay day) async {
    final it = _itinerary!;
    setState(() => _busy = true);
    try {
      await ref.read(tripsRepositoryProvider).addItem(it.id, day.id, widget.placeId);
      ref.invalidate(itinerariesProvider);
      if (!mounted) return;
      final messenger = ScaffoldMessenger.of(context);
      Navigator.of(context).pop();
      messenger.showSnackBar(SnackBar(content: Text(S.addToItineraryDone(it.title, day.dayNumber))));
    } on ApiException catch (e) {
      if (mounted) {
        setState(() => _busy = false);
        showToast(context, e.message, error: true);
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final it = _itinerary;
    return SafeArea(
      child: ConstrainedBox(
        constraints: BoxConstraints(maxHeight: MediaQuery.sizeOf(context).height * 0.7),
        child: Padding(
          padding: const EdgeInsets.fromLTRB(TourVSpacing.l, 0, TourVSpacing.l, TourVSpacing.l),
          child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            Row(children: [
              if (it != null)
                IconButton(
                  key: const Key('add_to_itinerary_back'),
                  tooltip: S.addToItineraryPickItinerary,
                  onPressed: _busy ? null : () => setState(() => _itinerary = null),
                  icon: const Icon(Icons.arrow_back),
                ),
              Expanded(
                child: Text(it == null ? S.addToItineraryTitle : S.addToItineraryPickDay(it.title),
                    style: theme.textTheme.titleMedium, maxLines: 2, overflow: TextOverflow.ellipsis),
              ),
            ]),
            if (_busy) const LinearProgressIndicator(minHeight: 2),
            const SizedBox(height: TourVSpacing.s),
            Flexible(child: it == null ? _itineraries() : _days(it)),
          ]),
        ),
      ),
    );
  }

  Widget _itineraries() {
    if (_error != null) return ErrorState(error: _error!, compact: true, onRetry: () => setState(() => _error = null));
    return ref.watch(itinerariesProvider).when(
          loading: () => const SkeletonList(itemCount: 3, shrinkWrap: true),
          error: (e, _) => ErrorState(error: e, compact: true, onRetry: () => ref.invalidate(itinerariesProvider)),
          data: (list) => list.isEmpty
              ? EmptyState(
                  icon: Icons.event_note_outlined,
                  title: S.addToItineraryNone,
                  message: S.addToItineraryNoneHint,
                  actionLabel: widget.onOpenItineraries == null ? null : S.openItinerariesTab,
                  onAction: () {
                    Navigator.of(context).pop();
                    widget.onOpenItineraries?.call();
                  },
                )
              : ListView(shrinkWrap: true, children: [
                  for (final s in list)
                    ListTile(
                      key: Key('add_to_itinerary_${s.id}'),
                      leading: Icon(s.groupName != null ? Icons.groups_outlined : Icons.event_note_outlined, color: TourVColors.primary),
                      title: Text(s.title),
                      subtitle: Text([formatDay(s.startDate), S.daysAndPlaces(s.dayCount, s.placeCount), ?s.groupName].join(' · ')),
                      trailing: const Icon(Icons.chevron_right),
                      enabled: !_busy,
                      onTap: () => _open(s),
                    ),
                ]),
        );
  }

  Widget _days(Itinerary it) {
    if (!it.canEdit) {
      return const EmptyState(icon: Icons.lock_outline, title: S.addToItineraryCannotEdit);
    }
    return ListView(shrinkWrap: true, children: [
      for (final d in it.days)
        Builder(builder: (context) {
          final already = d.items.any((i) => i.place.id == widget.placeId);
          return ListTile(
            key: Key('add_to_day_${d.dayNumber}'),
            title: Text('${S.dayLabel(d.dayNumber)} · ${formatDay(d.date)}'),
            subtitle: Text(S.itineraryDayPlaces(d.items.length)),
            trailing: already
                ? const Chip(label: Text(S.addToItineraryAlready), visualDensity: VisualDensity.compact)
                : const Icon(Icons.add_circle_outline, color: TourVColors.primary),
            enabled: !_busy && !already,
            onTap: () => _add(d),
          );
        }),
    ]);
  }
}
