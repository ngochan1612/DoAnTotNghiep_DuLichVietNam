import 'dart:math' as math;

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/api/api_exception.dart';
import '../../data/places_repository.dart';
import '../../domain/insight_models.dart';
import '../../domain/place_models.dart';

/// Vùng bản đồ Khám phá đang xem: tâm và bán kính phủ khung nhìn.
/// "Gợi ý" dùng vùng này khi người dùng chọn "Vùng bản đồ". Chỉ giữ trong bộ nhớ, không phải vị trí GPS.
class MapArea {
  const MapArea({required this.lat, required this.lng, required this.radiusKm});

  /// Khung nhìn rộng hơn mức này (đang xem cả nước, cả miền) thì không coi là "một vùng" để gợi ý.
  static const maxHalfDiagonalKm = 100.0;

  /// Bán kính = nửa đường chéo khung nhìn, tối thiểu 1 km, tối đa 50 km (API nhận 0,5–200 km).
  /// Null khi khung nhìn quá rộng.
  static MapArea? fromBounds({required double south, required double west, required double north, required double east}) {
    final lat = (south + north) / 2;
    final lng = (west + east) / 2;
    final halfDiagonal = _distanceKm(lat, lng, north, east);
    if (halfDiagonal > maxHalfDiagonalKm) return null;
    return MapArea(lat: lat, lng: lng, radiusKm: halfDiagonal.clamp(1, 50).toDouble());
  }

  final double lat;
  final double lng;
  final double radiusKm;

  static double _distanceKm(double lat1, double lng1, double lat2, double lng2) {
    const r = 6371.0;
    double rad(double d) => d * math.pi / 180;
    final dLat = rad(lat2 - lat1), dLng = rad(lng2 - lng1);
    final h = math.pow(math.sin(dLat / 2), 2) + math.cos(rad(lat1)) * math.cos(rad(lat2)) * math.pow(math.sin(dLng / 2), 2);
    return 2 * r * math.asin(math.sqrt(h));
  }
}

final mapAreaProvider = NotifierProvider<MapAreaNotifier, MapArea?>(MapAreaNotifier.new);

class MapAreaNotifier extends Notifier<MapArea?> {
  @override
  MapArea? build() => null;

  void set(MapArea? area) => state = area;
}

/// Yêu cầu mở tab Khám phá ở chế độ Bản đồ (nút "Mở bản đồ để chọn" của tab Gợi ý). Khám phá đọc rồi xóa yêu cầu.
final exploreOpenMapRequestProvider = NotifierProvider<ExploreOpenMapRequest, bool>(ExploreOpenMapRequest.new);

class ExploreOpenMapRequest extends Notifier<bool> {
  @override
  bool build() => false;

  void request() => state = true;
  void consume() => state = false;
}

/// Danh mục và tỉnh/thành ít thay đổi: tải một lần, giữ trong suốt phiên.
final provincesProvider = FutureProvider<List<Province>>((ref) => ref.watch(placesRepositoryProvider).provinces());
final tagsProvider = FutureProvider<List<PlaceTag>>((ref) => ref.watch(placesRepositoryProvider).tags());
final categoriesProvider = FutureProvider<List<Category>>((ref) => ref.watch(placesRepositoryProvider).categories());

final placeDetailProvider = FutureProvider.autoDispose.family<PlaceDetail, String>(
  (ref, id) => ref.watch(placesRepositoryProvider).detail(id),
);

final placeWeatherProvider = FutureProvider.autoDispose.family<Weather?, String>(
  (ref, id) => ref.watch(placesRepositoryProvider).weather(id),
);

/// PR: thống kê giá theo loại (trung vị, P10–P90) và báo giá gần đây.
final placePricesProvider = FutureProvider.autoDispose.family<PriceBoard, String>(
  (ref, id) => ref.watch(placesRepositoryProvider).prices(id),
);

/// TI: check-in theo tháng, theo thứ × khung giờ.
final placeIdealTimeProvider = FutureProvider.autoDispose.family<IdealTime, String>(
  (ref, id) => ref.watch(placesRepositoryProvider).idealTime(id),
);

final myProposalsProvider = FutureProvider.autoDispose<List<Proposal>>(
  (ref) => ref.watch(placesRepositoryProvider).myProposals(),
);

/// Trạng thái danh sách tìm kiếm (DD01): bộ lọc + các trang đã tải.
class ExploreState {
  const ExploreState({
    this.filter = const PlaceFilter(),
    this.items = const [],
    this.page = 0,
    this.total = 0,
    this.hasMore = true,
    this.loading = false,
    this.error,
  });

  final PlaceFilter filter;
  final List<PlaceSummary> items;
  final int page;
  final int total;
  final bool hasMore;
  final bool loading;
  final String? error;

  ExploreState copyWith({
    PlaceFilter? filter,
    List<PlaceSummary>? items,
    int? page,
    int? total,
    bool? hasMore,
    bool? loading,
    String? Function()? error,
  }) =>
      ExploreState(
        filter: filter ?? this.filter,
        items: items ?? this.items,
        page: page ?? this.page,
        total: total ?? this.total,
        hasMore: hasMore ?? this.hasMore,
        loading: loading ?? this.loading,
        error: error == null ? this.error : error(),
      );
}

final exploreControllerProvider = NotifierProvider<ExploreController, ExploreState>(ExploreController.new);

class ExploreController extends Notifier<ExploreState> {
  static const pageSize = 20;
  int _generation = 0; // bỏ kết quả của request cũ khi bộ lọc đã đổi

  @override
  ExploreState build() {
    Future.microtask(refresh);
    return const ExploreState();
  }

  PlacesRepository get _repo => ref.read(placesRepositoryProvider);

  Future<void> setFilter(PlaceFilter filter) async {
    state = ExploreState(filter: filter);
    await refresh();
  }

  Future<void> refresh() async {
    final generation = ++_generation;
    state = ExploreState(filter: state.filter, loading: true);
    await _load(page: 1, generation: generation);
  }

  Future<void> loadMore() async {
    if (state.loading || !state.hasMore || state.error != null) return;
    state = state.copyWith(loading: true);
    await _load(page: state.page + 1, generation: _generation);
  }

  Future<void> _load({required int page, required int generation}) async {
    try {
      final result = await _repo.search(state.filter, page: page, size: pageSize);
      if (generation != _generation) return;
      state = state.copyWith(
        items: page == 1 ? result.items : [...state.items, ...result.items],
        page: page,
        total: result.total,
        hasMore: result.hasMore,
        loading: false,
        error: () => null,
      );
    } on ApiException catch (e) {
      if (generation != _generation) return;
      state = state.copyWith(loading: false, error: () => e.message);
    }
  }
}

/// Danh sách đánh giá phân trang bằng cursor (DD04).
class ReviewsState {
  const ReviewsState({this.items = const [], this.nextCursor, this.loading = false, this.done = false, this.error});
  final List<Review> items;
  final String? nextCursor;
  final bool loading;
  final bool done;
  final String? error;
}

final reviewsControllerProvider =
    NotifierProvider.autoDispose.family<ReviewsController, ReviewsState, String>(ReviewsController.new);

class ReviewsController extends Notifier<ReviewsState> {
  ReviewsController(this.placeId);
  final String placeId;
  int _generation = 0;
  bool _inFlight = false;

  @override
  ReviewsState build() {
    _inFlight = true;
    Future.microtask(_fetch);
    return const ReviewsState(loading: true);
  }

  Future<void> reload() async {
    _generation++;
    _inFlight = true;
    state = const ReviewsState(loading: true);
    await _fetch();
  }

  Future<void> loadMore() async {
    if (state.done || _inFlight) return;
    _inFlight = true;
    state = ReviewsState(items: state.items, nextCursor: state.nextCursor, loading: true);
    await _fetch();
  }

  Future<void> _fetch() async {
    final generation = _generation;
    try {
      final page = await ref.read(placesRepositoryProvider).reviews(placeId, cursor: state.nextCursor);
      if (generation != _generation || !ref.mounted) return;
      state = ReviewsState(
        items: [...state.items, ...page.items],
        nextCursor: page.nextCursor,
        done: page.nextCursor == null,
      );
    } on ApiException catch (e) {
      if (generation != _generation || !ref.mounted) return;
      state = ReviewsState(items: state.items, nextCursor: state.nextCursor, error: e.message);
    } finally {
      if (generation == _generation) _inFlight = false;
    }
  }
}
