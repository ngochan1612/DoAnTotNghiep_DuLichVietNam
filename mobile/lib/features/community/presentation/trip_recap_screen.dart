import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:latlong2/latlong.dart';
import 'package:material_ui/material_ui.dart';
import 'package:share_plus/share_plus.dart';

import '../../../core/l10n/strings_vi.dart';
import '../../../core/map/osm_map.dart';
import '../../../core/media/media_url.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/utils/format.dart';
import '../data/community_repository.dart';
import '../domain/community_models.dart';
import '../../../core/widgets/state_views.dart';

String _when(DateTime d) => '${formatDay(d)} ${d.hour.toString().padLeft(2, '0')}:${d.minute.toString().padLeft(2, '0')}';

String _km(double km) => km.toStringAsFixed(1).replaceAll('.', ',');

String recapDates(TripRecap r) => r.startDate == r.endDate ? formatDay(r.startDate) : '${formatDay(r.startDate)} – ${formatDay(r.endDate)}';

/// Nội dung chia sẻ: chỉ số liệu tổng hợp và tên tỉnh, không có tọa độ hay tên từng nơi đã check-in.
String recapShareText(TripRecap r) => S.recapShareText(
      title: r.title,
      dates: recapDates(r),
      visited: r.visitedPlannedStops,
      planned: r.plannedStops,
      extra: r.extraPlaces,
      km: _km(r.distanceKm),
      provinces: r.provinces.join(', '),
    );

/// Tóm tắt chuyến đi (chốt 06/12/2026): từ lịch trình + check-in và bài viết của chính người xem trong những ngày đi.
class TripRecapScreen extends ConsumerWidget {
  const TripRecapScreen({super.key, required this.itineraryId});
  final String itineraryId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final data = ref.watch(tripRecapProvider(itineraryId));
    return Scaffold(
      appBar: AppBar(
        title: const Text(S.tripRecap),
        actions: [
          if (data.value case final r? when r.checkIns.isNotEmpty)
            IconButton(
              key: const Key('share_recap'),
              tooltip: S.share,
              icon: const Icon(Icons.share_outlined),
              onPressed: () => SharePlus.instance.share(ShareParams(text: recapShareText(r), subject: r.title)),
            ),
        ],
      ),
      body: data.when(
        loading: () => const SkeletonList(),
        error: (e, _) => ErrorState(error: e, onRetry: () => ref.invalidate(tripRecapProvider(itineraryId))),
        data: (r) => RefreshIndicator(
          onRefresh: () => ref.refresh(tripRecapProvider(itineraryId).future),
          child: _RecapBody(recap: r),
        ),
      ),
    );
  }
}

class _RecapBody extends StatelessWidget {
  const _RecapBody({required this.recap});
  final TripRecap recap;

  @override
  Widget build(BuildContext context) {
    final r = recap;
    final theme = Theme.of(context);
    return ListView(padding: const EdgeInsets.fromLTRB(16, 8, 16, 24), children: [
      Text(r.title, style: theme.textTheme.titleLarge?.copyWith(fontWeight: FontWeight.w700)),
      Text('${recapDates(r)} · ${S.recapStatus(r.status)}', key: const Key('recap_status'), style: theme.textTheme.bodyMedium),
      Text(S.recapNote, style: theme.textTheme.labelSmall?.copyWith(color: Colors.grey.shade700)),
      const SizedBox(height: 12),
      if (r.checkIns.isEmpty)
        const Padding(padding: EdgeInsets.symmetric(vertical: 24), child: Text(S.recapEmpty, key: Key('recap_empty')))
      else ...[
        Wrap(spacing: 8, runSpacing: 8, children: [
          _Stat(icon: Icons.flag_outlined, value: S.recapVisited(r.visitedPlannedStops, r.plannedStops), key: const Key('recap_visited')),
          if (r.extraPlaces > 0) _Stat(icon: Icons.add_location_alt_outlined, value: S.recapExtra(r.extraPlaces)),
          _Stat(icon: Icons.route_outlined, value: S.recapDistance(_km(r.distanceKm)), note: S.recapDistanceNote),
          _Stat(icon: Icons.calendar_month_outlined, value: S.recapDays(r.activeDays)),
          if (r.postCount > 0) _Stat(icon: Icons.article_outlined, value: S.recapPosts(r.postCount)),
        ]),
        if (r.provinces.isNotEmpty) ...[
          const SizedBox(height: 12),
          Text(S.recapProvinces, style: theme.textTheme.titleSmall),
          Wrap(spacing: 6, children: [for (final p in r.provinces) Chip(label: Text(p), visualDensity: VisualDensity.compact)]),
        ],
        const SizedBox(height: 12),
        SizedBox(
          height: 220,
          child: ClipRRect(
            borderRadius: BorderRadius.circular(12),
            child: PinsMap(pins: [
              for (final c in r.checkIns)
                MapPin(
                  id: '${c.placeId}_${c.checkedInAt.millisecondsSinceEpoch}',
                  point: LatLng(c.latitude, c.longitude),
                  title: c.name,
                  subtitle: c.planned ? S.recapPlanned : S.recapUnplanned,
                  onOpen: () => context.push('/places/${c.placeId}'),
                ),
            ]),
          ),
        ),
        const SizedBox(height: 12),
        Text(S.recapCheckIns, style: theme.textTheme.titleSmall),
        for (final c in r.checkIns)
          ListTile(
            contentPadding: EdgeInsets.zero,
            leading: Icon(c.planned ? Icons.check_circle : Icons.add_circle_outline,
                color: c.planned ? TourVColors.primary : TourVColors.warning),
            title: Text(c.name),
            subtitle: Text('${_when(c.checkedInAt.toLocal())} · ${c.planned ? S.recapPlanned : S.recapUnplanned}'),
            onTap: () => context.push('/places/${c.placeId}'),
          ),
      ],
      if (r.photos.isNotEmpty) ...[
        const SizedBox(height: 12),
        Text(S.recapPhotos, style: theme.textTheme.titleSmall),
        const SizedBox(height: 6),
        GridView.count(
          crossAxisCount: 3,
          mainAxisSpacing: 4,
          crossAxisSpacing: 4,
          shrinkWrap: true,
          physics: const NeverScrollableScrollPhysics(),
          children: [
            for (final p in r.photos)
              InkWell(
                onTap: () => context.push('/posts/${p.postId}'),
                child: ClipRRect(
                  borderRadius: BorderRadius.circular(8),
                  child: Image.network(mediaUrl(p.url), fit: BoxFit.cover, errorBuilder: (_, _, _) => const Icon(Icons.image_not_supported)),
                ),
              ),
          ],
        ),
      ],
    ]);
  }
}

class _Stat extends StatelessWidget {
  const _Stat({super.key, required this.icon, required this.value, this.note});
  final IconData icon;
  final String value;
  final String? note;

  @override
  Widget build(BuildContext context) => Container(
        padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
        decoration: BoxDecoration(color: TourVColors.field, borderRadius: BorderRadius.circular(12)),
        child: Row(mainAxisSize: MainAxisSize.min, children: [
          Icon(icon, size: 20, color: TourVColors.darkAccent),
          const SizedBox(width: 8),
          Column(crossAxisAlignment: CrossAxisAlignment.start, mainAxisSize: MainAxisSize.min, children: [
            Text(value, style: const TextStyle(fontWeight: FontWeight.w700)),
            if (note != null) Text(note!, style: Theme.of(context).textTheme.labelSmall),
          ]),
        ]),
      );
}
