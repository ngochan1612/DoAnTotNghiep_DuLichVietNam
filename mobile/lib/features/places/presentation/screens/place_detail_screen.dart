import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../../../core/api/api_exception.dart';
import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/theme/app_theme.dart';
import '../../../auth/presentation/widgets/require_login.dart';
import '../../data/places_repository.dart';
import '../../domain/place_models.dart';
import '../providers/places_providers.dart';
import '../widgets/insight_widgets.dart';
import '../widgets/place_widgets.dart';
import '../../../seasons/presentation/season_screens.dart' show PlaceSeasonsSection;
import '../widgets/review_widgets.dart';
import '../../../journal/presentation/screens/place_actions.dart';
import '../../../social/presentation/providers/social_providers.dart';
import '../../../social/presentation/widgets/social_widgets.dart';
import '../../../../core/widgets/state_views.dart';

/// DD03: ảnh, giờ mở cửa, đánh giá, bài viết, thời tiết, số hỗ trợ của tỉnh; TI thời điểm lý tưởng; PR bảng giá cộng đồng.
class PlaceDetailScreen extends ConsumerWidget {
  const PlaceDetailScreen({super.key, required this.placeId});
  final String placeId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final detail = ref.watch(placeDetailProvider(placeId));
    return Scaffold(
      body: detail.when(
        loading: () => const SkeletonList(),
        error: (e, _) => _ErrorView(
          message: e is ApiException ? e.message : S.unknownError,
          onRetry: () => ref.invalidate(placeDetailProvider(placeId)),
        ),
        data: (place) => _DetailBody(place: place),
      ),
    );
  }
}

class _ErrorView extends StatelessWidget {
  const _ErrorView({required this.message, required this.onRetry});
  final String message;
  final VoidCallback onRetry;

  @override
  Widget build(BuildContext context) => SafeArea(
        child: Column(children: [
          Align(alignment: Alignment.centerLeft, child: BackButton(onPressed: () => context.pop())),
          Expanded(
            child: Center(
              child: Column(mainAxisSize: MainAxisSize.min, children: [
                Text(message, textAlign: TextAlign.center),
                const SizedBox(height: 12),
                OutlinedButton(onPressed: onRetry, child: const Text(S.retry)),
              ]),
            ),
          ),
        ]),
      );
}

class _DetailBody extends ConsumerWidget {
  const _DetailBody({required this.place});
  final PlaceDetail place;

  Future<void> _openReviewEditor(BuildContext context, WidgetRef ref) async {
    if (!await ensureSignedIn(context, ref) || !context.mounted) return;
    final changed = await showReviewEditor(context, placeId: place.id, placeName: place.name, existing: place.myReview);
    if (changed && context.mounted) {
      ref.invalidate(placeDetailProvider(place.id));
      ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text(S.reviewSaved)));
    }
  }

  Future<void> _directions(BuildContext context) async {
    final uri = Uri.parse('https://www.google.com/maps/dir/?api=1&destination=${place.latitude},${place.longitude}');
    if (!await launchUrl(uri, mode: LaunchMode.externalApplication) && context.mounted) {
      ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text(S.cannotOpenMaps)));
    }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final theme = Theme.of(context);
    final credits = place.images.map((i) => i.attribution).whereType<String>().toSet().join(', ');
    // Chưa có ảnh chính thức: dùng ảnh bìa (ảnh từ bài viết công khai hoặc ảnh minh họa), luôn có nhãn và ghi nguồn.
    final cover = place.images.isEmpty ? place.cover : null;
    return CustomScrollView(
      slivers: [
        SliverAppBar(
          pinned: true,
          expandedHeight: 260,
          backgroundColor: Colors.white,
          actions: [
            PopupMenuButton<String>(
              key: const Key('place_menu'),
              onSelected: (_) async {
                if (!await ensureSignedIn(context, ref) || !context.mounted) return;
                final sent = await showModalBottomSheet<bool>(
                  context: context,
                  isScrollControlled: true,
                  showDragHandle: true,
                  builder: (_) => PlaceInfoReportSheet(placeId: place.id),
                );
                if (sent == true && context.mounted) {
                  ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text(S.placeInfoSent)));
                }
              },
              itemBuilder: (_) => const [PopupMenuItem(value: 'info', child: Text(S.reportPlaceInfo))],
            ),
          ],
          flexibleSpace: FlexibleSpaceBar(
            background: place.images.isEmpty
                ? PlaceImageView(
                    url: cover?.url,
                    kind: cover?.kind ?? CoverKind.none,
                    iconSize: 64,
                    categoryId: place.categoryId,
                    categoryName: place.categoryName,
                    showNoPhotoText: true)
                : PageView(children: [for (final img in place.images) PlaceImageView(url: img.url)]),
          ),
        ),
        SliverToBoxAdapter(
          child: Padding(
            padding: const EdgeInsets.fromLTRB(16, 16, 16, 32),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(place.name, style: theme.textTheme.headlineSmall?.copyWith(fontWeight: FontWeight.w700)),
                const SizedBox(height: 8),
                Wrap(spacing: 6, runSpacing: 6, children: [
                  _Pill(icon: Icons.category_outlined, text: place.categoryName),
                  if (place.provinceName != null) _Pill(icon: Icons.location_city_outlined, text: place.provinceName!),
                  if (place.isOutdoor) const _Pill(icon: Icons.park_outlined, text: S.outdoor),
                  for (final t in place.tags) _Pill(text: t.name),
                ]),
                const SizedBox(height: 12),
                Row(children: [
                  RatingStars(value: place.rating, size: 18),
                  const SizedBox(width: 6),
                  Text(place.rating.toStringAsFixed(1), style: theme.textTheme.titleMedium),
                  const SizedBox(width: 6),
                  Text('· ${S.ratingCount(place.ratingCount)}', style: theme.textTheme.bodySmall),
                ]),
                if (place.openingHours?.isOpenNow != null) ...[
                  const SizedBox(height: 8),
                  _OpenBadge(open: place.openingHours!.isOpenNow!),
                ],
                const SizedBox(height: 16),
                if (place.address != null)
                  ListTile(
                    contentPadding: EdgeInsets.zero,
                    leading: const Icon(Icons.place_outlined, color: TourVColors.primary),
                    title: Text(place.address!),
                  ),
                PlaceJournalActions(place: place),
                const SizedBox(height: 8),
                OutlinedButton.icon(
                  onPressed: () => _directions(context),
                  icon: const Icon(Icons.directions_outlined),
                  label: const Text(S.directions),
                ),
                if (place.description != null) ...[
                  const SizedBox(height: 20),
                  Text(S.about, style: theme.textTheme.titleMedium),
                  const SizedBox(height: 6),
                  _ExpandableText(place.description!),
                ],
                if (place.openingHours != null) ...[
                  const SizedBox(height: 20),
                  Text(S.openingHours, style: theme.textTheme.titleMedium),
                  const SizedBox(height: 6),
                  _OpeningHoursView(hours: place.openingHours!),
                ],
                const SizedBox(height: 20),
                _WeatherSection(placeId: place.id),
                const SizedBox(height: 12),
                PlaceSeasonsSection(placeId: place.id),
                const SizedBox(height: 20),
                IdealTimeSection(placeId: place.id),
                const SizedBox(height: 20),
                PriceBoardSection(place: place),
                const SizedBox(height: 20),
                ProvinceSupportSection(provinceId: place.provinceId, provinceName: place.provinceName),
                const SizedBox(height: 20),
                Row(children: [
                  Expanded(child: Text(S.reviews, style: theme.textTheme.titleMedium)),
                  if (place.ratingCount > 0)
                    TextButton(
                      onPressed: () => context.push('/places/${place.id}/reviews', extra: place.name),
                      child: const Text(S.seeAll),
                    ),
                ]),
                const SizedBox(height: 8),
                RatingSummary(rating: place.rating, count: place.ratingCount, distribution: place.ratingDistribution),
                const SizedBox(height: 4),
                Text(S.ratingExplain, style: theme.textTheme.labelSmall?.copyWith(color: Colors.grey)),
                const SizedBox(height: 12),
                if (place.myReview == null)
                  FilledButton.icon(
                    key: const Key('write_review'),
                    onPressed: () => _openReviewEditor(context, ref),
                    icon: const Icon(Icons.rate_review_outlined),
                    label: const Text(S.writeReview),
                  ),
                if (place.myReview != null)
                  ReviewTile(review: place.myReview!, onEdit: () => _openReviewEditor(context, ref)),
                if (place.latestReviews.isEmpty && place.myReview == null)
                  Padding(
                    padding: const EdgeInsets.symmetric(vertical: 12),
                    child: Text(S.noReviews, style: theme.textTheme.bodyMedium?.copyWith(color: Colors.grey.shade700)),
                  ),
                for (final r in place.latestReviews.where((r) => !r.isMine)) ReviewTile(review: r),
                const SizedBox(height: 20),
                _PlacePosts(place: place),
                if (credits.isNotEmpty) ...[
                  const SizedBox(height: 16),
                  Text('${S.imageCredit}$credits', style: theme.textTheme.labelSmall?.copyWith(color: Colors.grey)),
                ],
                if (cover != null && cover.kind != CoverKind.official) ...[
                  const SizedBox(height: 16),
                  Text(
                    cover.kind == CoverKind.illustration ? S.illustrationCredit(cover.attribution ?? '') : S.postCoverCredit,
                    key: const Key('cover_credit'),
                    style: theme.textTheme.labelSmall?.copyWith(color: Colors.grey),
                  ),
                ],
              ],
            ),
          ),
        ),
      ],
    );
  }
}

class _Pill extends StatelessWidget {
  const _Pill({this.icon, required this.text});
  final IconData? icon;
  final String text;

  @override
  Widget build(BuildContext context) => Container(
        padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 5),
        decoration: BoxDecoration(color: TourVColors.field, borderRadius: BorderRadius.circular(20)),
        child: Row(mainAxisSize: MainAxisSize.min, children: [
          if (icon != null) ...[Icon(icon, size: 14, color: TourVColors.darkAccent), const SizedBox(width: 4)],
          Text(text, style: const TextStyle(fontSize: 12, color: TourVColors.darkAccent)),
        ]),
      );
}

class _OpenBadge extends StatelessWidget {
  const _OpenBadge({required this.open});
  final bool open;

  @override
  Widget build(BuildContext context) {
    final color = open ? TourVColors.primary : TourVColors.danger;
    return Row(children: [
      Icon(Icons.schedule, size: 16, color: color),
      const SizedBox(width: 4),
      Text(open ? S.openNow : S.closedNow, style: TextStyle(color: color, fontWeight: FontWeight.w600)),
    ]);
  }
}

class _OpeningHoursView extends StatelessWidget {
  const _OpeningHoursView({required this.hours});
  final OpeningHours hours;

  String _ranges(List<String> ranges) {
    if (ranges.isEmpty) return S.closed;
    return ranges.map((r) => r == '00:00-00:00' ? S.allDay : r.replaceAll('-', ' – ')).join(', ');
  }

  @override
  Widget build(BuildContext context) {
    if (hours.alwaysOpen) return const Text(S.alwaysOpen);
    if (hours.days.isEmpty) return Text(hours.text ?? '');
    return Column(
      children: [
        for (final d in hours.days)
          Padding(
            padding: const EdgeInsets.symmetric(vertical: 2),
            child: Row(children: [
              SizedBox(
                width: 96,
                child: Text(S.weekdays[d.dayOfWeek - 1],
                    style: TextStyle(fontWeight: d.isToday ? FontWeight.w700 : FontWeight.normal)),
              ),
              Expanded(
                child: Text(_ranges(d.ranges),
                    style: TextStyle(
                      fontWeight: d.isToday ? FontWeight.w700 : FontWeight.normal,
                      color: d.ranges.isEmpty ? Colors.grey : null,
                    )),
              ),
            ]),
          ),
      ],
    );
  }
}

class _ExpandableText extends StatefulWidget {
  const _ExpandableText(this.text);
  final String text;

  @override
  State<_ExpandableText> createState() => _ExpandableTextState();
}

class _ExpandableTextState extends State<_ExpandableText> {
  bool _expanded = false;

  @override
  Widget build(BuildContext context) => GestureDetector(
        onTap: () => setState(() => _expanded = !_expanded),
        child: AnimatedSize(
          duration: const Duration(milliseconds: 200),
          alignment: Alignment.topCenter,
          child: Text(widget.text, maxLines: _expanded ? null : 5, overflow: _expanded ? null : TextOverflow.fade),
        ),
      );
}

class _WeatherSection extends ConsumerWidget {
  const _WeatherSection({required this.placeId});
  final String placeId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final weather = ref.watch(placeWeatherProvider(placeId));
    final theme = Theme.of(context);
    // Không lấy được thời tiết (chưa cấu hình khóa OpenWeather, mất mạng...): vẫn hiện mục, kèm thông báo.
    Widget unavailable() => Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(S.weather, style: theme.textTheme.titleMedium),
            const SizedBox(height: 4),
            Text(S.weatherUnavailable, style: theme.textTheme.bodySmall),
          ],
        );
    return weather.when(
      loading: () => const SizedBox.shrink(),
      error: (_, _) => unavailable(),
      data: (w) {
        if (w == null || w.days.isEmpty) return unavailable();
        return Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(S.weather, style: theme.textTheme.titleMedium),
            const SizedBox(height: 8),
            WeatherDaysRow(days: w.days),
          ],
        );
      },
    );
  }
}

/// DD03: dự báo từng ngày (gói miễn phí OpenWeather, 5 ngày): nhiệt độ, khả năng mưa, lượng mưa, độ ẩm.
class WeatherDaysRow extends StatelessWidget {
  const WeatherDaysRow({super.key, required this.days});
  final List<WeatherDay> days;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return SizedBox(
      height: 164,
      child: ListView.separated(
        scrollDirection: Axis.horizontal,
        itemCount: days.length,
        separatorBuilder: (_, _) => const SizedBox(width: 8),
        itemBuilder: (context, i) {
          final d = days[i];
          final label = i == 0 ? S.today : S.weekdays[d.date.weekday - 1];
          return Container(
            width: 92,
            padding: const EdgeInsets.all(8),
            decoration: BoxDecoration(color: TourVColors.field, borderRadius: BorderRadius.circular(12)),
            // Thẻ có kích thước cố định: nội dung thu nhỏ cho vừa (không xuống dòng, không tràn) khi chữ to.
            child: FittedBox(
              fit: BoxFit.scaleDown,
              alignment: Alignment.topCenter,
              child: Column(mainAxisSize: MainAxisSize.min, children: [
                Text(label, style: theme.textTheme.labelMedium),
                Image.network(d.iconUrl, width: 40, height: 40, errorBuilder: (_, _, _) => const Icon(Icons.cloud_outlined)),
                Text('${d.max.round()}° / ${d.min.round()}°', style: theme.textTheme.labelLarge),
                Text(S.rainChance(d.rainChance), style: theme.textTheme.labelSmall),
                Text(S.rainAmount(d.rainMm), style: theme.textTheme.labelSmall),
                Text(S.humidity(d.humidity), style: theme.textTheme.labelSmall),
              ]),
            ),
          );
        },
      ),
    );
  }
}

/// DD03: bài viết gắn địa điểm này (3 bài mới nhất) và nút viết bài về địa điểm.
class _PlacePosts extends ConsumerWidget {
  const _PlacePosts({required this.place});
  final PlaceDetail place;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final source = (kind: 'place', id: place.id);
    final state = ref.watch(postListProvider(source));
    final theme = Theme.of(context);
    return Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
      Row(children: [
        Expanded(child: Text(S.postsAtPlace, style: theme.textTheme.titleMedium)),
        IconButton(
          tooltip: S.newPost,
          icon: const Icon(Icons.edit_outlined),
          onPressed: () async {
            if (!await ensureSignedIn(context, ref) || !context.mounted) return;
            context.push('/compose', extra: PlaceSummary(
              id: place.id, name: place.name, categoryId: 0, categoryName: place.categoryName, provinceName: place.provinceName,
              latitude: place.latitude, longitude: place.longitude, rating: place.rating, ratingCount: place.ratingCount));
          },
        ),
      ]),
      if (state.items.isEmpty && !state.loading)
        Text(S.noPosts, style: theme.textTheme.bodyMedium?.copyWith(color: Colors.grey.shade700)),
      for (final p in state.items.take(3))
        PostCard(key: ValueKey(p.id), post: p, onChanged: ref.read(postListProvider(source).notifier).updatePost),
    ]);
  }
}

/// DD06: chọn mục bị sai và mô tả; quản trị viên kiểm tra rồi sửa địa điểm.
class PlaceInfoReportSheet extends ConsumerStatefulWidget {
  const PlaceInfoReportSheet({super.key, required this.placeId});
  final String placeId;
  @override
  ConsumerState<PlaceInfoReportSheet> createState() => _PlaceInfoReportSheetState();
}

class _PlaceInfoReportSheetState extends ConsumerState<PlaceInfoReportSheet> {
  static const _fields = ['name', 'address', 'location', 'openingHours', 'category', 'closed'];
  String _field = 'openingHours';
  final _details = TextEditingController();
  bool _busy = false;

  @override
  void dispose() {
    _details.dispose();
    super.dispose();
  }

  Future<void> _send() async {
    setState(() => _busy = true);
    try {
      await ref.read(placesRepositoryProvider).reportInfo(widget.placeId,
          field: _field, details: _details.text.trim().isEmpty ? null : _details.text.trim());
      if (mounted) Navigator.pop(context, true);
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.fieldError('details') ?? e.message)));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => SafeArea(
        child: Padding(
          padding: EdgeInsets.fromLTRB(16, 0, 16, 16 + MediaQuery.viewInsetsOf(context).bottom),
          child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            Text(S.reportPlaceInfoTitle, style: Theme.of(context).textTheme.titleLarge),
            const SizedBox(height: 8),
            Wrap(spacing: 6, runSpacing: 6, children: [
              for (var i = 0; i < _fields.length; i++)
                ChoiceChip(label: Text(S.placeInfoFields[i]), selected: _field == _fields[i], onSelected: (_) => setState(() => _field = _fields[i])),
              ChoiceChip(label: const Text(S.placeInfoOther), selected: _field == 'other', onSelected: (_) => setState(() => _field = 'other')),
            ]),
            TextField(controller: _details, maxLength: 1000, maxLines: 3, decoration: const InputDecoration(labelText: S.placeInfoDetails)),
            Align(
              alignment: Alignment.centerRight,
              child: FilledButton(
                key: const Key('send_place_info'),
                style: TourVTheme.compactFilled,
                onPressed: _busy ? null : _send,
                child: const Text(S.send),
              ),
            ),
          ]),
        ),
      );
}
