import 'dart:async';

import 'trip_estimate_screen.dart';

import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/location/location_service.dart';
import '../../../../core/theme/app_theme.dart';
import '../../../auth/presentation/widgets/require_login.dart';
import '../../domain/place_models.dart';
import '../providers/places_providers.dart';
import '../widgets/place_widgets.dart';
import '../widgets/places_map.dart';
import '../../../../core/widgets/state_views.dart';

/// Tab Khám phá: tìm kiếm/lọc (DD01) và bản đồ gom cụm (DD02).
class ExploreScreen extends ConsumerStatefulWidget {
  const ExploreScreen({super.key});

  @override
  ConsumerState<ExploreScreen> createState() => _ExploreScreenState();
}

class _ExploreScreenState extends ConsumerState<ExploreScreen> {
  final _search = TextEditingController();
  final _scroll = ScrollController();
  Timer? _debounce;
  bool _showMap = false;
  bool _locating = false;

  @override
  void initState() {
    super.initState();
    _search.text = ref.read(exploreControllerProvider).filter.q;
    _scroll.addListener(() {
      if (_scroll.position.pixels > _scroll.position.maxScrollExtent - 400) {
        ref.read(exploreControllerProvider.notifier).loadMore();
      }
    });
  }

  @override
  void dispose() {
    _debounce?.cancel();
    _search.dispose();
    _scroll.dispose();
    super.dispose();
  }

  PlaceFilter get _filter => ref.read(exploreControllerProvider).filter;
  void _apply(PlaceFilter f) => ref.read(exploreControllerProvider.notifier).setFilter(f);

  void _onQueryChanged(String q) {
    _debounce?.cancel();
    _debounce = Timer(const Duration(milliseconds: 400), () => _apply(_filter.withKeyword(q)));
  }

  Future<void> _pickProvince() async {
    final provinces = await ref.read(provincesProvider.future);
    if (!mounted) return;
    final picked = await _pickFrom<int>(S.chooseProvince, [
      for (final p in provinces) (p.id, p.name),
    ], _filter.provinceId);
    if (picked != null) _apply(_filter.copyWith(provinceId: () => picked.$1));
  }

  Future<void> _pickCategory() async {
    final categories = await ref.read(categoriesProvider.future);
    if (!mounted) return;
    final picked = await _pickFrom<int>(S.chooseCategory, [
      for (final c in categories) (c.id, c.name),
    ], _filter.categoryId);
    if (picked != null) _apply(_filter.copyWith(categoryId: () => picked.$1));
  }

  /// "Gần tôi": chỉ lấy vị trí khi người dùng bấm, rồi chọn bán kính.
  Future<void> _pickRadius() async {
    final radius = await _pickFrom<double>(S.chooseRadius, [
      for (final km in const [1.0, 5.0, 10.0, 25.0, 50.0]) (km, S.radiusKm(km.round())),
      if (_filter.nearMe) (-1.0, S.turnOffNearMe),
    ], _filter.radiusKm);
    if (radius == null) return;
    if (radius.$1 < 0) {
      _apply(_filter.copyWith(near: () => null));
      return;
    }
    setState(() => _locating = true);
    try {
      final pos = await ref.read(locationServiceProvider).current();
      _apply(_filter.copyWith(near: () => (lat: pos.lat, lng: pos.lng, radiusKm: radius.$1)));
    } on LocationException catch (e) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(
        content: Text(e.message),
        action: e.canOpenSettings
            ? SnackBarAction(label: S.openSettings, onPressed: () => ref.read(locationServiceProvider).openSettings())
            : null,
      ));
    } finally {
      if (mounted) setState(() => _locating = false);
    }
  }

  Future<(T, String)?> _pickFrom<T>(String title, List<(T, String)> options, T? selected) =>
      showModalBottomSheet<(T, String)>(
        context: context,
        isScrollControlled: true,
        showDragHandle: true,
        builder: (context) => DraggableScrollableSheet(
          expand: false,
          initialChildSize: options.length > 8 ? 0.7 : 0.45,
          builder: (context, controller) => Column(
            children: [
              Padding(
                padding: const EdgeInsets.only(bottom: 8),
                child: Text(title, style: Theme.of(context).textTheme.titleMedium),
              ),
              Expanded(
                child: ListView(
                  controller: controller,
                  children: [
                    for (final o in options)
                      ListTile(
                        title: Text(o.$2),
                        trailing: o.$1 == selected ? const Icon(Icons.check, color: TourVColors.primary) : null,
                        onTap: () => Navigator.pop(context, o),
                      ),
                  ],
                ),
              ),
            ],
          ),
        ),
      );

  Future<void> _propose() async {
    if (await ensureSignedIn(context, ref) && mounted) context.push('/propose-place');
  }

  @override
  Widget build(BuildContext context) {
    // "Mở bản đồ để chọn" ở tab Gợi ý: chuyển sang chế độ Bản đồ.
    if (ref.watch(exploreOpenMapRequestProvider)) {
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (!mounted) return;
        ref.read(exploreOpenMapRequestProvider.notifier).consume();
        setState(() => _showMap = true);
      });
    }
    final state = ref.watch(exploreControllerProvider);
    final filter = state.filter;
    final provinces = ref.watch(provincesProvider).value ?? const [];
    final categories = ref.watch(categoriesProvider).value ?? const [];
    String? nameOf<T>(List<T> list, int? id, int Function(T) idOf, String Function(T) nameOfItem) {
      if (id == null) return null;
      for (final x in list) {
        if (idOf(x) == id) return nameOfItem(x);
      }
      return null;
    }

    final provinceName = nameOf(provinces, filter.provinceId, (p) => p.id, (p) => p.name);
    final categoryName = nameOf(categories, filter.categoryId, (c) => c.id, (c) => c.name);

    return Scaffold(
      appBar: AppBar(
        title: const Text(S.tabExplore),
        // Trợ lý mở từ Sổ tay và menu ⋯ của bài viết; "Đề xuất của tôi" mở từ trang tài khoản; nút nổi bên dưới vẫn để đề xuất (DD05).
        actions: [
          IconButton(tooltip: 'Dự toán chuyến đi', icon: const Icon(Icons.calculate_outlined),
            onPressed: () => Navigator.of(context).push(MaterialPageRoute<void>(builder: (_) => const TripEstimateScreen()))),
          Padding(
            padding: const EdgeInsets.only(right: 12),
            child: Tooltip(
              message: S.seasonsOpen,
              child: ActionChip(
                key: const Key('open_seasons'),
                avatar: const Icon(Icons.local_florist_outlined, size: 18, color: TourVColors.primary),
                label: const Text(S.seasons),
                labelStyle: const TextStyle(color: TourVColors.darkAccent, fontWeight: FontWeight.w600),
                backgroundColor: TourVColors.field,
                side: BorderSide.none,
                shape: const StadiumBorder(),
                visualDensity: VisualDensity.compact,
                onPressed: () => context.push('/seasons'),
              ),
            ),
          ),
        ],
      ),
      floatingActionButton: FloatingActionButton.extended(
        key: const Key('propose_place'),
        onPressed: _propose,
        icon: const Icon(Icons.add_location_alt_outlined),
        label: const Text(S.proposePlace),
      ),
      body: Column(
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 8, 16, 4),
            child: TextField(
              key: const Key('explore_search'),
              controller: _search,
              onChanged: _onQueryChanged,
              textInputAction: TextInputAction.search,
              decoration: InputDecoration(
                hintText: S.searchPlaces,
                prefixIcon: const Icon(Icons.search),
                suffixIcon: _search.text.isEmpty
                    ? null
                    : IconButton(
                        icon: const Icon(Icons.clear),
                        onPressed: () {
                          _debounce?.cancel();
                          _search.clear();
                          _apply(filter.copyWith(q: ''));
                        },
                      ),
              ),
            ),
          ),
          SizedBox(
            height: 48,
            child: ListView(
              scrollDirection: Axis.horizontal,
              padding: const EdgeInsets.symmetric(horizontal: 12),
              children: [
                _FilterChip(label: provinceName ?? S.allProvinces, active: provinceName != null, onTap: _pickProvince),
                _FilterChip(label: categoryName ?? S.allCategories, active: categoryName != null, onTap: _pickCategory),
                _FilterChip(
                  label: filter.nearMe ? '${S.nearMe} · ${S.radiusKm(filter.radiusKm!.round())}' : S.nearMe,
                  icon: _locating ? null : Icons.near_me_outlined,
                  loading: _locating,
                  active: filter.nearMe,
                  onTap: _locating ? null : _pickRadius,
                ),
                if (!filter.isEmpty)
                  Padding(
                    padding: const EdgeInsets.symmetric(horizontal: 4),
                    child: ActionChip(
                      label: const Text(S.clearFilters),
                      onPressed: () {
                        _debounce?.cancel();
                        _search.clear();
                        _apply(const PlaceFilter());
                      },
                    ),
                  ),
              ],
            ),
          ),
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 4, 16, 8),
            child: SegmentedButton<bool>(
              segments: const [
                ButtonSegment(value: false, icon: Icon(Icons.view_list_outlined), label: Text(S.listView)),
                ButtonSegment(value: true, icon: Icon(Icons.map_outlined), label: Text(S.mapView)),
              ],
              selected: {_showMap},
              onSelectionChanged: (s) => setState(() => _showMap = s.first),
            ),
          ),
          Expanded(
            child: _showMap
                ? PlacesMap(
                    q: filter.q,
                    provinceId: filter.provinceId,
                    categoryId: filter.categoryId,
                    center: filter.nearMe ? (lat: filter.lat!, lng: filter.lng!) : null,
                  )
                : _PlaceList(state: state, scroll: _scroll),
          ),
        ],
      ),
    );
  }
}

class _FilterChip extends StatelessWidget {
  const _FilterChip({required this.label, required this.active, this.onTap, this.icon, this.loading = false});
  final String label;
  final bool active;
  final VoidCallback? onTap;
  final IconData? icon;
  final bool loading;

  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.symmetric(horizontal: 4),
        child: FilterChip(
          selected: active,
          showCheckmark: false,
          avatar: loading
              ? const SizedBox(width: 16, height: 16, child: CircularProgressIndicator(strokeWidth: 2))
              : icon == null
                  ? null
                  : Icon(icon, size: 18),
          label: Row(mainAxisSize: MainAxisSize.min, children: [
            Text(label),
            const Icon(Icons.arrow_drop_down, size: 18),
          ]),
          onSelected: onTap == null ? null : (_) => onTap!(),
        ),
      );
}

class _PlaceList extends ConsumerWidget {
  const _PlaceList({required this.state, required this.scroll});
  final ExploreState state;
  final ScrollController scroll;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final controller = ref.read(exploreControllerProvider.notifier);
    if (state.items.isEmpty) {
      if (state.loading) return const SkeletonList(itemCount: 4);
      return state.error != null
          ? EmptyState(
              icon: Icons.cloud_off_outlined,
              title: S.errorTitle,
              message: state.error,
              actionLabel: S.retry,
              onAction: controller.refresh,
            )
          : const EmptyState(icon: Icons.travel_explore, title: S.noPlaces, message: S.noPlacesHint);
    }
    return RefreshIndicator(
      onRefresh: controller.refresh,
      child: ListView.builder(
        controller: scroll,
        padding: const EdgeInsets.only(bottom: 96),
        itemCount: state.items.length + 1,
        itemBuilder: (context, i) {
          if (i == state.items.length) {
            if (state.error != null) {
              return TextButton(onPressed: controller.loadMore, child: const Text(S.retry));
            }
            return state.hasMore
                ? const SkeletonList(itemCount: 1, shrinkWrap: true)
                : Padding(
                    padding: const EdgeInsets.all(16),
                    child: Text(S.osmCredit, textAlign: TextAlign.center,
                        style: Theme.of(context).textTheme.labelSmall?.copyWith(color: Colors.grey)),
                  );
          }
          final p = state.items[i];
          return PlaceCard(place: p, onTap: () => context.push('/places/${p.id}'));
        },
      ),
    );
  }
}
