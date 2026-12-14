import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:latlong2/latlong.dart';
import 'package:material_ui/material_ui.dart';

import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/map/osm_map.dart';
import '../../../../core/theme/app_theme.dart';
import '../../../safety/presentation/safety_providers.dart';
import '../../data/places_repository.dart';
import '../../domain/insight_models.dart';
import '../widgets/province_filter.dart';
import '../../../../core/widgets/state_views.dart';

final priceHotspotsProvider = FutureProvider.autoDispose.family<PriceHotspots, int?>(
  (ref, provinceId) => ref.watch(placesRepositoryProvider).hotspots(provinceId: provinceId),
);

/// Bản đồ điểm hay bị báo giá cao (chốt 06/12/2026): từ báo giá cộng đồng đã duyệt, không dùng AI, chỉ để tham khảo.
class PriceHotspotsScreen extends ConsumerStatefulWidget {
  const PriceHotspotsScreen({super.key, this.provinceId});
  final int? provinceId;

  @override
  ConsumerState<PriceHotspotsScreen> createState() => _PriceHotspotsScreenState();
}

class _PriceHotspotsScreenState extends ConsumerState<PriceHotspotsScreen> {
  late int? _provinceId = widget.provinceId;

  @override
  Widget build(BuildContext context) {
    final data = ref.watch(priceHotspotsProvider(_provinceId));
    final theme = Theme.of(context);
    return Scaffold(
      appBar: AppBar(title: const Text(S.priceHotspots)),
      body: Column(children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(16, 8, 16, 8),
          child: ProvinceFilter(value: _provinceId, onChanged: (v) => setState(() => _provinceId = v)),
        ),
        Expanded(
          child: data.when(
            loading: () => const SkeletonList(),
            error: (e, _) => ErrorState(error: e, onRetry: () => ref.invalidate(priceHotspotsProvider(_provinceId))),
            data: (h) => ListView(padding: const EdgeInsets.only(bottom: 24), children: [
              Padding(
                padding: const EdgeInsets.symmetric(horizontal: 16),
                child: Text(S.priceHotspotsIntro(h.windowMonths, h.minUnusual, (h.minRate * 100).round()),
                    style: theme.textTheme.bodySmall?.copyWith(color: Colors.grey.shade700)),
              ),
              const SizedBox(height: 8),
              SizedBox(
                height: 280,
                child: PinsMap(
                  key: ValueKey('hotspots_${_provinceId}_${h.places.length}'),
                  color: TourVColors.danger,
                  pins: [
                    for (final p in h.places)
                      MapPin(
                        id: p.placeId,
                        point: LatLng(p.latitude, p.longitude),
                        title: p.name,
                        subtitle: S.hotspotLine(p.unusual, p.reports),
                        onOpen: () => context.push('/places/${p.placeId}'),
                      ),
                  ],
                ),
              ),
              if (h.places.isEmpty)
                const Padding(padding: EdgeInsets.all(16), child: Text(S.noHotspots, key: Key('no_hotspots')))
              else
                for (final p in h.places) _HotspotTile(spot: p),
            ]),
          ),
        ),
      ]),
    );
  }
}

class _HotspotTile extends StatelessWidget {
  const _HotspotTile({required this.spot});
  final PriceHotspot spot;

  @override
  Widget build(BuildContext context) => ListTile(
        key: Key('hotspot_${spot.placeId}'),
        leading: const Icon(Icons.local_fire_department, color: TourVColors.danger),
        title: Text(spot.name),
        subtitle: Text([
          S.hotspotLine(spot.unusual, spot.reports),
          spot.itemTypes.map(S.priceItemType).join(', '),
          ?spot.provinceName,
        ].where((s) => s.isNotEmpty).join(' · ')),
        onTap: () => context.push('/places/${spot.placeId}'),
        trailing: spot.tourismHotline == null
            ? const Icon(Icons.chevron_right)
            : IconButton(
                tooltip: S.callHotline(spot.tourismHotline!.number),
                icon: const Icon(Icons.call_outlined),
                onPressed: () => dial(spot.tourismHotline!.number),
              ),
      );
}
