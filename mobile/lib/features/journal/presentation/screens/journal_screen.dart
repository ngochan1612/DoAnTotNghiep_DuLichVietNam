import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:latlong2/latlong.dart';

import '../../../../core/api/api_exception.dart';
import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/map/osm_map.dart';
import '../../../../core/media/media_url.dart';
import '../../../../core/theme/app_theme.dart';
import '../../../ai/ai_screens.dart' show RecommendationsView;
import '../../../auth/presentation/providers/auth_controller.dart';
import '../../../places/presentation/widgets/place_widgets.dart';
import '../../../social/domain/social_models.dart' show PageResult;
import '../../../social/presentation/providers/social_providers.dart';
import '../../../social/presentation/screens/feed_screen.dart';
import '../../data/journal_repository.dart';
import '../../../trips/presentation/screens/trips_screens.dart';
import '../../../../core/widgets/state_views.dart';

final footprintsProvider = FutureProvider.autoDispose.family<Footprints, String>(
    (ref, userId) => ref.watch(journalRepositoryProvider).footprints(userId));
final collectionsProvider = FutureProvider.autoDispose<List<CollectionSummary>>((ref) => ref.watch(journalRepositoryProvider).collections());
final collectionProvider = FutureProvider.autoDispose.family<CollectionDetail, String>(
    (ref, id) => ref.watch(journalRepositoryProvider).collection(id));
final statsProvider = FutureProvider.autoDispose.family<JourneyStats, ({String userId, int year, int? month})>(
    (ref, k) => ref.watch(journalRepositoryProvider).stats(k.userId, k.year, month: k.month));

final timelineProvider =
    NotifierProvider.autoDispose.family<TimelineController, PagedState<CheckInItem>, String>(TimelineController.new);

class TimelineController extends PagedController<CheckInItem> {
  TimelineController(this.userId);
  final String userId;
  @override
  Future<PageResult<CheckInItem>> fetch(String? cursor) => ref.read(journalRepositoryProvider).timeline(userId, cursor: cursor);
}

/// Tab Sổ tay: dấu chân (ST03), dòng thời gian (ST03), bộ sưu tập (ST01), thống kê (ST04).
class JournalScreen extends ConsumerWidget {
  const JournalScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final user = ref.watch(authControllerProvider).value?.user;
    if (user == null) {
      return Scaffold(
        appBar: AppBar(title: const Text(S.tabJournal)),
        body: Center(
          child: Padding(
            padding: const EdgeInsets.all(32),
            child: Column(mainAxisSize: MainAxisSize.min, children: [
              const Icon(Icons.menu_book_outlined, size: 56, color: TourVColors.mint),
              const SizedBox(height: 12),
              const Text(S.journalLogin, textAlign: TextAlign.center),
              const SizedBox(height: 16),
              FilledButton(onPressed: () => ref.read(authControllerProvider.notifier).logout(), child: const Text(S.login)),
            ]),
          ),
        ),
      );
    }
    return DefaultTabController(
      length: 6,
      child: Scaffold(
        appBar: AppBar(
          title: const Text(S.tabJournal),
          bottom: const TabBar(isScrollable: true, tabAlignment: TabAlignment.start, tabs: [
            Tab(text: S.itineraries),
            Tab(text: S.tabRecommendations),
            Tab(text: S.groups),
            Tab(text: S.footprints),
            Tab(text: S.timeline),
            Tab(text: S.stats),
          ]),
        ),
        body: TabBarView(children: [
          const ItinerariesTab(),
          const RecommendationsView(),
          const GroupsTab(),
          _FootprintsTab(userId: user.id),
          _TimelineTab(userId: user.id),
          _StatsTab(userId: user.id),
        ]),
      ),
    );
  }
}

class _FootprintsTab extends ConsumerWidget {
  const _FootprintsTab({required this.userId});
  final String userId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final data = ref.watch(footprintsProvider(userId));
    return data.when(
      loading: () => const SkeletonList(),
      error: (e, _) => ErrorState(error: e, onRetry: () => ref.invalidate(footprintsProvider(userId))),
      data: (f) {
        if (f.places.isEmpty) {
          return const Center(child: Padding(padding: EdgeInsets.all(32), child: Text(S.noFootprints, textAlign: TextAlign.center)));
        }
        final pins = [
          for (final p in f.places)
            MapPin(
              id: p.placeId,
              point: LatLng(p.latitude, p.longitude),
              title: p.name,
              subtitle: '${p.visits} lần',
              onOpen: () => context.push('/places/${p.placeId}'),
            ),
        ];
        return Column(children: [
          Padding(
            padding: const EdgeInsets.all(12),
            child: Text(S.footprintSummary(f.provinces.length, f.places.length, f.totalCheckIns),
                style: Theme.of(context).textTheme.titleSmall),
          ),
          SizedBox(
            height: 44,
            child: ListView(scrollDirection: Axis.horizontal, padding: const EdgeInsets.symmetric(horizontal: 12), children: [
              for (final p in f.provinces)
                Padding(padding: const EdgeInsets.only(right: 6), child: Chip(label: Text('${p.name} · ${p.places}'))),
            ]),
          ),
          Expanded(
            child: PinsMap(pins: pins),
          ),
        ]);
      },
    );
  }
}

class _TimelineTab extends ConsumerWidget {
  const _TimelineTab({required this.userId});
  final String userId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final state = ref.watch(timelineProvider(userId));
    final controller = ref.read(timelineProvider(userId).notifier);
    return RefreshIndicator(
      onRefresh: controller.refresh,
      child: PagedListView<CheckInItem>(
        state: state,
        onLoadMore: controller.loadMore,
        onRetry: controller.refresh,
        empty: S.noFootprints,
        emptyIcon: Icons.where_to_vote_outlined,
        padding: const EdgeInsets.symmetric(vertical: 8),
        itemBuilder: (c) {
          final d = c.localDate;
          return ListTile(
            leading: ClipRRect(
              borderRadius: BorderRadius.circular(8),
              child: SizedBox(width: 56, height: 56, child: PlaceImageView(url: mediaUrlOrNull(c.place.thumbnailUrl), iconSize: 20, categoryName: c.place.categoryName)),
            ),
            title: Text(c.place.name),
            subtitle: Text([
              '${d.day}/${d.month}/${d.year}',
              if (c.place.provinceName != null) c.place.provinceName!,
              if (c.note != null) c.note!,
            ].join(' · ')),
            onTap: () => context.push('/places/${c.place.id}'),
            onLongPress: () async {
              final ok = await showDialog<bool>(
                context: context,
                builder: (context) => AlertDialog(
                  content: const Text(S.deleteCheckIn),
                  actions: [
                    TextButton(onPressed: () => Navigator.pop(context, false), child: const Text(S.cancel)),
                    TextButton(onPressed: () => Navigator.pop(context, true), child: const Text(S.delete)),
                  ],
                ),
              );
              if (ok != true) return;
              await ref.read(journalRepositoryProvider).deleteCheckIn(c.id);
              controller.removeWhere((x) => x.id == c.id);
              ref.invalidate(footprintsProvider(userId));
            },
          );
        },
      ),
    );
  }
}

/// ST01: tạo bộ sưu tập mới (dùng ở Sổ tay và tab Bộ sưu tập của trang cá nhân).
Future<void> createCollection(BuildContext context, WidgetRef ref) async {
  final name = await promptText(context, S.newCollection, S.collectionName);
  if (name == null || name.trim().isEmpty) return;
  try {
    await ref.read(journalRepositoryProvider).createCollection(name.trim());
    ref.invalidate(collectionsProvider);
  } on ApiException catch (e) {
    if (context.mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
  }
}

/// Bài viết đã lưu + các bộ sưu tập của tôi. Hiện ở tab Bộ sưu tập trên trang cá nhân (không còn trong Sổ tay).
List<Widget> collectionTiles(BuildContext context, List<CollectionSummary> list) => [
      // Bài viết đã lưu (bấm 🔖 trên bài viết) nằm cùng chỗ với bộ sưu tập địa điểm.
      ListTile(
        key: const Key('open_saved_posts'),
        leading: const SizedBox(
          width: 56,
          height: 56,
          child: DecoratedBox(
            decoration: BoxDecoration(color: TourVColors.field, borderRadius: BorderRadius.all(Radius.circular(8))),
            child: Icon(Icons.bookmark, color: TourVColors.primary),
          ),
        ),
        title: const Text(S.savedPosts),
        subtitle: const Text(S.savedPostsHint),
        trailing: const Icon(Icons.chevron_right),
        onTap: () => context.push('/saved-posts'),
      ),
      const Divider(height: 1),
      if (list.isEmpty) const Padding(padding: EdgeInsets.all(32), child: Text(S.noCollections, textAlign: TextAlign.center)),
      for (final c in list)
        ListTile(
          leading: ClipRRect(
            borderRadius: BorderRadius.circular(8),
            child: SizedBox(width: 56, height: 56, child: PlaceImageView(url: mediaUrlOrNull(c.coverUrl), iconSize: 20)),
          ),
          title: Text(c.name),
          subtitle: Text(S.placesCount(c.placeCount)),
          onTap: () => context.push('/collections/${c.id}'),
        ),
    ];

Future<String?> promptText(BuildContext context, String title, String label, {String? initial, int maxLines = 1}) {
  final controller = TextEditingController(text: initial);
  return showDialog<String>(
    context: context,
    builder: (context) => AlertDialog(
      title: Text(title),
      content: TextField(controller: controller, autofocus: true, maxLines: maxLines, decoration: InputDecoration(labelText: label)),
      actions: [
        TextButton(onPressed: () => Navigator.pop(context), child: const Text(S.cancel)),
        FilledButton(onPressed: () => Navigator.pop(context, controller.text), child: const Text(S.save)),
      ],
    ),
  );
}

class CollectionScreen extends ConsumerWidget {
  const CollectionScreen({super.key, required this.id});
  final String id;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final data = ref.watch(collectionProvider(id));
    final repo = ref.read(journalRepositoryProvider);
    return Scaffold(
      appBar: AppBar(
        title: Text(data.value?.name ?? S.collections),
        actions: [
          IconButton(
            tooltip: S.deleteCollection,
            icon: const Icon(Icons.delete_outline),
            onPressed: () async {
              await repo.deleteCollection(id);
              ref.invalidate(collectionsProvider);
              if (context.mounted) context.pop();
            },
          ),
        ],
      ),
      body: data.when(
        loading: () => const SkeletonList(),
        error: (e, _) => ErrorState(error: e, onRetry: () => ref.invalidate(collectionProvider(id))),
        data: (c) => c.items.isEmpty
            ? const Center(child: Padding(padding: EdgeInsets.all(32), child: Text(S.emptyCollection, textAlign: TextAlign.center)))
            : ListView(children: [
                for (final item in c.items)
                  ListTile(
                    leading: ClipRRect(
                      borderRadius: BorderRadius.circular(8),
                      child: SizedBox(width: 56, height: 56, child: PlaceImageView(url: mediaUrlOrNull(item.place.thumbnailUrl), iconSize: 20, categoryName: item.place.categoryName)),
                    ),
                    title: Text(item.place.name),
                    subtitle: Text(item.note ?? [item.place.categoryName, if (item.place.provinceName != null) item.place.provinceName!].join(' · ')),
                    onTap: () => context.push('/places/${item.place.id}'),
                    trailing: PopupMenuButton<String>(
                      onSelected: (v) async {
                        if (v == 'note') {
                          final note = await promptText(context, S.privateNote, S.privateNote, initial: item.note, maxLines: 3);
                          if (note == null) return;
                          await repo.savePlace(id, item.place.id, note);
                        } else {
                          await repo.removePlace(id, item.place.id);
                        }
                        ref.invalidate(collectionProvider(id));
                        ref.invalidate(collectionsProvider);
                      },
                      itemBuilder: (_) => const [
                        PopupMenuItem(value: 'note', child: Text(S.privateNote)),
                        PopupMenuItem(value: 'remove', child: Text(S.delete)),
                      ],
                    ),
                  ),
              ]),
      ),
    );
  }
}

class _StatsTab extends ConsumerStatefulWidget {
  const _StatsTab({required this.userId});
  final String userId;
  @override
  ConsumerState<_StatsTab> createState() => _StatsTabState();
}

class _StatsTabState extends ConsumerState<_StatsTab> {
  late int _year = DateTime.now().year;
  int? _month;

  @override
  Widget build(BuildContext context) {
    final data = ref.watch(statsProvider((userId: widget.userId, year: _year, month: _month)));
    final theme = Theme.of(context);
    return ListView(padding: const EdgeInsets.all(16), children: [
      Row(children: [
        IconButton(onPressed: () => setState(() => _month == null ? _year-- : _month = null), icon: const Icon(Icons.chevron_left)),
        Expanded(
          child: Text(_month == null ? S.yearTitle(_year) : S.monthTitle(_month!, _year),
              textAlign: TextAlign.center, style: theme.textTheme.titleMedium),
        ),
        IconButton(
          onPressed: _month == null && _year < DateTime.now().year ? () => setState(() => _year++) : null,
          icon: const Icon(Icons.chevron_right),
        ),
      ]),
      data.when(
        loading: () => const SkeletonList(itemCount: 3, shrinkWrap: true),
        error: (e, _) => ErrorState(error: e, onRetry: () => ref.invalidate(statsProvider((userId: widget.userId, year: _year, month: _month))), compact: true),
        data: (s) => Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Row(children: [
            _Metric(S.checkInsLabel, s.checkIns),
            _Metric(S.placesLabel, s.places),
            _Metric(S.provincesLabel, s.provinces),
            _Metric(S.newPlacesLabel, s.newPlaces),
          ]),
          const SizedBox(height: 16),
          _Bars(
            counts: s.counts,
            labels: s.month == null ? S.months : [for (var d = 1; d <= s.counts.length; d++) d % 5 == 1 ? '$d' : ''],
            onTap: s.month == null ? (i) => setState(() => _month = i + 1) : null,
          ),
          const SizedBox(height: 16),
          if (s.byCategory.isNotEmpty) ...[
            Text(S.byCategory, style: theme.textTheme.titleSmall),
            for (final c in s.byCategory) ListTile(dense: true, title: Text(c.name), trailing: Text('${c.count}')),
          ],
          if (s.topProvinces.isNotEmpty) ...[
            Text(S.topProvinces, style: theme.textTheme.titleSmall),
            for (final c in s.topProvinces) ListTile(dense: true, title: Text(c.name), trailing: Text('${c.count}')),
          ],
          const SizedBox(height: 8),
          Text(S.allTime(s.allTimePlaces, s.allTimeProvinces), style: theme.textTheme.bodySmall),
        ]),
      ),
    ]);
  }
}

class _Metric extends StatelessWidget {
  const _Metric(this.label, this.value);
  final String label;
  final int value;
  @override
  Widget build(BuildContext context) => Expanded(
        child: Column(children: [
          Text('$value', style: Theme.of(context).textTheme.headlineSmall?.copyWith(fontWeight: FontWeight.w700, color: TourVColors.primary)),
          Text(label, style: Theme.of(context).textTheme.labelSmall, textAlign: TextAlign.center),
        ]),
      );
}

/// Biểu đồ cột đơn giản (không cần thư viện biểu đồ).
class _Bars extends StatelessWidget {
  const _Bars({required this.counts, required this.labels, this.onTap});
  final List<int> counts;
  final List<String> labels;
  final ValueChanged<int>? onTap;

  @override
  Widget build(BuildContext context) {
    final max = counts.fold<int>(0, (a, b) => b > a ? b : a);
    return SizedBox(
      height: 160,
      child: Row(crossAxisAlignment: CrossAxisAlignment.end, children: [
        for (var i = 0; i < counts.length; i++)
          Expanded(
            child: GestureDetector(
              onTap: onTap == null ? null : () => onTap!(i),
              child: Column(mainAxisAlignment: MainAxisAlignment.end, children: [
                if (counts[i] > 0) Text('${counts[i]}', style: const TextStyle(fontSize: 10)),
                Container(
                  height: max == 0 ? 2 : 2 + 110 * counts[i] / max,
                  margin: const EdgeInsets.symmetric(horizontal: 1.5),
                  decoration: BoxDecoration(
                    color: counts[i] > 0 ? TourVColors.primary : Colors.grey.shade300,
                    borderRadius: const BorderRadius.vertical(top: Radius.circular(3)),
                  ),
                ),
                const SizedBox(height: 4),
                Text(i < labels.length ? labels[i] : '', style: const TextStyle(fontSize: 9), maxLines: 1),
              ]),
            ),
          ),
      ]),
    );
  }
}
