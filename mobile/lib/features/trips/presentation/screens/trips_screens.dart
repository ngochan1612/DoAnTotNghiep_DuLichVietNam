import 'dart:async';

import 'package:flutter/services.dart' show Clipboard, ClipboardData;
import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/api/api_exception.dart';
import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/media/media_url.dart';
import '../../../../core/theme/app_theme.dart';
import '../../../places/domain/place_models.dart' show PlaceSummary;
import '../../../places/presentation/providers/places_providers.dart';
import '../../../places/presentation/widgets/place_widgets.dart';
import '../../../social/presentation/screens/compose_post_screen.dart' show ComposeArgs;
import '../../../social/presentation/widgets/social_widgets.dart';
import '../../data/trips_repository.dart';
import '../../../safety/data/safety_repository.dart';
import '../widgets/itinerary_weather_widgets.dart';
import '../../../seasons/data/season_repository.dart';
import '../../../../core/widgets/state_views.dart';
import '../../../seasons/presentation/season_screens.dart' show HazardBanner;
import '../../../group_collab/presentation/meetup_widgets.dart' show MeetupCard;

final itinerariesProvider = FutureProvider.autoDispose<List<ItinerarySummary>>((ref) => ref.watch(tripsRepositoryProvider).itineraries());
final groupsProvider = FutureProvider.autoDispose<List<GroupSummary>>((ref) => ref.watch(tripsRepositoryProvider).groups());
/// Chốt 06/12/2026: lời mời vào nhóm từ bạn bè đang chờ trả lời.
final groupInvitesProvider = FutureProvider.autoDispose<List<GroupInviteOffer>>((ref) => ref.watch(tripsRepositoryProvider).groupInvites());
/// Bạn bè của trưởng nhóm chưa ở trong nhóm.
final invitableFriendsProvider = FutureProvider.autoDispose.family<List<InvitableFriend>, String>(
    (ref, groupId) => ref.watch(tripsRepositoryProvider).invitableFriends(groupId));
/// AT03: khi xem nhóm có tỉnh đến, tải sẵn danh bạ khẩn cấp và cơ sở hỗ trợ của tỉnh đó để dùng offline (SOS Offline).
final groupProvider = FutureProvider.autoDispose.family<GroupDetail, String>((ref, id) async {
  final group = await ref.watch(tripsRepositoryProvider).group(id);
  final provinceId = group.provinceId;
  if (provinceId != null) {
    unawaited(ref.read(safetyRepositoryProvider).syncHotlines(provinceId));
    unawaited(ref.read(safetyRepositoryProvider).syncFacilityPack(provinceId));
  }
  return group;
});

String _fmt(DateTime d) => '${d.day}/${d.month}/${d.year}';
/// Nút FilledButton đặt trong hàng (theme mặc định cho nút rộng hết màn hình).
final _compactFilled = FilledButton.styleFrom(minimumSize: const Size(64, 40));
String _time(DateTime l) => '${l.hour}:${l.minute.toString().padLeft(2, '0')} ${_fmt(l)}';
String _err(Object e) => e is ApiException ? e.message : S.unknownError;
void _snack(BuildContext context, String text, {bool error = false}) => ScaffoldMessenger.of(context)
  ..hideCurrentSnackBar()
  ..showSnackBar(SnackBar(content: Text(text), backgroundColor: error ? TourVColors.danger : null));

/// Danh sách lịch trình (cá nhân + của các nhóm). [groupId] tạo lịch trình chung của nhóm.
class ItinerariesTab extends ConsumerWidget {
  const ItinerariesTab({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final data = ref.watch(itinerariesProvider);
    return Scaffold(
      floatingActionButton: FloatingActionButton.small(
        key: const Key('new_itinerary'),
        tooltip: S.newItinerary,
        onPressed: () => createItinerary(context, ref),
        child: const Icon(Icons.add),
      ),
      body: data.when(
        loading: () => const SkeletonList(),
        error: (e, _) => ErrorState(error: e, onRetry: () => ref.invalidate(itinerariesProvider)),
        data: (list) => RefreshIndicator(
          onRefresh: () => ref.refresh(itinerariesProvider.future),
          child: ListView(children: [
            // AI02: lịch trình nháp do Llama lập từ địa điểm trong TourV
            Card(
              margin: const EdgeInsets.all(12),
              color: TourVColors.field,
              child: ListTile(
                key: const Key('open_ai_itinerary'),
                leading: const Icon(Icons.auto_awesome, color: TourVColors.primary),
                title: const Text(S.aiItinerary),
                subtitle: const Text(S.aiIntro),
                onTap: () => context.push('/ai-itinerary'),
              ),
            ),
            // CB01: hỏi đáp du lịch với trợ lý (chỉ gợi ý địa điểm có trong TourV)
            Card(
              margin: const EdgeInsets.fromLTRB(12, 0, 12, 12),
              color: TourVColors.field,
              child: ListTile(
                key: const Key('open_chatbot_card'),
                leading: const Icon(Icons.support_agent, color: TourVColors.primary),
                title: const Text(S.chatbot),
                subtitle: const Text(S.chatbotIntro),
                onTap: () => context.push('/chatbot'),
              ),
            ),
            if (list.isEmpty)
              const Padding(padding: EdgeInsets.all(32), child: Text(S.noItineraries, textAlign: TextAlign.center))
            else
              const ItineraryKindLegend(),
            for (final i in list) ItineraryTile(item: i),
          ]),
        ),
      ),
    );
  }
}

/// Chú thích một hàng: biểu tượng của lịch trình tự lập và lịch trình AI đề xuất (như ở [ItineraryTile]).
class ItineraryKindLegend extends StatelessWidget {
  const ItineraryKindLegend({super.key});

  @override
  Widget build(BuildContext context) {
    final style = Theme.of(context).textTheme.bodySmall?.copyWith(color: Colors.grey.shade700);
    Widget entry(IconData icon, String label) => Row(mainAxisSize: MainAxisSize.min, children: [
          Icon(icon, size: 15, color: TourVColors.primary),
          const SizedBox(width: 4),
          Text(label, style: style),
        ]);
    return Padding(
      key: const Key('itinerary_legend'),
      padding: const EdgeInsets.fromLTRB(16, 0, 16, 4),
      child: Row(children: [
        entry(Icons.route_outlined, S.itineraryManual),
        const SizedBox(width: 16),
        entry(Icons.auto_awesome, S.itineraryByAi),
      ]),
    );
  }
}

class ItineraryTile extends StatelessWidget {
  const ItineraryTile({super.key, required this.item});
  final ItinerarySummary item;

  @override
  Widget build(BuildContext context) => ListTile(
        leading: CircleAvatar(
          backgroundColor: TourVColors.field,
          child: Icon(item.source == 'ai' ? Icons.auto_awesome : Icons.route_outlined, color: TourVColors.primary),
        ),
        title: Text(item.title),
        subtitle: Text([_fmt(item.startDate), S.daysAndPlaces(item.dayCount, item.placeCount), ?item.groupName, if (item.isPublic) S.publicBadge]
            .join(' · ')),
        onTap: () => context.push('/itineraries/${item.id}'),
      );
}

Future<void> createItinerary(BuildContext context, WidgetRef ref, {String? groupId}) async {
  final title = TextEditingController();
  var start = DateTime.now().add(const Duration(days: 7));
  var days = 2;
  final ok = await showDialog<bool>(
    context: context,
    builder: (context) => StatefulBuilder(
      builder: (context, setState) => AlertDialog(
        title: const Text(S.newItinerary),
        content: Column(mainAxisSize: MainAxisSize.min, children: [
          TextField(controller: title, autofocus: true, decoration: const InputDecoration(labelText: S.itineraryTitle)),
          ListTile(
            contentPadding: EdgeInsets.zero,
            title: const Text(S.startDate),
            subtitle: Text(_fmt(start)),
            trailing: const Icon(Icons.calendar_month),
            onTap: () async {
              final d = await showDatePicker(context: context, initialDate: start, firstDate: DateTime(2020), lastDate: DateTime(2100));
              if (d != null) setState(() => start = d);
            },
          ),
          Row(children: [
            const Text(S.dayCount),
            const Spacer(),
            IconButton(onPressed: days > 1 ? () => setState(() => days--) : null, icon: const Icon(Icons.remove)),
            Text('$days'),
            IconButton(onPressed: days < 30 ? () => setState(() => days++) : null, icon: const Icon(Icons.add)),
          ]),
        ]),
        actions: [
          TextButton(onPressed: () => Navigator.pop(context, false), child: const Text(S.cancel)),
          FilledButton(onPressed: () => Navigator.pop(context, true), child: const Text(S.save)),
        ],
      ),
    ),
  );
  if (ok != true || title.text.trim().isEmpty || !context.mounted) return;
  try {
    final it = await ref.read(tripsRepositoryProvider).create(title: title.text.trim(), startDate: start, days: days, groupId: groupId);
    ref.invalidate(itinerariesProvider);
    if (groupId != null) ref.invalidate(groupProvider(groupId));
    if (context.mounted) context.push('/itineraries/${it.id}');
  } on ApiException catch (e) {
    if (context.mounted) _snack(context, e.message, error: true);
  }
}

/// ST05: lịch trình theo ngày, kéo thả để sắp xếp, tối ưu thứ tự.
class ItineraryScreen extends ConsumerStatefulWidget {
  const ItineraryScreen({super.key, required this.id});
  final String id;
  @override
  ConsumerState<ItineraryScreen> createState() => _ItineraryScreenState();
}

class _ItineraryScreenState extends ConsumerState<ItineraryScreen> {
  Itinerary? _it;
  String? _error;
  bool _busy = false;

  /// P2: cảnh báo thời tiết (null: chưa tải xong hoặc chưa có dịch vụ thời tiết, khi đó không hiện gì).
  ItineraryWeather? _weather;

  /// MU06: mùa thiên tai của các tỉnh trong lịch trình, vào đúng các tháng đi.
  List<SeasonSummary> _hazards = const [];

  TripsRepository get _repo => ref.read(tripsRepositoryProvider);

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    try {
      final it = await _repo.itinerary(widget.id);
      if (mounted) setState(() => _it = it);
      unawaited(_loadWeather());
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  /// Thời tiết chỉ là thông tin thêm: lỗi thì bỏ qua, lịch trình vẫn dùng bình thường.
  Future<void> _loadWeather() async {
    try {
      final w = await _repo.itineraryWeather(widget.id);
      if (mounted) setState(() => _weather = w);
    } on ApiException {
      // giữ cảnh báo cũ
    }
    try {
      final hazards = await ref.read(seasonRepositoryProvider).itineraryHazards(widget.id);
      if (mounted) setState(() => _hazards = hazards);
    } on ApiException {
      // không bắt buộc
    }
  }

  Future<void> _run(Future<Itinerary> Function() action) async {
    setState(() => _busy = true);
    try {
      final it = await action();
      if (mounted) setState(() => _it = it);
      unawaited(_loadWeather());
      ref.invalidate(itinerariesProvider);
    } on ApiException catch (e) {
      if (mounted) _snack(context, e.fieldErrors.values.expand((v) => v).firstOrNull ?? e.message, error: true);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  /// ST06: công khai thì mọi người mở xem và sao chép được (lịch trình nhóm vẫn chỉ trong nhóm).
  Future<void> _setPublic(bool isPublic) async {
    final it = _it!;
    await _run(() => _repo.update(widget.id, title: it.title, startDate: it.startDate, isPublic: isPublic));
    if (mounted) _snack(context, isPublic ? S.itineraryNowPublic : S.itineraryNowPrivate);
  }

  /// ST06: đăng bài kèm lịch trình (và các địa điểm của nó); lịch trình phải công khai để người khác mở được.
  Future<void> _shareToFeed() async {
    var it = _it!;
    if (!it.isPublic) {
      if (!it.canEdit) return;
      final ok = await showDialog<bool>(
        context: context,
        builder: (context) => AlertDialog(
          content: const Text(S.shareMakesPublic),
          actions: [
            TextButton(onPressed: () => Navigator.pop(context, false), child: const Text(S.cancel)),
            TextButton(onPressed: () => Navigator.pop(context, true), child: const Text(S.confirm)),
          ],
        ),
      );
      if (ok != true) return;
      await _run(() => _repo.update(widget.id, title: it.title, startDate: it.startDate, isPublic: true));
      if (_it?.isPublic != true) return;
      it = _it!;
    }
    final places = <PlaceSummary>[];
    for (final item in it.days.expand((d) => d.items)) {
      if (places.length < 10 && places.every((p) => p.id != item.place.id)) {
        places.add(PlaceSummary(
          id: item.place.id, name: item.place.name, categoryId: 0, categoryName: item.place.categoryName,
          provinceName: item.place.provinceName, latitude: item.place.latitude, longitude: item.place.longitude, rating: 0, ratingCount: 0,
        ));
      }
    }
    if (!mounted) return;
    await context.push('/compose', extra: ComposeArgs(places: places, itineraryId: it.id, itineraryTitle: it.title));
  }

  /// P2: sao chép thành lịch trình riêng của mình, chọn ngày bắt đầu mới.
  Future<void> _copy() async {
    final it = _it!;
    final today = DateUtils.dateOnly(DateTime.now());
    final start = await showDatePicker(
      context: context,
      helpText: S.copyStartDate,
      initialDate: it.startDate.isBefore(today) ? today.add(const Duration(days: 7)) : it.startDate,
      firstDate: DateTime(2020),
      lastDate: DateTime(2100),
    );
    if (start == null || !mounted) return;
    setState(() => _busy = true);
    try {
      final copy = await _repo.copy(widget.id, startDate: start);
      ref.invalidate(itinerariesProvider);
      if (!mounted) return;
      _snack(context, S.itineraryCopied);
      context.push('/itineraries/${copy.id}');
    } on ApiException catch (e) {
      if (mounted) _snack(context, e.message, error: true);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _addPlace(ItineraryDay day) async {
    final p = await pickPlace(context);
    if (p != null) await _run(() => _repo.addItem(widget.id, day.id, p.id));
  }

  Future<void> _optimize(ItineraryDay day) async {
    if (day.items.length < 2) {
      _snack(context, S.needTwoPlaces);
      return;
    }
    setState(() => _busy = true);
    try {
      final r = await _repo.optimize(widget.id, day.id, apply: false, startTime: day.items.first.plannedTime ?? '08:00');
      if (!mounted) return;
      setState(() => _busy = false);
      final apply = await showModalBottomSheet<bool>(
        context: context,
        showDragHandle: true,
        isScrollControlled: true,
        builder: (context) => _OptimizeSheet(result: r),
      );
      if (apply == true) {
        await _run(() async {
          await _repo.optimize(widget.id, day.id, apply: true, startTime: day.items.first.plannedTime ?? '08:00');
          return _repo.itinerary(widget.id);
        });
        if (mounted) _snack(context, S.optimizeApplied);
      }
    } on ApiException catch (e) {
      if (mounted) _snack(context, e.message, error: true);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _editItem(ItineraryItem item) async {
    final it = _it!;
    final stay = TextEditingController(text: '${item.stayMinutes}');
    final note = TextEditingController(text: item.note ?? '');
    String? time = item.plannedTime;
    String? dayId;
    final ok = await showDialog<bool>(
      context: context,
      builder: (context) => StatefulBuilder(
        builder: (context, setState) => AlertDialog(
          title: Text(item.place.name),
          content: SingleChildScrollView(
            child: Column(mainAxisSize: MainAxisSize.min, children: [
              ListTile(
                contentPadding: EdgeInsets.zero,
                title: const Text(S.plannedTime),
                subtitle: Text(time ?? '--:--'),
                trailing: const Icon(Icons.schedule),
                onTap: () async {
                  final parts = (time ?? '08:00').split(':');
                  final t = await showTimePicker(
                      context: context, initialTime: TimeOfDay(hour: int.parse(parts[0]), minute: int.parse(parts[1])));
                  if (t != null) {
                    setState(() => time = '${t.hour.toString().padLeft(2, '0')}:${t.minute.toString().padLeft(2, '0')}');
                  }
                },
              ),
              TextField(controller: stay, keyboardType: TextInputType.number, decoration: const InputDecoration(labelText: S.stayMinutes)),
              TextField(controller: note, decoration: const InputDecoration(labelText: S.note)),
              if (it.days.length > 1)
                DropdownButtonFormField<String>(
                  initialValue: null,
                  decoration: const InputDecoration(labelText: S.moveToDay),
                  items: [for (final d in it.days) DropdownMenuItem(value: d.id, child: Text(S.dayLabel(d.dayNumber)))],
                  onChanged: (v) => dayId = v,
                ),
            ]),
          ),
          actions: [
            TextButton(onPressed: () => Navigator.pop(context, false), child: const Text(S.cancel)),
            FilledButton(onPressed: () => Navigator.pop(context, true), child: const Text(S.save)),
          ],
        ),
      ),
    );
    if (ok != true) return;
    await _run(() => _repo.updateItem(widget.id, item.id,
        time: time, stay: int.tryParse(stay.text) ?? item.stayMinutes, note: note.text.trim().isEmpty ? null : note.text.trim(), dayId: dayId));
  }

  @override
  Widget build(BuildContext context) {
    final it = _it;
    if (it == null) {
      return Scaffold(appBar: AppBar(), body: Center(child: _error == null ? const CircularProgressIndicator() : Text(_error!)));
    }
    return DefaultTabController(
      length: it.days.length,
      child: Scaffold(
        appBar: AppBar(
          title: Text(it.title),
          actions: [
            if (it.canEdit)
              IconButton(
                key: const Key('itinerary_recap'),
                tooltip: S.tripRecap,
                icon: const Icon(Icons.insights_outlined),
                onPressed: () => context.push('/itineraries/${widget.id}/recap'),
              ),
            IconButton(
              key: const Key('itinerary_lodging'),
              tooltip: S.lodgingSuggestions,
              icon: const Icon(Icons.hotel_outlined),
              onPressed: () => context.push('/itineraries/${widget.id}/lodging'),
            ),
            PopupMenuButton<String>(
              key: const Key('itinerary_menu'),
              onSelected: (v) async {
                if (v == 'day') await _run(() => _repo.addDay(widget.id));
                if (v == 'public') await _setPublic(!it.isPublic);
                if (v == 'share') await _shareToFeed();
                if (v == 'copy') await _copy();
                if (v == 'delete') {
                  await _repo.delete(widget.id);
                  ref.invalidate(itinerariesProvider);
                  if (context.mounted) context.pop();
                }
              },
              itemBuilder: (_) => [
                if (it.canEdit) const PopupMenuItem(value: 'day', child: Text(S.addDay)),
                if (it.canEdit && it.groupId == null)
                  PopupMenuItem(value: 'public', child: Text(it.isPublic ? S.makePrivate : S.makePublic)),
                if (it.canEdit || it.isPublic) const PopupMenuItem(value: 'share', child: Text(S.shareToFeed)),
                const PopupMenuItem(value: 'copy', child: Text(S.copyItinerary)),
                if (it.canEdit) const PopupMenuItem(value: 'delete', child: Text(S.deleteItinerary)),
              ],
            ),
          ],
          bottom: TabBar(
            isScrollable: true,
            tabAlignment: TabAlignment.start,
            tabs: [
              for (final d in it.days)
                Tab(
                  child: Row(mainAxisSize: MainAxisSize.min, children: [
                    Text('${S.dayLabel(d.dayNumber)} · ${d.date.day}/${d.date.month}'),
                    if (_weather?.days[d.id]?.hasAlerts ?? false)
                      const Padding(
                        padding: EdgeInsets.only(left: 4),
                        child: Icon(Icons.warning_amber_rounded, size: 16, color: TourVColors.warning),
                      ),
                  ]),
                ),
            ],
          ),
        ),
        body: Column(children: [
          if (_busy) const LinearProgressIndicator(minHeight: 2),
          if (it.groupName != null)
            Container(
              width: double.infinity,
              color: TourVColors.field,
              padding: const EdgeInsets.all(8),
              child: Text('${S.groupItineraries}: ${it.groupName}', textAlign: TextAlign.center),
            ),
          if ((_weather?.alertCount ?? 0) > 0) WeatherAlertBanner(count: _weather!.alertCount),
          for (final h in _hazards) Padding(padding: const EdgeInsets.fromLTRB(12, 8, 12, 0), child: HazardBanner(season: h)),
          Expanded(
            child: TabBarView(children: [
              for (final day in it.days)
                Column(children: [
                  DayWeatherBar(weather: _weather?.days[day.id], today: DateUtils.dateOnly(DateTime.now())),
                  Expanded(
                    child: day.items.isEmpty
                        ? const Center(child: Padding(padding: EdgeInsets.all(24), child: Text(S.emptyDay, textAlign: TextAlign.center)))
                        : ReorderableListView(
                            buildDefaultDragHandles: it.canEdit,
                            onReorderItem: (from, to) {
                              final ids = day.items.map((x) => x.id).toList();
                              final moved = ids.removeAt(from);
                              ids.insert(to, moved);
                              _run(() => _repo.reorder(widget.id, day.id, ids));
                            },
                            children: [
                              for (final item in day.items)
                                ListTile(
                                  key: ValueKey(item.id),
                                  leading: ClipRRect(
                                    borderRadius: BorderRadius.circular(8),
                                    child: SizedBox(
                                        width: 48, height: 48, child: PlaceImageView(url: mediaUrlOrNull(item.place.thumbnailUrl), iconSize: 18, categoryName: item.place.categoryName)),
                                  ),
                                  title: Text(item.place.name),
                                  subtitle: Column(crossAxisAlignment: CrossAxisAlignment.start, mainAxisSize: MainAxisSize.min, children: [
                                    Text([
                                      if (item.plannedTime != null) item.plannedTime!,
                                      '${item.stayMinutes} phút',
                                      if (item.place.openingHoursText != null) item.place.openingHoursText!,
                                      if (item.note != null) item.note!,
                                    ].join(' · ')),
                                    ItemWeatherLines(weather: _weather?.days[day.id]?.items[item.id]),
                                  ]),
                                  onTap: () => context.push('/places/${item.place.id}'),
                                  trailing: it.canEdit
                                      ? PopupMenuButton<String>(
                                          onSelected: (v) => v == 'edit' ? _editItem(item) : _run(() => _repo.deleteItem(widget.id, item.id)),
                                          itemBuilder: (_) => const [
                                            PopupMenuItem(value: 'edit', child: Text(S.editItem)),
                                            PopupMenuItem(value: 'delete', child: Text(S.delete)),
                                          ],
                                        )
                                      : null,
                                ),
                            ],
                          ),
                  ),
                  if (it.canEdit)
                    SafeArea(
                      top: false,
                      child: Padding(
                        padding: const EdgeInsets.all(12),
                        child: Row(children: [
                          Expanded(
                            child: OutlinedButton.icon(
                                onPressed: _busy ? null : () => _addPlace(day), icon: const Icon(Icons.add_location_alt_outlined), label: const Text(S.addPlace)),
                          ),
                          const SizedBox(width: 8),
                          Expanded(
                            child: FilledButton.icon(
                              key: const Key('optimize_day'),
                              onPressed: _busy ? null : () => _optimize(day),
                              icon: const Icon(Icons.route),
                              label: const Text(S.optimize),
                            ),
                          ),
                          if (it.days.length > 1)
                            IconButton(
                              tooltip: S.deleteDay,
                              onPressed: _busy ? null : () => _run(() => _repo.deleteDay(widget.id, day.id)),
                              icon: const Icon(Icons.delete_outline),
                            ),
                        ]),
                      ),
                    ),
                ]),
            ]),
          ),
        ]),
      ),
    );
  }
}

class _OptimizeSheet extends StatelessWidget {
  const _OptimizeSheet({required this.result});
  final OptimizeResult result;

  @override
  Widget build(BuildContext context) {
    final r = result;
    final theme = Theme.of(context);
    return SafeArea(
      child: Padding(
        padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
        child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          Text(S.optimizeTitle, style: theme.textTheme.titleLarge, textAlign: TextAlign.center),
          const SizedBox(height: 8),
          Text(S.kmBeforeAfter(r.kmBefore, r.kmAfter), textAlign: TextAlign.center, style: theme.textTheme.titleMedium),
          Text(r.kmSaved > 0 ? S.saved(r.kmSaved, r.savedPercent) : S.alreadyOptimal,
              textAlign: TextAlign.center, style: const TextStyle(color: TourVColors.primary, fontWeight: FontWeight.w600)),
          const SizedBox(height: 8),
          Flexible(
            child: ListView(shrinkWrap: true, children: [
              for (var i = 0; i < r.schedule.length; i++)
                ListTile(
                  dense: true,
                  leading: CircleAvatar(radius: 14, child: Text('${i + 1}', style: const TextStyle(fontSize: 12))),
                  title: Text(r.schedule[i].placeName),
                  subtitle: Text([
                    '${r.schedule[i].arrival} - ${r.schedule[i].departure}',
                    if (i > 0) '${r.schedule[i].travelKm.toStringAsFixed(1)} km',
                    if (r.schedule[i].waitMinutes > 0) S.waitMinutes(r.schedule[i].waitMinutes),
                  ].join(' · ')),
                  trailing: r.schedule[i].openingHoursOk ? null : const Icon(Icons.warning_amber, color: TourVColors.danger),
                ),
            ]),
          ),
          for (final w in r.warnings)
            Padding(
              padding: const EdgeInsets.only(top: 4),
              child: Text(w, style: const TextStyle(color: TourVColors.danger)),
            ),
          const SizedBox(height: 12),
          Row(children: [
            Expanded(child: OutlinedButton(onPressed: () => Navigator.pop(context, false), child: const Text(S.cancel))),
            const SizedBox(width: 8),
            Expanded(child: FilledButton(onPressed: () => Navigator.pop(context, true), child: const Text(S.apply))),
          ]),
        ]),
      ),
    );
  }
}

/// ST06: lịch trình công khai của một người (xem từ trang cá nhân).
final userItinerariesProvider =
    FutureProvider.autoDispose.family<List<ItinerarySummary>, String>((ref, id) => ref.watch(tripsRepositoryProvider).ofUser(id));

class UserItinerariesScreen extends ConsumerWidget {
  const UserItinerariesScreen({super.key, required this.userId});
  final String userId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final list = ref.watch(userItinerariesProvider(userId));
    return Scaffold(
      appBar: AppBar(title: const Text(S.publicItineraries)),
      body: list.when(
        loading: () => const SkeletonList(),
        error: (e, _) => ErrorState(error: e, onRetry: () => ref.invalidate(userItinerariesProvider(userId))),
        data: (items) => items.isEmpty
            ? const Center(child: Text(S.noPublicItineraries))
            : ListView(children: [for (final i in items) ItineraryTile(item: i)]),
      ),
    );
  }
}

/// NH01: danh sách nhóm, tạo nhóm, tham gia bằng mã.
class GroupsTab extends ConsumerWidget {
  const GroupsTab({super.key});

  Future<void> _create(BuildContext context, WidgetRef ref) async {
    final name = TextEditingController();
    int? provinceId;
    DateTime? start;
    final provinces = await ref.read(provincesProvider.future);
    if (!context.mounted) return;
    final ok = await showDialog<bool>(
      context: context,
      builder: (context) => StatefulBuilder(
        builder: (context, setState) => AlertDialog(
          title: const Text(S.newGroup),
          content: Column(mainAxisSize: MainAxisSize.min, children: [
            TextField(controller: name, autofocus: true, decoration: const InputDecoration(labelText: S.groupName)),
            DropdownButtonFormField<int>(
              initialValue: provinceId,
              isExpanded: true,
              decoration: const InputDecoration(labelText: S.destination),
              items: [for (final p in provinces) DropdownMenuItem(value: p.id, child: Text(p.name))],
              onChanged: (v) => provinceId = v,
            ),
            ListTile(
              contentPadding: EdgeInsets.zero,
              title: const Text(S.startDate),
              subtitle: Text(start == null ? '--' : _fmt(start!)),
              onTap: () async {
                final d = await showDatePicker(context: context, firstDate: DateTime(2020), lastDate: DateTime(2100), initialDate: DateTime.now());
                if (d != null) setState(() => start = d);
              },
            ),
          ]),
          actions: [
            TextButton(onPressed: () => Navigator.pop(context, false), child: const Text(S.cancel)),
            FilledButton(onPressed: () => Navigator.pop(context, true), child: const Text(S.save)),
          ],
        ),
      ),
    );
    if (ok != true || name.text.trim().isEmpty || !context.mounted) return;
    try {
      final g = await ref.read(tripsRepositoryProvider).createGroup(name: name.text.trim(), provinceId: provinceId, start: start);
      ref.invalidate(groupsProvider);
      if (context.mounted) context.push('/groups/${g.id}');
    } on ApiException catch (e) {
      if (context.mounted) _snack(context, e.message, error: true);
    }
  }

  Future<void> _join(BuildContext context, WidgetRef ref) async {
    final code = TextEditingController();
    final ok = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text(S.joinGroup),
        content: TextField(controller: code, autofocus: true, textCapitalization: TextCapitalization.characters,
            decoration: const InputDecoration(labelText: S.inviteCode)),
        actions: [
          TextButton(onPressed: () => Navigator.pop(context, false), child: const Text(S.cancel)),
          FilledButton(onPressed: () => Navigator.pop(context, true), child: const Text(S.joinGroup)),
        ],
      ),
    );
    if (ok != true || !context.mounted) return;
    try {
      final g = await ref.read(tripsRepositoryProvider).join(code.text.trim());
      ref.invalidate(groupsProvider);
      if (context.mounted) context.push('/groups/${g.id}');
    } on ApiException catch (e) {
      if (context.mounted) _snack(context, e.message, error: true);
    }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final data = ref.watch(groupsProvider);
    return Scaffold(
      body: Column(children: [
        Padding(
          padding: const EdgeInsets.all(12),
          child: Row(children: [
            Expanded(child: OutlinedButton.icon(onPressed: () => _join(context, ref), icon: const Icon(Icons.vpn_key_outlined), label: const Text(S.joinGroup))),
            const SizedBox(width: 8),
            Expanded(child: FilledButton.icon(onPressed: () => _create(context, ref), icon: const Icon(Icons.group_add_outlined), label: const Text(S.newGroup))),
          ]),
        ),
        Expanded(
          child: RefreshIndicator(
            onRefresh: () => Future.wait([ref.refresh(groupInvitesProvider.future), ref.refresh(groupsProvider.future)]),
            child: ListView(children: [
              // Chốt 06/12/2026: lời mời từ bạn bè, trả lời ngay tại đây
              const GroupInvitesSection(),
              ...data.when(
                loading: () => const [SkeletonList(itemCount: 3, shrinkWrap: true)],
                error: (e, _) => [Padding(padding: const EdgeInsets.all(24), child: Center(child: Text(_err(e))))],
                data: (list) => list.isEmpty
                    ? const [Padding(padding: EdgeInsets.all(24), child: Center(child: Text(S.noGroups)))]
                    : [
                        for (final g in list)
                          ListTile(
                            leading: const CircleAvatar(backgroundColor: TourVColors.field, child: Icon(Icons.groups_outlined, color: TourVColors.primary)),
                            title: Text(g.name),
                            subtitle: Text([?g.provinceName, if (g.startDate != null) _fmt(g.startDate!), '${g.memberCount} ${S.members.toLowerCase()}'].join(' · ')),
                            trailing: g.isLeader ? const Chip(label: Text(S.leader), visualDensity: VisualDensity.compact) : null,
                            onTap: () => context.push('/groups/${g.id}'),
                          ),
                      ],
              ),
            ]),
          ),
        ),
      ]),
    );
  }
}

class GroupScreen extends ConsumerWidget {
  const GroupScreen({super.key, required this.id});
  final String id;

  /// Chốt 06/12/2026: mời bạn bè (họ tự Chấp nhận) hoặc gửi mã mời (Sao chép / Chia sẻ qua Zalo, Messenger…).
  Future<void> _invite(BuildContext context, GroupDetail g) => showModalBottomSheet<void>(
        context: context,
        isScrollControlled: true,
        showDragHandle: true,
        builder: (_) => GroupInviteSheet(groupId: g.id, groupName: g.name),
      );

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final data = ref.watch(groupProvider(id));
    final repo = ref.read(tripsRepositoryProvider);
    return Scaffold(
      appBar: AppBar(
        title: Text(data.value?.name ?? S.groups),
        actions: [
          IconButton(
            tooltip: S.leaveGroup,
            icon: const Icon(Icons.logout),
            onPressed: () async {
              final ok = await showDialog<bool>(
                context: context,
                builder: (context) => AlertDialog(
                  content: const Text(S.leaveGroupConfirm),
                  actions: [
                    TextButton(onPressed: () => Navigator.pop(context, false), child: const Text(S.cancel)),
                    TextButton(onPressed: () => Navigator.pop(context, true), child: const Text(S.leaveGroup)),
                  ],
                ),
              );
              if (ok != true) return;
              await repo.leave(id);
              ref.invalidate(groupsProvider);
              if (context.mounted) context.pop();
            },
          ),
        ],
      ),
      body: data.when(
        loading: () => const SkeletonList(),
        error: (e, _) => ErrorState(error: e, onRetry: () => ref.invalidate(groupProvider(id))),
        data: (g) => RefreshIndicator(
          onRefresh: () => ref.refresh(groupProvider(id).future),
          child: ListView(children: [
            MeetupCard(groupId: id, meetup: g.meetup, isLeader: g.isLeader, onChanged: () => ref.invalidate(groupProvider(id))),
            ListTile(
              title: Text(g.name, style: Theme.of(context).textTheme.titleLarge),
              subtitle: Text([?g.provinceName, if (g.startDate != null) _fmt(g.startDate!), if (g.endDate != null) _fmt(g.endDate!)].join(' · ')),
            ),
            if (g.isLeader)
              Padding(
                padding: const EdgeInsets.symmetric(horizontal: 16),
                child: FilledButton.icon(
                    key: const Key('group_invite'),
                    onPressed: () => _invite(context, g),
                    icon: const Icon(Icons.person_add_alt),
                    label: const Text(S.invite)),
              ),
            ListTile(
              key: const Key('group_expenses'),
              leading: const Icon(Icons.account_balance_wallet_outlined),
              title: const Text(S.groupExpenses),
              trailing: const Icon(Icons.chevron_right),
              onTap: () => context.push('/groups/$id/expenses'),
            ),
            ListTile(
              key: const Key('group_discussion'),
              leading: const Icon(Icons.forum_outlined),
              title: const Text(S.groupDiscussion),
              trailing: const Icon(Icons.chevron_right),
              onTap: () => context.push('/groups/$id/discussion'),
            ),
            ListTile(
              key: const Key('group_polls'),
              leading: const Icon(Icons.how_to_vote_outlined),
              title: const Text(S.groupPolls),
              trailing: const Icon(Icons.chevron_right),
              onTap: () => context.push('/groups/$id/polls'),
            ),
            ListTile(
              key: const Key('group_checklist'),
              leading: const Icon(Icons.checklist_outlined),
              title: const Text(S.groupChecklist),
              trailing: const Icon(Icons.chevron_right),
              onTap: () => context.push('/groups/$id/checklist'),
            ),
            ListTile(title: Text('${S.groupItineraries} (${g.itineraries.length})', style: Theme.of(context).textTheme.titleSmall),
                trailing: IconButton(icon: const Icon(Icons.add), onPressed: () => createItinerary(context, ref, groupId: id))),
            for (final i in g.itineraries) ItineraryTile(item: i),
            ListTile(title: Text('${S.members} (${g.members.length})', style: Theme.of(context).textTheme.titleSmall)),
            for (final m in g.members)
              ListTile(
                leading: UserAvatar(name: m.user.fullName, url: m.user.avatarUrl),
                title: Text(m.user.fullName),
                subtitle: m.isLeader ? const Text(S.leader) : null,
                onTap: () => context.push('/users/${m.user.id}'),
                trailing: g.isLeader && !m.isLeader
                    ? PopupMenuButton<String>(
                        onSelected: (v) async {
                          try {
                            v == 'remove' ? await repo.removeMember(id, m.user.id) : await repo.makeLeader(id, m.user.id);
                            ref.invalidate(groupProvider(id));
                          } on ApiException catch (e) {
                            if (context.mounted) _snack(context, e.message, error: true);
                          }
                        },
                        itemBuilder: (_) => const [
                          PopupMenuItem(value: 'leader', child: Text(S.makeLeader)),
                          PopupMenuItem(value: 'remove', child: Text(S.removeMember)),
                        ],
                      )
                    : null,
              ),
          ]),
        ),
      ),
    );
  }
}

/// Chốt 06/12/2026: bảng "Mời thành viên" của trưởng nhóm: danh sách bạn bè chưa ở trong nhóm (nút Mời) và mã mời
/// (Sao chép, Chia sẻ qua bảng chia sẻ của điện thoại). Không có nhắn tin trong app.
class GroupInviteSheet extends ConsumerStatefulWidget {
  const GroupInviteSheet({super.key, required this.groupId, required this.groupName});
  final String groupId;
  final String groupName;

  @override
  ConsumerState<GroupInviteSheet> createState() => _GroupInviteSheetState();
}

class _GroupInviteSheetState extends ConsumerState<GroupInviteSheet> {
  final _sending = <String>{};
  ({String code, DateTime expiresAt})? _code;
  bool _loadingCode = false;

  Future<void> _inviteFriend(InvitableFriend f) async {
    setState(() => _sending.add(f.user.id));
    try {
      await ref.read(tripsRepositoryProvider).inviteFriend(widget.groupId, f.user.id);
      ref.invalidate(invitableFriendsProvider(widget.groupId));
      if (mounted) _snack(context, S.friendInvited(f.user.fullName));
    } on ApiException catch (e) {
      if (mounted) _snack(context, e.message, error: true);
    } finally {
      if (mounted) setState(() => _sending.remove(f.user.id));
    }
  }

  Future<void> _getCode() async {
    setState(() => _loadingCode = true);
    try {
      final code = await ref.read(tripsRepositoryProvider).invite(widget.groupId);
      if (mounted) setState(() => _code = code);
    } on ApiException catch (e) {
      if (mounted) _snack(context, e.message, error: true);
    } finally {
      if (mounted) setState(() => _loadingCode = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final text = Theme.of(context).textTheme;
    final friends = ref.watch(invitableFriendsProvider(widget.groupId));
    final code = _code;
    return SafeArea(
      child: ConstrainedBox(
        constraints: BoxConstraints(maxHeight: MediaQuery.sizeOf(context).height * 0.8),
        child: ListView(shrinkWrap: true, padding: const EdgeInsets.fromLTRB(16, 0, 16, 16), children: [
          Text(S.invite, style: text.titleLarge),
          const SizedBox(height: 12),
          Text(S.inviteFriends, style: text.titleSmall),
          friends.when(
            loading: () => const SkeletonList(itemCount: 3, shrinkWrap: true),
            error: (e, _) => ErrorState(error: e, onRetry: () => ref.invalidate(invitableFriendsProvider(widget.groupId)), compact: true),
            data: (list) => list.isEmpty
                ? const Padding(padding: EdgeInsets.symmetric(vertical: 8), child: Text(S.noFriendsToInvite))
                : Column(children: [
                    for (final f in list)
                      ListTile(
                        contentPadding: EdgeInsets.zero,
                        leading: UserAvatar(name: f.user.fullName, url: f.user.avatarUrl),
                        title: Text(f.user.fullName),
                        trailing: f.invited
                            ? const OutlinedButton(onPressed: null, child: Text(S.invitedFriend))
                            : FilledButton(
                                key: Key('invite_friend_${f.user.id}'),
                                style: _compactFilled,
                                onPressed: _sending.contains(f.user.id) ? null : () => _inviteFriend(f),
                                child: const Text(S.inviteFriendAction),
                              ),
                      ),
                  ]),
          ),
          const Divider(height: 24),
          Text(S.inviteByCode, style: text.titleSmall),
          const SizedBox(height: 8),
          if (code == null)
            Align(
              alignment: Alignment.centerLeft,
              child: OutlinedButton.icon(
                key: const Key('get_invite_code'),
                onPressed: _loadingCode ? null : _getCode,
                icon: const Icon(Icons.vpn_key_outlined),
                label: const Text(S.getInviteCode),
              ),
            )
          else ...[
            SelectableText(code.code, key: const Key('invite_code'), style: text.headlineSmall?.copyWith(letterSpacing: 2)),
            Text(S.inviteExpires(_time(code.expiresAt.toLocal())), style: text.bodySmall),
            const SizedBox(height: 8),
            Row(children: [
              OutlinedButton.icon(
                onPressed: () async {
                  await Clipboard.setData(ClipboardData(text: code.code));
                  if (context.mounted) _snack(context, S.copied);
                },
                icon: const Icon(Icons.copy),
                label: const Text(S.copy),
              ),
              const SizedBox(width: 8),
              FilledButton.icon(
                key: const Key('share_invite_code'),
                style: _compactFilled,
                onPressed: () => ref.read(shareTextProvider)(
                    S.groupInviteShare(widget.groupName, code.code, _time(code.expiresAt.toLocal())), S.invite),
                icon: const Icon(Icons.share_outlined),
                label: const Text(S.shareCode),
              ),
            ]),
          ],
        ]),
      ),
    );
  }
}

/// Lời mời vào nhóm từ bạn bè, đang chờ trả lời: nhóm, người mời, hạn, nút Từ chối / Chấp nhận.
/// [showEmpty] = hiện dòng "Không có lời mời" (màn hình riêng); trong tab Nhóm thì ẩn hẳn khi không có lời mời.
class GroupInvitesSection extends ConsumerWidget {
  const GroupInvitesSection({super.key, this.showEmpty = false});
  final bool showEmpty;

  Future<void> _respond(BuildContext context, WidgetRef ref, GroupInviteOffer i, bool accept) async {
    final repo = ref.read(tripsRepositoryProvider);
    try {
      if (accept) {
        final g = await repo.acceptGroupInvite(i.id);
        ref.invalidate(groupInvitesProvider);
        ref.invalidate(groupsProvider);
        if (context.mounted) context.push('/groups/${g.id}');
      } else {
        await repo.declineGroupInvite(i.id);
        ref.invalidate(groupInvitesProvider);
        if (context.mounted) _snack(context, S.inviteDeclined);
      }
    } on ApiException catch (e) {
      ref.invalidate(groupInvitesProvider);
      if (context.mounted) _snack(context, e.message, error: true);
    }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final data = ref.watch(groupInvitesProvider);
    final list = data.value ?? const <GroupInviteOffer>[];
    final text = Theme.of(context).textTheme;
    if (list.isEmpty) {
      if (!showEmpty) return const SizedBox.shrink();
      return Padding(
        padding: const EdgeInsets.all(24),
        child: Center(child: data.isLoading ? const CircularProgressIndicator() : Text(data.hasError ? _err(data.error!) : S.noGroupInvites)),
      );
    }
    return Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
      Padding(padding: const EdgeInsets.fromLTRB(16, 8, 16, 4), child: Text('${S.groupInvites} (${list.length})', style: text.titleSmall)),
      for (final i in list)
        Card(
          key: Key('group_invite_${i.id}'),
          margin: const EdgeInsets.symmetric(horizontal: 12, vertical: 4),
          child: Padding(
            padding: const EdgeInsets.fromLTRB(16, 12, 16, 8),
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Text(i.groupName, style: text.titleMedium),
              Text([
                if (i.inviter != null) S.groupInviteFrom(i.inviter!.fullName),
                ?i.provinceName,
                if (i.startDate != null) _fmt(i.startDate!),
                '${i.memberCount} ${S.members.toLowerCase()}',
              ].join(' · ')),
              Text(S.inviteExpires(_time(i.expiresAt.toLocal())), style: text.bodySmall),
              Row(mainAxisAlignment: MainAxisAlignment.end, children: [
                TextButton(
                  key: Key('decline_invite_${i.id}'),
                  onPressed: () => _respond(context, ref, i, false),
                  child: const Text(S.declineInvite),
                ),
                const SizedBox(width: 8),
                FilledButton(
                  key: Key('accept_invite_${i.id}'),
                  style: _compactFilled,
                  onPressed: () => _respond(context, ref, i, true),
                  child: const Text(S.acceptInvite),
                ),
              ]),
            ]),
          ),
        ),
    ]);
  }
}

/// Mở từ thông báo "… mời bạn tham gia nhóm …".
class GroupInvitesScreen extends ConsumerWidget {
  const GroupInvitesScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) => Scaffold(
        appBar: AppBar(title: const Text(S.groupInvites)),
        body: RefreshIndicator(
          onRefresh: () => ref.refresh(groupInvitesProvider.future),
          child: ListView(children: const [GroupInvitesSection(showEmpty: true)]),
        ),
      );
}
