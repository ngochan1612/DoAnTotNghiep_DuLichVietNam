import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../../core/api/api_exception.dart';
import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/media/media_url.dart';
import '../../../../core/theme/app_theme.dart';
import '../../../../core/utils/format.dart';
import '../../../places/presentation/widgets/place_widgets.dart';
import '../../data/trips_repository.dart';
import '../../../../core/widgets/state_views.dart';

/// Mức giá phòng tối đa để lọc (null = mọi giá).
const lodgingPriceLimits = <int?>[null, 500000, 1000000, 2000000];

final itineraryLodgingProvider = FutureProvider.autoDispose.family<ItineraryLodging, ({String id, int? maxPrice})>(
    (ref, arg) => ref.watch(tripsRepositoryProvider).lodging(arg.id, maxPrice: arg.maxPrice));

/// LT01: gợi ý chỗ ở gần các điểm của từng ngày trong lịch trình, xếp từ dữ liệu cộng đồng (không dùng AI).
class ItineraryLodgingScreen extends ConsumerStatefulWidget {
  const ItineraryLodgingScreen({super.key, required this.id});
  final String id;

  @override
  ConsumerState<ItineraryLodgingScreen> createState() => _ItineraryLodgingScreenState();
}

class _ItineraryLodgingScreenState extends ConsumerState<ItineraryLodgingScreen> {
  int? _maxPrice;

  @override
  Widget build(BuildContext context) {
    final arg = (id: widget.id, maxPrice: _maxPrice);
    final data = ref.watch(itineraryLodgingProvider(arg));
    final theme = Theme.of(context);
    return Scaffold(
      appBar: AppBar(title: const Text(S.lodgingSuggestions)),
      body: RefreshIndicator(
        onRefresh: () => ref.refresh(itineraryLodgingProvider(arg).future),
        child: ListView(
          padding: const EdgeInsets.only(bottom: 24),
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(16, 12, 16, 4),
              child: Text(S.lodgingIntro, style: theme.textTheme.bodySmall?.copyWith(color: Colors.grey.shade700)),
            ),
            SingleChildScrollView(
              scrollDirection: Axis.horizontal,
              padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 4),
              child: Row(children: [
                for (final limit in lodgingPriceLimits)
                  Padding(
                    padding: const EdgeInsets.only(right: 8),
                    child: ChoiceChip(
                      key: Key('lodging_price_${limit ?? 'any'}'),
                      label: Text(limit == null ? S.lodgingAnyPrice : S.lodgingUpTo(formatVnd(limit))),
                      selected: _maxPrice == limit,
                      onSelected: (_) => setState(() => _maxPrice = limit),
                    ),
                  ),
              ]),
            ),
            ...data.when(
              loading: () => const [SkeletonList(itemCount: 3, shrinkWrap: true)],
              error: (e, _) => [
                Padding(
                  padding: const EdgeInsets.all(32),
                  child: Center(
                    child: Column(mainAxisSize: MainAxisSize.min, children: [
                      Text(e is ApiException ? e.message : S.unknownError, textAlign: TextAlign.center),
                      const SizedBox(height: 12),
                      FilledButton(
                        onPressed: () => ref.invalidate(itineraryLodgingProvider((id: widget.id, maxPrice: _maxPrice))),
                        child: const Text(S.retry),
                      ),
                    ]),
                  ),
                ),
              ],
              data: (lodging) => [
                for (final day in lodging.days) ...[
                  Padding(
                    padding: const EdgeInsets.fromLTRB(16, 16, 16, 4),
                    child: Text(S.lodgingDay(day.dayNumber, formatDay(day.date)),
                        style: theme.textTheme.titleMedium?.copyWith(fontWeight: FontWeight.w600)),
                  ),
                  if (day.places.isEmpty)
                    Padding(
                      padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
                      child: Text(day.hasStops ? S.lodgingNoneNearby : S.lodgingDayNoStops,
                          style: theme.textTheme.bodyMedium?.copyWith(color: Colors.grey.shade600)),
                    )
                  else
                    for (final place in day.places)
                      LodgingCard(place: place, onTap: () => context.push('/places/${place.placeId}')),
                ],
              ],
            ),
          ],
        ),
      ),
    );
  }
}

/// Một nơi lưu trú: đánh giá, khoảng cách tới các điểm trong ngày, giá phòng cộng đồng, số bài viết.
class LodgingCard extends StatelessWidget {
  const LodgingCard({super.key, required this.place, required this.onTap});
  final LodgingSuggestion place;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final muted = theme.textTheme.labelMedium?.copyWith(color: Colors.grey.shade700);
    return Card(
      margin: const EdgeInsets.symmetric(horizontal: 16, vertical: 6),
      clipBehavior: Clip.antiAlias,
      elevation: 0,
      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(16), side: BorderSide(color: Colors.grey.shade200)),
      child: InkWell(
        onTap: onTap,
        child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
          SizedBox(
            width: 96,
            height: 118,
            child: PlaceImageView(url: mediaUrlOrNull(place.thumbnailUrl), categoryName: S.lodgingCategoryName, kind: place.thumbnailKind),
          ),
          Expanded(
            child: Padding(
              padding: const EdgeInsets.fromLTRB(12, 10, 12, 10),
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Text(place.name, maxLines: 2, overflow: TextOverflow.ellipsis,
                    style: theme.textTheme.titleMedium?.copyWith(fontWeight: FontWeight.w600)),
                if (place.address != null)
                  Text(place.address!, maxLines: 1, overflow: TextOverflow.ellipsis, style: theme.textTheme.bodySmall?.copyWith(color: Colors.grey.shade700)),
                const SizedBox(height: 4),
                Row(children: [
                  if (place.rating != null) ...[
                    RatingStars(value: place.rating!, size: 14),
                    const SizedBox(width: 4),
                    Text(place.rating!.toStringAsFixed(1), style: theme.textTheme.labelMedium),
                    const SizedBox(width: 4),
                  ],
                  Flexible(
                    child: Text(place.rating == null ? S.ratingCount(0) : '(${S.ratingCount(place.ratingCount)})',
                        maxLines: 1, overflow: TextOverflow.ellipsis, style: theme.textTheme.labelSmall?.copyWith(color: Colors.grey.shade600)),
                  ),
                ]),
                const SizedBox(height: 4),
                Row(children: [
                  const Icon(Icons.near_me_outlined, size: 14, color: TourVColors.primary),
                  const SizedBox(width: 4),
                  Flexible(
                    child: Text(S.lodgingFromCentre(S.distance(place.distanceKm)),
                        maxLines: 1, overflow: TextOverflow.ellipsis, style: theme.textTheme.labelMedium?.copyWith(color: TourVColors.primary)),
                  ),
                ]),
                const SizedBox(height: 2),
                Row(children: [
                  Icon(Icons.bed_outlined, size: 14, color: Colors.grey.shade700),
                  const SizedBox(width: 4),
                  Flexible(
                    child: Text(
                        place.roomPrice != null
                            ? S.lodgingRoomPrice(formatVnd(place.roomPrice!))
                            : place.roomPriceEstimate != null
                                ? S.lodgingRoomEstimate(formatVnd(place.roomPriceEstimate!), place.roomPriceEstimateNearby)
                                : _hasDefaultPrice(place)
                                    ? S.lodgingDefaultPrice(formatVnd(place.defaultPriceMin!), formatVnd(place.defaultPriceMax!))
                                    : S.lodgingNoPrice,
                        key: Key('lodging_room_price_${place.placeId}'),
                        maxLines: 1, overflow: TextOverflow.ellipsis, style: muted),
                  ),
                  if (place.postCount > 0) ...[
                    const SizedBox(width: 8),
                    Icon(Icons.article_outlined, size: 14, color: Colors.grey.shade700),
                    const SizedBox(width: 2),
                    Text(S.lodgingPosts(place.postCount), style: muted),
                  ],
                ]),
                if (place.roomPrice == null && place.roomPriceEstimate == null && _hasDefaultPrice(place))
                  Padding(
                    padding: const EdgeInsets.only(left: 18, top: 2),
                    child: Text(S.lodgingDefaultPriceNote(place.defaultPriceSource),
                        maxLines: 2, overflow: TextOverflow.ellipsis, style: muted?.copyWith(fontStyle: FontStyle.italic)),
                  ),
              ]),
            ),
          ),
        ]),
      ),
    );
  }
}

/// Chốt 09/12/2026: khoảng giá tham khảo mặc định chỉ dùng khi không có giá cộng đồng lẫn ước tính khu vực.
bool _hasDefaultPrice(LodgingSuggestion place) => place.defaultPriceMin != null && place.defaultPriceMax != null;
