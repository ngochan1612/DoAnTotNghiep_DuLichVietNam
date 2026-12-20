import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:latlong2/latlong.dart';

import '../../core/api/api_client.dart';
import '../../core/api/api_exception.dart';
import '../../core/l10n/strings_vi.dart';
import '../../core/location/location_service.dart';
import '../../core/map/osm_map.dart';
import '../../core/media/media_url.dart';
import '../../core/router/app_router.dart' show Routes;
import '../../core/theme/app_theme.dart';
import '../../core/utils/format.dart';
import '../../core/widgets/state_views.dart';
import '../journal/presentation/screens/place_actions.dart' show showSaveToCollectionSheet;
import '../places/data/places_repository.dart' show placesRepositoryProvider;
import '../places/domain/place_models.dart';
import '../places/presentation/providers/places_providers.dart';
import '../places/presentation/widgets/place_widgets.dart';
import '../trips/data/trips_repository.dart' show ItineraryWeather, hasForecastDay, weatherDayKey;
import '../trips/presentation/screens/trips_screens.dart' show itinerariesProvider;
import '../trips/presentation/widgets/add_to_itinerary_sheet.dart';
import '../trips/presentation/widgets/itinerary_weather_widgets.dart';
import '../trips/presentation/widgets/trip_dates_field.dart';
import 'draft_history.dart';
import 'draft_timing.dart';
import 'note_suggest.dart';
import 'recommendation_reason.dart';

final aiRepositoryProvider = Provider<AiRepository>((ref) => AiRepository(ref.watch(dioProvider)));

double _d(Object? v) => (v as num?)?.toDouble() ?? 0;
List<Map<String, dynamic>> _list(Object? v) => (v as List? ?? const []).map((e) => Map<String, dynamic>.from(e as Map)).toList();

class Recommendation {
  const Recommendation({required this.place, required this.score, required this.components, required this.reasons,
    this.contributions = const [], this.demoSources = const []});
  final List<double> contributions;
  final List<String> demoSources;
  final PlaceSummary place;
  final double score;
  /// S1..S6 trong [0, 1]
  final List<double> components;
  final List<String> reasons;
  factory Recommendation.fromJson(Map<String, dynamic> j) {
    final c = Map<String, dynamic>.from(j['components'] as Map);
    final parts = j['contributions'];
    final demo = j['demoSignals'];
    return Recommendation(
      place: PlaceSummary.fromJson(Map<String, dynamic>.from(j['place'] as Map)),
      score: _d(j['score']),
      contributions: parts is Map ? [
        for (final key in const ['s1Interest', 's2Distance', 's3Quality', 's4Popularity', 's5Social', 's6Season'])
          if (parts[key] is num) (parts[key] as num).toDouble(),
      ] : const [],
      demoSources: demo is Map ? [
        if (demo['reviews'] == true) 'đánh giá',
        if (demo['checkIns'] == true) 'check-in',
        if (demo['saves'] == true) 'lượt lưu',
        if (demo['posts'] == true) 'bài viết',
      ] : const [],
      components: [
        _d(c['s1Interest']),
        _d(c['s2Distance']),
        _d(c['s3Quality']),
        _d(c['s4Popularity']),
        _d(c['s5Social']),
        _d(c['s6Season']),
      ],
      reasons: (j['reasons'] as List? ?? const []).map((e) => '$e').toList(),
    );
  }
}

/// Một tỉnh trong dải "Đang vào mùa đẹp tháng này" (GET /seasons/in-season-provinces).
class InSeasonProvince {
  const InSeasonProvince({required this.provinceId, required this.provinceName, required this.seasonName, required this.verified});
  final int provinceId;
  final String provinceName;
  final String seasonName;
  final bool verified;
  factory InSeasonProvince.fromJson(Map<String, dynamic> j) => InSeasonProvince(
        provinceId: (j['provinceId'] as num).toInt(),
        provinceName: '${j['provinceName'] ?? ''}',
        seasonName: '${j['seasonName'] ?? ''}',
        verified: j['verified'] == true,
      );
}

final inSeasonProvincesProvider =
    FutureProvider<List<InSeasonProvince>>((ref) => ref.watch(aiRepositoryProvider).inSeasonProvinces());

class DraftItem {
  DraftItem({required this.placeId, required this.name, required this.categoryName, this.thumbnailUrl, required this.time, this.note,
      this.referencePrice, this.latitude = 0, this.longitude = 0, this.stayMinutes = 90});
  final String placeId;
  final String name;
  final String categoryName;
  final String? thumbnailUrl;
  /// Giờ đến dự kiến; ước tính lại khi người dùng đổi thứ tự hoặc chuyển ngày.
  String time;
  final String? note;
  final double latitude;
  final double longitude;
  final int stayMinutes;
  /// Giá trung vị của bảng giá cộng đồng (null khi chưa đủ dữ liệu).
  final int? referencePrice;
  factory DraftItem.fromJson(Map<String, dynamic> j) => DraftItem(
      placeId: j['placeId'] as String, name: j['name'] as String, categoryName: j['categoryName'] as String? ?? '',
      thumbnailUrl: j['thumbnailUrl'] as String?, time: (j['time'] as String).substring(0, 5), note: j['note'] as String?,
      referencePrice: (j['referencePrice'] as num?)?.toInt(), latitude: _d(j['latitude']), longitude: _d(j['longitude']),
      stayMinutes: (j['stayMinutes'] as num?)?.toInt() ?? 90);

  Map<String, dynamic> toJson() => {
        'placeId': placeId,
        'name': name,
        'categoryName': categoryName,
        'thumbnailUrl': ?thumbnailUrl,
        'time': time,
        'note': ?note,
        'referencePrice': ?referencePrice,
        'latitude': latitude,
        'longitude': longitude,
        'stayMinutes': stayMinutes,
      };
}

/// Chi phí tham khảo do backend cộng từ giá cộng đồng (AI không tự đoán tổng). Giá tham khảo tính theo đầu người:
/// [estimatedTotal] = [estimatedCostPerPerson] × [peopleCount], so với ngân sách cả nhóm.
class DraftCost {
  const DraftCost(
      {this.budget,
      required this.estimatedTotal,
      required this.pricedItems,
      required this.unpricedItems,
      required this.overBudget,
      int? estimatedCostPerPerson,
      this.peopleCount = 1})
      : estimatedCostPerPerson = estimatedCostPerPerson ?? estimatedTotal;
  final int? budget;
  final int estimatedTotal;
  final int pricedItems;
  final int unpricedItems;
  final bool overBudget;
  final int estimatedCostPerPerson;
  final int peopleCount;
  // Bản nháp cũ trong lịch sử chưa có hai trường này: 1 người, giá mỗi người = tổng.
  factory DraftCost.fromJson(Map<String, dynamic> j) => DraftCost(
      budget: (j['budget'] as num?)?.toInt(),
      estimatedTotal: (j['estimatedTotal'] as num?)?.toInt() ?? 0,
      pricedItems: (j['pricedItems'] as num?)?.toInt() ?? 0,
      unpricedItems: (j['unpricedItems'] as num?)?.toInt() ?? 0,
      overBudget: j['overBudget'] == true,
      estimatedCostPerPerson: (j['estimatedCostPerPerson'] as num?)?.toInt(),
      peopleCount: (j['peopleCount'] as num?)?.toInt() ?? 1);

  Map<String, dynamic> toJson() => {
        'budget': ?budget,
        'estimatedTotal': estimatedTotal,
        'pricedItems': pricedItems,
        'unpricedItems': unpricedItems,
        'overBudget': overBudget,
        'estimatedCostPerPerson': estimatedCostPerPerson,
        'peopleCount': peopleCount,
      };
}

class DraftDay {
  DraftDay({required this.day, required this.date, required this.items, required this.km})
      : startTime = items.isEmpty ? '08:00' : items.first.time;
  final int day;
  final DateTime date;
  final List<DraftItem> items;
  double km;
  /// Giờ bắt đầu ngày do AI xếp; giữ nguyên khi người dùng đổi thứ tự.
  final String startTime;

  /// Ước tính lại giờ đến và quãng đường theo thứ tự hiện tại (Haversine × 1,3, 25 km/h như tối ưu lộ trình).
  void retime() {
    final e = estimateDay([for (final i in items) DraftStop(latitude: i.latitude, longitude: i.longitude, stayMinutes: i.stayMinutes)],
        startTime);
    for (var k = 0; k < items.length; k++) {
      items[k].time = e.times[k];
    }
    km = e.km;
  }
  factory DraftDay.fromJson(Map<String, dynamic> j) => DraftDay(
      day: (j['day'] as num).toInt(), date: DateTime.parse(j['date'] as String),
      items: _list(j['items']).map(DraftItem.fromJson).toList(), km: _d(j['km']));

  Map<String, dynamic> toJson() => {'day': day, 'date': _date(date), 'km': km, 'items': [for (final i in items) i.toJson()]};
}

class ItineraryDraft {
  ItineraryDraft({required this.title, required this.provinceName, required this.startDate, required this.days, this.summary,
      required this.model, required this.attempts, required this.latencyMs, required this.removed, this.cost, this.focusPlace,
      this.notePlaces = const []});
  final String title;
  final String provinceName;
  final DateTime startDate;
  final List<DraftDay> days;
  final String? summary;
  final String model;
  final int attempts;
  final int latencyMs;
  final int removed;
  final DraftCost? cost;
  /// Nơi cụ thể tìm thấy trong TourV (luôn có trong ngày 1).
  final String? focusPlace;
  /// Địa điểm có tên trong ghi chú, được xếp đúng ngày ghi chú yêu cầu (day null = ngày nào cũng được).
  final List<({String name, int? day})> notePlaces;
  factory ItineraryDraft.fromJson(Map<String, dynamic> j) {
    final m = Map<String, dynamic>.from(j['meta'] as Map);
    return ItineraryDraft(
      title: j['title'] as String, provinceName: j['provinceName'] as String, startDate: DateTime.parse(j['startDate'] as String),
      days: _list(j['days']).map(DraftDay.fromJson).toList(), summary: j['summary'] as String?,
      model: m['model'] as String? ?? '', attempts: (m['attempts'] as num?)?.toInt() ?? 1,
      latencyMs: (m['latencyMs'] as num?)?.toInt() ?? 0, removed: (m['removed'] as num?)?.toInt() ?? 0,
      cost: j['cost'] is Map ? DraftCost.fromJson(Map<String, dynamic>.from(j['cost'] as Map)) : null,
      focusPlace: j['focusPlace'] as String?,
      notePlaces: [for (final n in _list(j['notePlaces'])) (name: n['name'] as String, day: (n['day'] as num?)?.toInt())]);
  }

  DraftCost? _currentCost() {
    final c = cost;
    if (c == null) return null;
    final items = days.expand((d) => d.items).toList();
    final perPerson = items.fold<int>(0, (sum, i) => sum + (i.referencePrice ?? 0));
    final priced = items.where((i) => i.referencePrice != null).length;
    final total = perPerson * c.peopleCount;
    return DraftCost(
      budget: c.budget,
      estimatedTotal: total,
      pricedItems: priced,
      unpricedItems: items.length - priced,
      overBudget: c.budget != null && total > c.budget!,
      estimatedCostPerPerson: perPerson,
      peopleCount: c.peopleCount,
    );
  }

  /// Cùng dạng JSON với API, để lưu lịch sử trên máy (gồm cả các chỉnh sửa).
  Map<String, dynamic> toJson() => {
        'title': title,
        'provinceName': provinceName,
        'startDate': _date(startDate),
        'days': [for (final d in days) d.toJson()],
        'summary': ?summary,
        'meta': {'model': model, 'attempts': attempts, 'latencyMs': latencyMs, 'removed': removed},
        if (_currentCost() case final c?) 'cost': c.toJson(),
        'focusPlace': ?focusPlace,
        'notePlaces': [for (final n in notePlaces) {'name': n.name, 'day': n.day}],
      };
}

String _date(DateTime d) => '${d.year.toString().padLeft(4, '0')}-${d.month.toString().padLeft(2, '0')}-${d.day.toString().padLeft(2, '0')}';

/// AI01 + AI02. Mô hình Llama chỉ được gọi từ backend.
class AiRepository {
  AiRepository(this._dio);
  final Dio _dio;

  /// [categoryCode]: chip loại (sightseeing, food, cafe, nature, culture-history); backend lọc trước khi chấm điểm.
  Future<List<Recommendation>> recommendations(
      {double? lat, double? lng, double radiusKm = 20, int? provinceId, String? categoryCode}) async {
    try {
      final r = await _dio.get('/api/v1/recommendations/places', queryParameters: {
        if (lat != null) ...{'lat': lat, 'lng': lng, 'radiusKm': radiusKm},
        'provinceId': ?provinceId,
        'categoryCode': ?categoryCode,
        'limit': 20,
      });
      return (r.data as List).map((e) => Recommendation.fromJson(Map<String, dynamic>.from(e as Map))).toList();
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }

  /// Dải "Đang vào mùa đẹp tháng này": tỉnh có mùa (không phải thiên tai) phủ tháng này, mùa đã kiểm tra trước.
  Future<List<InSeasonProvince>> inSeasonProvinces() async {
    try {
      final r = await _dio.get('/api/v1/seasons/in-season-provinces', queryParameters: {'limit': 5});
      return (r.data as List).map((e) => InSeasonProvince.fromJson(Map<String, dynamic>.from(e as Map))).toList();
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }

  /// Llama trên máy có thể mất 30-120 giây: dùng thời hạn riêng cho request này.
  /// [budgetVnd]: ngân sách cả chuyến (null = không giới hạn). [destination]: nơi cụ thể trong tỉnh (không bắt buộc).
  /// [note]: ghi chú, vd "Ngày 1 đi Chợ Bến Thành" (backend bỏ số điện thoại, email trước khi gửi cho AI).
  /// [purpose]: mục đích chuyến đi ('sightseeing', 'food', 'nature', 'culture'; null = kết hợp).
  /// [peopleCount]: số người tham gia (1–20), ngân sách là của cả nhóm.
  Future<ItineraryDraft> draft(
      {required int provinceId,
      required DateTime start,
      required int days,
      int? budgetVnd,
      String? destination,
      String? note,
      String? purpose,
      int peopleCount = 1}) async {
    try {
      final r = await _dio.post('/api/v1/ai/itinerary-draft',
          data: {
            'provinceId': provinceId,
            'startDate': _date(start),
            'days': days,
            'budgetVnd': ?budgetVnd,
            if (destination != null && destination.trim().isNotEmpty) 'destination': destination.trim(),
            if (note != null && note.trim().isNotEmpty) 'note': note.trim(),
            'purpose': ?purpose,
            'peopleCount': peopleCount,
          },
          options: Options(receiveTimeout: const Duration(minutes: 4), sendTimeout: const Duration(seconds: 30)));
      return ItineraryDraft.fromJson(Map<String, dynamic>.from(r.data as Map));
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }

  /// Thời tiết 5 ngày tới cho bản nháp chưa lưu (theo thứ tự và giờ hiện tại). null khi không có ngày nào trong 5 ngày tới
  /// hoặc chưa lấy được thời tiết (bản nháp vẫn dùng bình thường).
  Future<ItineraryWeather?> draftWeather(ItineraryDraft d, {DateTime? today}) async {
    final t = today ?? DateTime.now();
    if (!d.days.any((day) => day.items.isNotEmpty && hasForecastDay(day.date, t))) return null;
    try {
      final r = await _dio.post('/api/v1/itineraries/weather/preview', data: {
        'days': [
          for (final day in d.days)
            {
              'date': _date(day.date),
              'items': [for (final i in day.items) {'placeId': i.placeId, 'time': '${i.time}:00', 'stayMinutes': i.stayMinutes}],
            },
        ],
      });
      return ItineraryWeather.fromPreview(Map<String, dynamic>.from(r.data as Map));
    } on DioException {
      return null;
    }
  }

  Future<String> save(ItineraryDraft d) async {
    try {
      final r = await _dio.post('/api/v1/ai/itinerary-draft/save', data: {
        'title': d.title,
        'startDate': _date(d.startDate),
        'days': [
          for (final day in d.days)
            {
              'items': [for (final i in day.items) {'placeId': i.placeId, 'time': '${i.time}:00', 'note': i.note}],
            },
        ],
      });
      return (r.data as Map)['id'] as String;
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }
}

/// AI01: gợi ý địa điểm, kèm điểm thành phần và lý do. Là tab "Gợi ý" trong Sổ tay.
/// Chốt 13/12/2026: tự tải khi mở (Quanh tôi nếu đã có quyền GPS, nếu không thì theo tỉnh đầu dải "đang vào mùa"),
/// đổi phạm vi, tỉnh hay chip loại là tải lại ngay, không còn nút "Gợi ý cho bạn".
class RecommendationsView extends ConsumerStatefulWidget {
  const RecommendationsView({super.key});
  @override
  ConsumerState<RecommendationsView> createState() => _RecommendationsViewState();
}

/// Gợi ý quanh đâu: vị trí GPS, cả một tỉnh, hay vùng bản đồ Khám phá đang xem.
enum _Around { me, province, map }

/// Chip loại nhanh → mã danh mục (null = tất cả).
const _categoryChips = <(String, String?)>[
  (S.recommendChipAll, null),
  (S.recommendChipSightseeing, 'sightseeing'),
  (S.recommendChipFood, 'food'),
  (S.recommendChipCafe, 'cafe'),
  (S.recommendChipNature, 'nature'),
  (S.recommendChipCulture, 'culture-history'),
];

class _RecommendationsViewState extends ConsumerState<RecommendationsView> with AutomaticKeepAliveClientMixin {
  // Chuyển sang tab khác của Sổ tay rồi quay lại vẫn còn kết quả gợi ý.
  @override
  bool get wantKeepAlive => true;

  /// Null khi đang xác định phạm vi mặc định lúc mở tab.
  _Around? _around;
  int? _provinceId;
  String? _categoryCode;
  ({double lat, double lng})? _position;
  bool _noGps = false;
  List<Recommendation>? _items;
  bool _loading = true;
  Object? _error;
  int _request = 0;
  Timer? _mapDebounce;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) => _init());
  }

  @override
  void dispose() {
    _mapDebounce?.cancel();
    super.dispose();
  }

  /// Phạm vi mặc định: Quanh tôi khi đã được phép dùng GPS (không hỏi quyền lúc mở tab);
  /// nếu không, theo tỉnh đầu tiên của dải "đang vào mùa", không có thì chờ người dùng chọn tỉnh.
  Future<void> _init() async {
    final pos = await ref.read(locationServiceProvider).currentIfAllowed();
    if (!mounted) return;
    if (pos != null) {
      _position = pos;
      _around = _Around.me;
    } else {
      _noGps = true;
      try {
        final seasons = await ref.read(inSeasonProvincesProvider.future);
        if (seasons.isNotEmpty) _provinceId = seasons.first.provinceId;
      } catch (_) {
        // dải mùa không tải được: dùng tỉnh đầu danh sách bên dưới
      }
      // Không có tỉnh đang vào mùa: lấy tỉnh đầu danh sách để màn hình không bao giờ trống.
      if (_provinceId == null) {
        try {
          final provinces = await ref.read(provincesProvider.future);
          if (provinces.isNotEmpty) _provinceId = provinces.first.id;
        } catch (_) {
          // không tải được tỉnh: ô chọn tỉnh vẫn hiện để người dùng chọn
        }
      }
      if (!mounted) return;
      _around = _Around.province;
    }
    await _load();
  }

  Future<void> _load() async {
    final request = ++_request;
    final around = _around;
    if (around == null) return;
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final repo = ref.read(aiRepositoryProvider);
      List<Recommendation>? items;
      switch (around) {
        case _Around.me:
          final pos = _position ?? await ref.read(locationServiceProvider).current();
          _position = pos;
          _noGps = false;
          items = await repo.recommendations(lat: pos.lat, lng: pos.lng, categoryCode: _categoryCode);
        case _Around.province:
          if (_provinceId != null) items = await repo.recommendations(provinceId: _provinceId, categoryCode: _categoryCode);
        case _Around.map:
          final area = ref.read(mapAreaProvider);
          if (area != null) {
            items = await repo.recommendations(lat: area.lat, lng: area.lng, radiusKm: area.radiusKm, categoryCode: _categoryCode);
          }
      }
      if (!mounted || request != _request) return;
      setState(() {
        _items = items;
        _loading = false;
      });
    } catch (e) {
      if (!mounted || request != _request) return;
      setState(() {
        _items = null;
        _error = e;
        _loading = false;
      });
    }
  }

  void _setScope(_Around around) {
    if (around == _around) return;
    _around = around;
    _items = null;
    _load();
  }

  void _pickProvince(int provinceId) {
    _around = _Around.province;
    _provinceId = provinceId;
    _items = null;
    _load();
  }

  void _setCategory(String? code) {
    if (code == _categoryCode) return;
    _categoryCode = code;
    _load();
  }

  void _openMap() {
    ref.read(exploreOpenMapRequestProvider.notifier).request();
    context.go(Routes.explore);
  }

  @override
  Widget build(BuildContext context) {
    super.build(context);
    // Kéo bản đồ ở tab Khám phá: gợi ý theo vùng mới (chờ người dùng dừng kéo).
    ref.listen(mapAreaProvider, (_, _) {
      if (_around != _Around.map) return;
      _mapDebounce?.cancel();
      _mapDebounce = Timer(const Duration(milliseconds: 800), _load);
    });
    final theme = Theme.of(context);
    final provinces = ref.watch(provincesProvider).value ?? const [];
    final area = ref.watch(mapAreaProvider);
    final hint = switch (_around) {
      _Around.map when area != null => S.recommendMapAreaHint(area.radiusKm.round()),
      _Around.me => S.recommendAroundMeHint,
      _Around.province when _noGps => S.recommendNoGpsHint,
      _ => null,
    };
    return RefreshIndicator(
      onRefresh: _load,
      child: ListView(padding: const EdgeInsets.all(TourVSpacing.l), children: [
        _InSeasonStrip(
          selectedProvinceId: _around == _Around.province ? _provinceId : null,
          onPick: _pickProvince,
        ),
        SegmentedButton<_Around>(
          key: const Key('recommend_scope'),
          showSelectedIcon: false,
          segments: const [
            ButtonSegment(value: _Around.me, icon: Icon(Icons.near_me_outlined), label: Text(S.aroundMe)),
            ButtonSegment(value: _Around.province, icon: Icon(Icons.location_city_outlined), label: Text(S.byProvinceShort)),
            ButtonSegment(value: _Around.map, icon: Icon(Icons.map_outlined), label: Text(S.mapArea)),
          ],
          selected: {?_around},
          emptySelectionAllowed: true,
          onSelectionChanged: (s) {
            if (s.isNotEmpty) _setScope(s.first);
          },
        ),
        const SizedBox(height: TourVSpacing.s),
        SingleChildScrollView(
          scrollDirection: Axis.horizontal,
          child: Row(children: [
            for (final (label, code) in _categoryChips)
              Padding(
                padding: const EdgeInsets.only(right: TourVSpacing.s),
                child: ChoiceChip(
                  key: Key('recommend_chip_${code ?? 'all'}'),
                  label: Text(label),
                  selected: _categoryCode == code,
                  onSelected: (_) => _setCategory(code),
                ),
              ),
          ]),
        ),
        if (_around == _Around.province) ...[
          const SizedBox(height: TourVSpacing.s),
          DropdownButtonFormField<int>(
            key: ValueKey('province_$_provinceId'),
            initialValue: provinces.any((p) => p.id == _provinceId) ? _provinceId : null,
            isExpanded: true,
            decoration: const InputDecoration(labelText: S.province),
            items: [for (final p in provinces) DropdownMenuItem(value: p.id, child: Text(p.name))],
            onChanged: (v) {
              if (v != null) _pickProvince(v);
            },
          ),
        ],
        if (hint != null)
          Padding(
            padding: const EdgeInsets.only(top: TourVSpacing.s),
            child: Text(hint, key: const Key('recommend_hint'), style: theme.textTheme.bodySmall?.copyWith(color: TourVColors.inkSecondary)),
          ),
        ..._results(),
      ]),
    );
  }

  List<Widget> _results() {
    if (_around == _Around.map && ref.read(mapAreaProvider) == null) {
      return [
        EmptyState(
          icon: Icons.map_outlined,
          title: S.mapArea,
          message: S.recommendMapAreaNone,
          actionLabel: S.openMapToPick,
          onAction: _openMap,
        ),
      ];
    }
    if (_around == _Around.province && _provinceId == null && !_loading) {
      return const [EmptyState(icon: Icons.location_city_outlined, title: S.recommendPickProvince)];
    }
    if (_loading && _items == null) {
      return const [SizedBox(height: TourVSpacing.m), SkeletonList(itemCount: 3, withImage: true, shrinkWrap: true)];
    }
    final error = _error;
    if (error is LocationException) {
      return [
        EmptyState(
          icon: Icons.location_off_outlined,
          title: error.message,
          actionLabel: S.byProvinceShort,
          onAction: () => _setScope(_Around.province),
        ),
      ];
    }
    if (error != null) return [ErrorState(error: error, onRetry: _load)];
    final items = _items ?? const <Recommendation>[];
    if (items.isEmpty) return const [EmptyState(icon: Icons.auto_awesome_outlined, title: S.noRecommendations)];
    return [
      if (_loading) const Padding(padding: EdgeInsets.only(top: TourVSpacing.s), child: LinearProgressIndicator(minHeight: 2)),
      for (final r in items) RecommendationCard(item: r),
    ];
  }
}

/// Dải "Đang vào mùa đẹp tháng này": 3–5 tỉnh từ bảng Mùa du lịch; bấm một tỉnh để gợi ý theo tỉnh đó.
class _InSeasonStrip extends ConsumerWidget {
  const _InSeasonStrip({required this.selectedProvinceId, required this.onPick});
  final int? selectedProvinceId;
  final ValueChanged<int> onPick;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final list = ref.watch(inSeasonProvincesProvider).value ?? const <InSeasonProvince>[];
    if (list.isEmpty) return const SizedBox.shrink();
    final theme = Theme.of(context);
    return Padding(
      padding: const EdgeInsets.only(bottom: TourVSpacing.m),
      child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
        Row(children: [
          const Icon(Icons.local_florist_outlined, size: 18, color: TourVColors.primary),
          const SizedBox(width: TourVSpacing.xs),
          Text(S.inSeasonThisMonth, style: theme.textTheme.titleSmall),
        ]),
        const SizedBox(height: TourVSpacing.s),
        SingleChildScrollView(
          key: const Key('in_season_strip'),
          scrollDirection: Axis.horizontal,
          child: Row(children: [
            for (final p in list)
              Padding(
                padding: const EdgeInsets.only(right: TourVSpacing.s),
                child: _InSeasonTile(item: p, selected: p.provinceId == selectedProvinceId, onTap: () => onPick(p.provinceId)),
              ),
          ]),
        ),
      ]),
    );
  }
}

class _InSeasonTile extends StatelessWidget {
  const _InSeasonTile({required this.item, required this.selected, required this.onTap});
  final InSeasonProvince item;
  final bool selected;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return Material(
      color: selected ? TourVColors.primary : TourVColors.field,
      borderRadius: TourVRadius.control,
      child: InkWell(
        borderRadius: TourVRadius.control,
        onTap: onTap,
        child: ConstrainedBox(
          constraints: const BoxConstraints(minHeight: 48, maxWidth: 200),
          child: Padding(
            padding: const EdgeInsets.symmetric(horizontal: TourVSpacing.m, vertical: TourVSpacing.s),
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, mainAxisSize: MainAxisSize.min, children: [
              Text(item.provinceName,
                  style: theme.textTheme.labelLarge?.copyWith(color: selected ? Colors.white : TourVColors.ink, fontWeight: FontWeight.w600)),
              Text(item.seasonName,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: theme.textTheme.labelSmall?.copyWith(color: selected ? Colors.white : TourVColors.inkSecondary)),
            ]),
          ),
        ),
      ),
    );
  }
}

class RecommendationCard extends ConsumerWidget {
  const RecommendationCard({super.key, required this.item});
  final Recommendation item;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final theme = Theme.of(context);
    final c = item.components;
    double part(int i) => i < c.length ? c[i] : 0;
    final reason = recommendationReason(
      interest: part(0),
      social: part(4),
      season: part(5),
      categoryName: item.place.categoryName,
      rating: item.place.rating,
      ratingCount: item.place.ratingCount,
      distanceKm: item.place.distanceKm,
    );
    return Card(
      margin: const EdgeInsets.only(top: TourVSpacing.m),
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        onTap: () => context.push('/places/${item.place.id}'),
        child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          SizedBox(height: 140, width: double.infinity, child: PlaceImageView(
              url: mediaUrlOrNull(item.place.thumbnailUrl), categoryId: item.place.categoryId, kind: item.place.thumbnailKind)),
          Padding(
            padding: const EdgeInsets.all(TourVSpacing.m),
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Row(children: [
                Expanded(child: Text(item.place.name, style: theme.textTheme.titleMedium?.copyWith(fontWeight: FontWeight.w600))),
                ActionChip(
                  tooltip: 'Vì sao gợi ý nơi này?',
                  onPressed: item.contributions.length == 6 ? () => showModalBottomSheet<void>(
                    context: context, isScrollControlled: true, showDragHandle: true,
                    builder: (_) => SafeArea(child: SingleChildScrollView(padding: const EdgeInsets.all(16),
                      child: Column(crossAxisAlignment: CrossAxisAlignment.start, mainAxisSize: MainAxisSize.min, children: [
                        Text('Vì sao gợi ý nơi này?', style: theme.textTheme.titleLarge),
                        Text('${item.place.name} · ${(item.score * 100).round()}/100 điểm phù hợp'),
                        const Text('Điểm dùng để xếp hạng trong phạm vi đang xem. Mỗi dòng là số điểm đóng góp trên thang 100.'),
                        for (var i = 0; i < 6; i++)
                          ListTile(dense: true, contentPadding: EdgeInsets.zero,
                            title: Text(i == 4 ? 'Người đang theo dõi' : S.scoreParts[i]),
                            trailing: Text('${(item.contributions[i] * 100).toStringAsFixed(2).replaceAll('.', ',')} điểm')),
                        if (item.place.distanceKm == null) const Text('Thiếu vị trí: tiêu chí khoảng cách dùng mức trung tính.'),
                        const Text('Bản bảo vệ có sử dụng dữ liệu mô phỏng trong tập xếp hạng.'),
                        if (item.demoSources.isNotEmpty) Text('Tại địa điểm này, có ${item.demoSources.join(', ')} từ tài khoản mô phỏng.'),
                      ]))),
                  ) : null,
                  label: Text('Phù hợp ${(item.score * 100).round()}/100'),
                  backgroundColor: TourVColors.field,
                  visualDensity: VisualDensity.compact,
                ),
              ]),
              Text([item.place.categoryName, ?item.place.provinceName].join(' · '), style: theme.textTheme.bodySmall),
              if (reason.isNotEmpty) ...[
                const SizedBox(height: TourVSpacing.xs),
                Row(key: const Key('recommend_reason'), children: [
                  const Icon(Icons.check_circle_outline, size: 14, color: TourVColors.primary),
                  const SizedBox(width: TourVSpacing.xs),
                  Expanded(child: Text(reason, style: theme.textTheme.bodySmall?.copyWith(color: TourVColors.ink))),
                ]),
              ],
              const SizedBox(height: TourVSpacing.s),
              // Điểm thành phần S1..S6 (để giải thích gợi ý)
              Row(children: [
                for (var i = 0; i < item.components.length && i < S.scoreParts.length; i++)
                  Expanded(
                    child: Padding(
                      padding: const EdgeInsets.symmetric(horizontal: 2),
                      child: Column(children: [
                        LinearProgressIndicator(value: item.components[i], minHeight: 4, backgroundColor: TourVColors.border),
                        const SizedBox(height: 2),
                        Text(S.scoreParts[i], style: const TextStyle(fontSize: 9), maxLines: 1, overflow: TextOverflow.ellipsis),
                      ]),
                    ),
                  ),
              ]),
              const SizedBox(height: TourVSpacing.s),
              Row(children: [
                OutlinedButton(
                  key: const Key('recommend_details'),
                  onPressed: () => context.push('/places/${item.place.id}'),
                  child: const Text(S.placeDetails),
                ),
                const SizedBox(width: TourVSpacing.xs),
                IconButton.outlined(
                  key: const Key('recommend_save'),
                  tooltip: S.saveToCollection,
                  onPressed: () => showSaveToCollectionSheet(context, ref, item.place.id),
                  icon: const Icon(Icons.bookmark_add_outlined, size: 20, color: TourVColors.primary),
                ),
                const SizedBox(width: TourVSpacing.xs),
                Expanded(
                  child: FilledButton(
                    key: const Key('recommend_add_to_itinerary'),
                    style: TourVTheme.compactFilled,
                    onPressed: () {
                      // Tab Lịch trình là tab đầu của Sổ tay (cùng DefaultTabController với tab Gợi ý).
                      final tabs = DefaultTabController.maybeOf(context);
                      final router = GoRouter.maybeOf(context);
                      showAddToItinerarySheet(context, ref, placeId: item.place.id, onOpenItineraries: () {
                        if (tabs != null) {
                          tabs.animateTo(0);
                        } else {
                          router?.go(Routes.journal);
                        }
                      });
                    },
                    child: const Text(S.addToItinerary, maxLines: 1, overflow: TextOverflow.ellipsis),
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

/// AI02: lịch trình nháp từ Llama; người dùng bỏ bớt điểm rồi lưu.
class AiItineraryScreen extends ConsumerStatefulWidget {
  const AiItineraryScreen({super.key});
  @override
  ConsumerState<AiItineraryScreen> createState() => _AiItineraryScreenState();
}

class _AiItineraryScreenState extends ConsumerState<AiItineraryScreen> {
  int? _provinceId;
  DateTime _start = addDays(DateTime.now(), 7);
  late DateTime _end = addDays(_start, 1);

  /// AI02 lập tối đa 7 ngày (ItineraryDraftService.MaxDays ở backend).
  static const _maxDays = 7;
  /// Số người tham gia: 1–20 (TripBudget.MaxPeople ở backend).
  static const _maxPeople = 20;
  int _people = 1;
  final _budget = TextEditingController();
  final _destination = TextEditingController();
  final _note = TextEditingController();
  String? _askedDestination;
  bool _askedNote = false;
  /// null = Kết hợp.
  String? _purpose;
  /// Gợi ý tên địa điểm khi gõ ô Nơi cụ thể / Ghi chú (chốt 12/12/2026): ô đang gợi ý, cụm đang gõ, kết quả.
  TextEditingController? _suggestFor;
  NoteFragment? _suggestFragment;
  List<PlaceSummary> _suggestions = const [];
  Timer? _suggestTimer;
  int _suggestRequest = 0;

  static const _purposes = [
    (null, S.purposeMixed, Icons.auto_awesome_mosaic_outlined),
    ('sightseeing', S.purposeSightseeing, Icons.photo_camera_outlined),
    ('food', S.purposeFood, Icons.restaurant_outlined),
    ('nature', S.purposeNature, Icons.forest_outlined),
    ('culture', S.purposeCulture, Icons.account_balance_outlined),
  ];
  ItineraryDraft? _draft;
  /// Mục lịch sử của bản nháp đang mở (để ghi lại các chỉnh sửa và việc lưu).
  String? _historyId;
  /// Lịch trình đã lưu từ bản nháp này (mở từ lịch sử).
  String? _savedItineraryId;
  bool _busy = false;
  String? _error;
  /// Thời tiết 5 ngày tới của bản nháp (ngày theo 'yyyy-MM-dd', điểm theo placeId); lấy lại sau mỗi lần sửa.
  ItineraryWeather? _draftWeather;
  Timer? _weatherTimer;
  int _weatherRequest = 0;

  static const _budgetPresets = [500000, 1000000, 2000000, 5000000];

  int? get _budgetValue => int.tryParse(_budget.text);

  @override
  void dispose() {
    _weatherTimer?.cancel();
    _suggestTimer?.cancel();
    _budget.dispose();
    _destination.dispose();
    _note.dispose();
    super.dispose();
  }

  /// Gõ xong 350 ms thì tìm cụm đang gõ trong địa điểm của tỉnh đã chọn (tối đa 5 gợi ý).
  void _onPlaceTyping(TextEditingController controller, {required bool wholeField}) {
    _suggestTimer?.cancel();
    final provinceId = _provinceId;
    final cursor = controller.selection.baseOffset;
    final fragment = provinceId == null ? null : noteFragmentAt(controller.text, cursor, wholeField: wholeField);
    if (fragment == null) {
      _clearSuggestions();
      return;
    }
    _suggestTimer = Timer(const Duration(milliseconds: 350), () async {
      final request = ++_suggestRequest;
      try {
        final page = await ref.read(placesRepositoryProvider).search(PlaceFilter(q: fragment.query, provinceId: provinceId), size: 5);
        if (!mounted || request != _suggestRequest) return;
        final typed = fragment.query.toLowerCase();
        final items = page.items.where((p) => p.name.toLowerCase() != typed).toList();
        setState(() {
          _suggestFor = controller;
          _suggestFragment = fragment;
          _suggestions = items;
        });
      } catch (_) {
        // Không có mạng hoặc lỗi tìm kiếm: chỉ không gợi ý, người dùng vẫn gõ bình thường.
        if (mounted && request == _suggestRequest) _clearSuggestions();
      }
    });
  }

  void _clearSuggestions() {
    _suggestRequest++;
    if (_suggestions.isEmpty && _suggestFor == null) return;
    setState(() {
      _suggestFor = null;
      _suggestFragment = null;
      _suggestions = const [];
    });
  }

  void _pickSuggestion(PlaceSummary place) {
    final controller = _suggestFor;
    final fragment = _suggestFragment;
    if (controller == null || fragment == null) return;
    final r = identical(controller, _destination)
        ? (text: place.name, cursor: place.name.length)
        : applyNoteSuggestion(controller.text, fragment, place.name);
    final max = identical(controller, _note) ? aiNoteMaxLength : 100;
    if (r.text.length > max) return;
    controller.value = TextEditingValue(text: r.text, selection: TextSelection.collapsed(offset: r.cursor));
    _clearSuggestions();
  }

  Widget _suggestionChips(TextEditingController controller) {
    if (!identical(_suggestFor, controller) || _suggestions.isEmpty) return const SizedBox.shrink();
    return Padding(
      padding: const EdgeInsets.only(top: 4),
      child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
        Text(S.placeSuggestTitle, style: Theme.of(context).textTheme.bodySmall),
        const SizedBox(height: 4),
        Wrap(spacing: 6, runSpacing: 6, children: [
          for (final p in _suggestions)
            ActionChip(
              key: Key('place_suggest_${p.id}'),
              avatar: const Icon(Icons.place_outlined, size: 18),
              label: Text('${p.name} · ${p.categoryName}'),
              onPressed: () => _pickSuggestion(p),
            ),
        ]),
      ]),
    );
  }

  Future<void> _create() async {
    final budget = _budgetValue;
    if (budget != null && budget < 50000) {
      setState(() => _error = S.budgetMin);
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
      _draft = null;
      _draftWeather = null;
      _historyId = null;
      _savedItineraryId = null;
      _askedDestination = _destination.text.trim().isEmpty ? null : _destination.text.trim();
      _askedNote = _note.text.trim().isNotEmpty;
    });
    try {
      final d = await ref.read(aiRepositoryProvider)
          .draft(
              provinceId: _provinceId!,
              start: _start,
              days: tripDayCount(_start, _end),
              budgetVnd: budget,
              destination: _askedDestination,
              note: _note.text,
              purpose: _purpose,
              peopleCount: _people);
      final provinces = ref.read(provincesProvider).value ?? const [];
      final request = DraftRequest(
        provinceId: _provinceId!,
        provinceName: provinces.where((p) => p.id == _provinceId).firstOrNull?.name ?? d.provinceName,
        start: _start,
        end: _end,
        purpose: _purpose,
        budget: budget,
        peopleCount: _people,
        destination: _askedDestination,
        note: _note.text.trim().isEmpty ? null : _note.text.trim(),
      );
      final historyId = await ref.read(draftHistoryProvider.notifier).add(request, d);
      if (mounted) {
        setState(() {
          _draft = d;
          _historyId = historyId;
        });
        _loadDraftWeather();
      }
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _save() async {
    setState(() => _busy = true);
    try {
      final id = await ref.read(aiRepositoryProvider).save(_draft!);
      ref.invalidate(itinerariesProvider);
      if (_historyId != null) await ref.read(draftHistoryProvider.notifier).update(_historyId!, _draft!, itineraryId: id);
      if (mounted) context.pushReplacement('/itineraries/$id');
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  /// Lấy thời tiết của bản nháp; sau khi sửa thì chờ một chút để gộp các lần sửa liên tiếp. Chỉ giữ kết quả mới nhất.
  void _loadDraftWeather({Duration delay = Duration.zero}) {
    _weatherTimer?.cancel();
    final d = _draft;
    if (d == null) return;
    _weatherTimer = Timer(delay, () async {
      final n = ++_weatherRequest;
      try {
        final w = await ref.read(aiRepositoryProvider).draftWeather(d);
        if (mounted && n == _weatherRequest && identical(d, _draft)) setState(() => _draftWeather = w);
      } on ApiException {
        // Thời tiết bản nháp là thông tin bổ trợ; lỗi mạng không làm gián đoạn chỉnh sửa.
      }
    });
  }

  /// Ghi lại bản nháp đã sửa (kéo-thả, chuyển ngày, bỏ điểm) vào lịch sử.
  void _edited() {
    setState(() {});
    _loadDraftWeather(delay: const Duration(milliseconds: 600));
    if (_historyId != null && _draft != null) ref.read(draftHistoryProvider.notifier).update(_historyId!, _draft!);
  }

  /// Mở lại một lượt trong lịch sử: điền lại form và hiện bản nháp.
  Future<void> _openHistory() async {
    final entry = await Navigator.of(context).push<DraftHistoryEntry>(MaterialPageRoute(builder: (_) => const DraftHistoryScreen()));
    if (entry == null || !mounted) return;
    final r = entry.request;
    final today = dateOnly(DateTime.now());
    // Chuyến đã qua: giữ số ngày, form bắt đầu từ hôm nay (bản nháp vẫn giữ ngày cũ cho tới khi tạo lại).
    final start = r.start.isBefore(today) ? today : r.start;
    setState(() {
      _provinceId = r.provinceId;
      _start = start;
      _end = addDays(start, r.days - 1);
      _purpose = r.purpose;
      _budget.text = r.budget?.toString() ?? '';
      _people = r.peopleCount;
      _destination.text = r.destination ?? '';
      _note.text = r.note ?? '';
      _askedDestination = r.destination;
      _askedNote = r.note != null;
      _draft = entry.draft;
      _draftWeather = null;
      _historyId = entry.id;
      _savedItineraryId = entry.itineraryId;
      _error = null;
    });
    _loadDraftWeather();
    ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text(S.aiHistoryRestored)));
  }

  @override
  Widget build(BuildContext context) {
    final provinces = ref.watch(provincesProvider).value ?? const [];
    final theme = Theme.of(context);
    final d = _draft;
    final historyCount = ref.watch(draftHistoryProvider).length;
    return Scaffold(
      appBar: AppBar(title: const Text(S.aiItinerary), actions: [
        IconButton(
          key: const Key('ai_history'),
          tooltip: S.aiHistory,
          onPressed: _busy ? null : _openHistory,
          icon: Badge(
            isLabelVisible: historyCount > 0,
            label: Text('$historyCount'),
            child: const Icon(Icons.history),
          ),
        ),
      ]),
      body: ListView(padding: const EdgeInsets.all(16), children: [
        const Text(S.aiIntro),
        const SizedBox(height: 12),
        DropdownButtonFormField<int>(
          key: ValueKey('ai_province_${provinces.any((p) => p.id == _provinceId) ? _provinceId : null}'),
          initialValue: provinces.any((p) => p.id == _provinceId) ? _provinceId : null,
          isExpanded: true,
          decoration: const InputDecoration(labelText: S.destination),
          items: [for (final p in provinces) DropdownMenuItem(value: p.id, child: Text(p.name))],
          onChanged: _busy ? null : (v) {
            _clearSuggestions();
            setState(() => _provinceId = v);
          },
        ),
        if (_provinceId != null) ...[
          const SizedBox(height: 12),
          TextField(
            key: const Key('ai_destination'),
            controller: _destination,
            enabled: !_busy,
            maxLength: 100,
            textCapitalization: TextCapitalization.sentences,
            decoration: const InputDecoration(
              labelText: S.specificPlace,
              hintText: S.specificPlaceHint,
              prefixIcon: Icon(Icons.place_outlined),
            ),
            onChanged: (_) => _onPlaceTyping(_destination, wholeField: true),
          ),
          _suggestionChips(_destination),
        ],
        const SizedBox(height: 12),
        TripDatesField(
          start: _start,
          end: _end,
          maxDays: _maxDays,
          firstDate: DateTime.now(),
          enabled: !_busy,
          onChanged: (s, e) => setState(() {
            _start = s;
            _end = e;
          }),
        ),
        const SizedBox(height: 12),
        Text(S.tripPurpose, style: theme.textTheme.labelLarge),
        const SizedBox(height: 6),
        Wrap(spacing: 6, runSpacing: 6, children: [
          for (final (value, label, icon) in _purposes)
            ChoiceChip(
              key: Key('ai_purpose_${value ?? 'mixed'}'),
              avatar: Icon(icon, size: 18),
              label: Text(label),
              selected: _purpose == value,
              onSelected: _busy ? null : (_) => setState(() => _purpose = value),
            ),
        ]),
        Padding(
          padding: const EdgeInsets.only(top: 4, left: 4),
          child: Text(S.purposeDayPlan(_purpose), style: theme.textTheme.bodySmall),
        ),
        const SizedBox(height: 12),
        Row(children: [
          const Icon(Icons.group_outlined),
          const SizedBox(width: 12),
          Expanded(child: Text(S.peopleCount, style: theme.textTheme.bodyLarge)),
          IconButton(
            key: const Key('ai_people_minus'),
            tooltip: S.peopleLess,
            onPressed: _busy || _people <= 1 ? null : () => setState(() => _people--),
            icon: const Icon(Icons.remove_circle_outline),
          ),
          Text(S.peopleCountValue(_people), key: const Key('ai_people'), style: theme.textTheme.titleSmall),
          IconButton(
            key: const Key('ai_people_plus'),
            tooltip: S.peopleMore,
            onPressed: _busy || _people >= _maxPeople ? null : () => setState(() => _people++),
            icon: const Icon(Icons.add_circle_outline),
          ),
        ]),
        const SizedBox(height: 4),
        TextField(
          key: const Key('ai_budget'),
          controller: _budget,
          enabled: !_busy,
          keyboardType: TextInputType.number,
          inputFormatters: [FilteringTextInputFormatter.digitsOnly, LengthLimitingTextInputFormatter(10)],
          decoration: InputDecoration(
            labelText: S.budget,
            hintText: S.budgetHint,
            prefixIcon: const Icon(Icons.payments_outlined),
            helperText: _budgetValue == null ? null : formatVnd(_budgetValue!),
          ),
          onChanged: (_) => setState(() {}),
        ),
        const SizedBox(height: 6),
        Wrap(spacing: 6, runSpacing: 6, children: [
          for (final v in _budgetPresets)
            ChoiceChip(
              label: Text(formatVnd(v)),
              selected: _budgetValue == v,
              onSelected: _busy ? null : (_) => setState(() => _budget.text = '$v'),
            ),
        ]),
        const SizedBox(height: 12),
        TextField(
          key: const Key('ai_note'),
          controller: _note,
          enabled: !_busy,
          maxLength: aiNoteMaxLength,
          minLines: 2,
          maxLines: 4,
          textCapitalization: TextCapitalization.sentences,
          decoration: const InputDecoration(
            labelText: S.aiNote,
            hintText: S.aiNoteHint,
            helperText: S.aiNoteHelper,
            helperMaxLines: 2,
            prefixIcon: Icon(Icons.edit_note_outlined),
            alignLabelWithHint: true,
          ),
          onChanged: (_) => _onPlaceTyping(_note, wholeField: false),
        ),
        _suggestionChips(_note),
        const SizedBox(height: 12),
        FilledButton.icon(
          key: const Key('create_ai_itinerary'),
          onPressed: _busy || _provinceId == null ? null : _create,
          icon: const Icon(Icons.auto_awesome),
          label: const Text(S.createWithAi),
        ),
        if (_busy && d == null) ...[
          const SizedBox(height: 24),
          const Center(child: CircularProgressIndicator()),
          const SizedBox(height: 8),
          const Text(S.aiWorking, textAlign: TextAlign.center),
        ],
        if (_error != null) Padding(padding: const EdgeInsets.all(16), child: Text(_error!, style: const TextStyle(color: TourVColors.danger))),
        if (d != null) ...[
          const Divider(height: 32),
          Text(d.title, style: theme.textTheme.titleLarge),
          if (d.summary != null) Padding(padding: const EdgeInsets.only(top: 4), child: Text(d.summary!)),
          Text(S.aiMeta(d.model, d.attempts, d.latencyMs / 1000), style: theme.textTheme.labelSmall),
          if (d.removed > 0) Text(S.aiRemoved(d.removed), style: theme.textTheme.labelSmall),
          if (d.focusPlace != null)
            Padding(padding: const EdgeInsets.only(top: 4), child: Text(S.aiFocusIncluded(d.focusPlace!)))
          else if (_askedDestination != null)
            Padding(padding: const EdgeInsets.only(top: 4), child: Text(S.aiFocusNotFound(_askedDestination!))),
          if (d.notePlaces.isNotEmpty)
            Padding(
              padding: const EdgeInsets.only(top: 4),
              child: Text(S.aiNotePlaces([for (final n in d.notePlaces) S.aiNotePlace(n.name, n.day)].join(', '))),
            )
          else if (_askedNote)
            const Padding(padding: EdgeInsets.only(top: 4), child: Text(S.aiNoteNoPlace)),
          const SizedBox(height: 8),
          DraftCostCard(days: d.days, budget: d.cost?.budget, people: d.cost?.peopleCount ?? 1),
          const SizedBox(height: 8),
          DraftMapCard(days: d.days),
          const SizedBox(height: 8),
          Text(S.aiReorderHint, style: theme.textTheme.labelSmall),
          DraftDaysEditor(days: d.days, onChanged: _edited, weather: _draftWeather),
          const SizedBox(height: 8),
          Text(S.aiDisclaimer, style: theme.textTheme.labelSmall),
          const SizedBox(height: 12),
          if (_savedItineraryId != null) ...[
            OutlinedButton.icon(
              key: const Key('ai_open_saved'),
              onPressed: () => context.push('/itineraries/$_savedItineraryId'),
              icon: const Icon(Icons.check_circle_outline),
              label: const Text(S.aiHistoryOpenSaved),
            ),
            const SizedBox(height: 8),
          ],
          FilledButton.icon(
            onPressed: _busy ? null : _save,
            icon: const Icon(Icons.save_alt),
            label: const Text(S.saveAsItinerary),
          ),
        ],
      ]),
    );
  }
}

/// Bản đồ của bản nháp: chọn ngày, thấy các điểm của ngày đó (vừa khung). Theo thứ tự và giờ hiện tại của bản nháp.
class DraftMapCard extends StatefulWidget {
  const DraftMapCard({super.key, required this.days});
  final List<DraftDay> days;

  @override
  State<DraftMapCard> createState() => _DraftMapCardState();
}

class _DraftMapCardState extends State<DraftMapCard> {
  int _day = 1;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final day = widget.days.firstWhere((d) => d.day == _day, orElse: () => widget.days.first);
    final pins = [
      for (final (i, item) in day.items.indexed)
        MapPin(
          id: item.placeId,
          point: LatLng(item.latitude, item.longitude),
          title: '${i + 1}. ${item.name}',
          subtitle: '${item.time} · ${item.categoryName}',
          onOpen: () => context.push('/places/${item.placeId}'),
        ),
    ];
    return Card(
      key: const Key('draft_map'),
      margin: EdgeInsets.zero,
      clipBehavior: Clip.antiAlias,
      child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(12, 10, 12, 4),
          child: Row(children: [
            const Icon(Icons.map_outlined, size: 18),
            const SizedBox(width: 6),
            Text(S.aiDraftMap, style: theme.textTheme.titleSmall),
          ]),
        ),
        SingleChildScrollView(
          scrollDirection: Axis.horizontal,
          padding: const EdgeInsets.symmetric(horizontal: 12),
          child: Row(children: [
            for (final d in widget.days)
              Padding(
                padding: const EdgeInsets.only(right: 6),
                child: ChoiceChip(
                  key: Key('draft_map_day_${d.day}'),
                  label: Text('${S.dayLabel(d.day)} · ${d.km.toStringAsFixed(1)} km'),
                  selected: d.day == day.day,
                  onSelected: (_) => setState(() => _day = d.day),
                ),
              ),
          ]),
        ),
        const SizedBox(height: 6),
        SizedBox(
          height: 240,
          // Re-fit when the day, its places or their order change.
          child: PinsMap(key: ValueKey('${day.day}-${day.items.map((i) => i.placeId).join(',')}'), pins: pins),
        ),
        Padding(padding: const EdgeInsets.all(8), child: Text(S.aiDraftMapHint, style: theme.textTheme.labelSmall)),
      ]),
    );
  }
}

/// Độ dài tối đa của ô Ghi chú (TripNote.MaxLength ở backend).
const aiNoteMaxLength = 300;

/// Các ngày của bản nháp AI02: kéo ≡ để đổi thứ tự trong ngày, menu ⋮ để chuyển điểm sang ngày khác hoặc bỏ điểm.
/// Sau mỗi thay đổi, giờ đến và số km của ngày được ước tính lại.
class DraftDaysEditor extends StatelessWidget {
  const DraftDaysEditor({super.key, required this.days, required this.onChanged, this.weather});
  final List<DraftDay> days;
  final VoidCallback onChanged;
  /// Thời tiết 5 ngày tới (ItineraryWeather.fromPreview); null khi chưa có hoặc ngoài 5 ngày tới.
  final ItineraryWeather? weather;

  void _move(DraftDay from, DraftItem item, int toDay) {
    from.items.remove(item);
    from.retime();
    if (toDay > 0) {
      final target = days.firstWhere((x) => x.day == toDay);
      target.items.add(item);
      target.retime();
    }
    onChanged();
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
      for (final day in days) ...[
        const SizedBox(height: 12),
        Text('${S.dayLabel(day.day)} · ${day.date.day}/${day.date.month} · ${day.km.toStringAsFixed(1)} km',
            key: Key('draft_day_${day.day}'), style: theme.textTheme.titleSmall),
        if (day.items.isEmpty)
          Padding(padding: const EdgeInsets.symmetric(vertical: 8), child: Text(S.aiDayEmpty, style: theme.textTheme.bodySmall))
        else
          ReorderableListView(
            shrinkWrap: true,
            physics: const NeverScrollableScrollPhysics(),
            buildDefaultDragHandles: false,
            onReorderItem: (from, to) {
              final moved = day.items.removeAt(from);
              day.items.insert(to, moved);
              day.retime();
              onChanged();
            },
            children: [
              for (final (index, item) in day.items.indexed)
                ListTile(
                  key: ObjectKey(item),
                  contentPadding: EdgeInsets.zero,
                  leading: CircleAvatar(backgroundColor: TourVColors.field, child: Text(item.time, style: const TextStyle(fontSize: 11))),
                  title: Text(item.name),
                  subtitle: Column(crossAxisAlignment: CrossAxisAlignment.start, mainAxisSize: MainAxisSize.min, children: [
                    Text([
                      item.categoryName,
                      if (item.referencePrice != null) '~${formatVnd(item.referencePrice!)}',
                      ?item.note,
                    ].join(' · ')),
                    ItemWeatherLines(weather: weather?.days[weatherDayKey(day.date)]?.items[item.placeId]),
                  ]),
                  trailing: Row(mainAxisSize: MainAxisSize.min, children: [
                    PopupMenuButton<int>(
                      key: Key('draft_item_menu_${item.placeId}'),
                      tooltip: S.aiItemMenu,
                      onSelected: (toDay) => _move(day, item, toDay),
                      itemBuilder: (_) => [
                        for (final other in days)
                          if (other.day != day.day) PopupMenuItem(value: other.day, child: Text(S.aiMoveToDay(other.day))),
                        const PopupMenuItem(value: 0, child: Text(S.aiRemoveItem)),
                      ],
                    ),
                    ReorderableDragStartListener(
                      index: index,
                      child: const Padding(padding: EdgeInsets.all(8), child: Icon(Icons.drag_handle, semanticLabel: S.aiDragToReorder)),
                    ),
                  ]),
                  onTap: () => context.push('/places/${item.placeId}'),
                ),
            ],
          ),
      ],
    ]);
  }
}

/// Chi phí tham khảo của bản nháp: cộng giá trung vị cộng đồng (theo đầu người) của các địa điểm còn lại, nhân số người
/// (tính lại khi người dùng bỏ bớt địa điểm). AI không tự đoán tổng tiền.
class DraftCostCard extends StatelessWidget {
  const DraftCostCard({super.key, required this.days, this.budget, this.people = 1});
  final List<DraftDay> days;
  final int? budget;
  final int people;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final items = days.expand((d) => d.items).toList();
    final perPerson = items.fold<int>(0, (sum, i) => sum + (i.referencePrice ?? 0));
    final total = perPerson * people;
    final unpriced = items.where((i) => i.referencePrice == null).length;
    final limit = budget;
    final over = limit != null && total > limit;
    final color = over ? TourVColors.danger : TourVColors.darkAccent;
    return Container(
      key: const Key('ai_cost'),
      width: double.infinity,
      padding: const EdgeInsets.all(12),
      decoration: BoxDecoration(
        color: over ? TourVColors.danger.withValues(alpha: 0.07) : TourVColors.field,
        borderRadius: BorderRadius.circular(12),
      ),
      child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
        Row(children: [
          Icon(Icons.payments_outlined, color: color),
          const SizedBox(width: 8),
          Expanded(
            child: Text(
              S.costEstimate(formatVnd(perPerson), people, formatVnd(total)),
              style: theme.textTheme.titleSmall?.copyWith(color: color, fontWeight: FontWeight.w700),
            ),
          ),
        ]),
        if (limit != null) Padding(padding: const EdgeInsets.only(top: 4), child: Text(S.costBudget(formatVnd(limit)))),
        if (over) const Padding(padding: EdgeInsets.only(top: 4), child: Text(S.overBudget, style: TextStyle(color: TourVColors.danger))),
        if (unpriced > 0) Padding(padding: const EdgeInsets.only(top: 4), child: Text(S.unpricedItems(unpriced), style: theme.textTheme.bodySmall)),
        Padding(
          padding: const EdgeInsets.only(top: 4),
          child: Text(S.costExplain, style: theme.textTheme.labelSmall?.copyWith(color: Colors.grey.shade700)),
        ),
      ]),
    );
  }
}
