import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/core/location/location_service.dart';
import 'package:tourv_mobile/features/ai/ai_screens.dart';
import 'package:tourv_mobile/features/places/domain/place_models.dart';
import 'package:tourv_mobile/features/places/presentation/providers/places_providers.dart';

class _Location extends LocationService {
  _Location(this.pos);
  final ({double lat, double lng})? pos;
  @override
  Future<({double lat, double lng})?> currentIfAllowed() async => pos;
  @override
  Future<({double lat, double lng})> current() async => pos ?? (throw LocationException(S.locationDenied));
}

/// Ghi lại mỗi lần gọi gợi ý (không gọi mạng).
class _Repo extends AiRepository {
  _Repo() : super(Dio());
  final calls = <String>[];
  @override
  Future<List<Recommendation>> recommendations(
      {double? lat, double? lng, double radiusKm = 20, int? provinceId, String? categoryCode}) async {
    calls.add(lat != null ? 'gps:$categoryCode' : 'province:$provinceId:$categoryCode');
    return [
      Recommendation.fromJson({
        'place': {
          'id': 'p1', 'name': 'Đồi chè', 'categoryId': 5, 'categoryName': 'Thiên nhiên', 'provinceName': 'Sơn La',
          'latitude': 20.9, 'longitude': 104.6, 'rating': 4.66, 'ratingCount': 8, 'distanceKm': lat != null ? 3.24 : null,
        },
        'score': 0.7,
        'components': {'s1Interest': 0.5, 's2Distance': 0.8, 's3Quality': 0.9, 's4Popularity': 0.2, 's5Social': 0, 's6Season': 0},
        'reasons': <String>[],
      }),
    ];
  }
}

const _provinces = [Province(id: 14, name: 'Sơn La'), Province(id: 79, name: 'TP. Hồ Chí Minh')];
const _seasons = [
  InSeasonProvince(provinceId: 14, provinceName: 'Sơn La', seasonName: 'Mùa hoa mận', verified: true),
  InSeasonProvince(provinceId: 79, provinceName: 'TP. Hồ Chí Minh', seasonName: 'Mùa khô', verified: false),
];

Future<_Repo> _pump(WidgetTester tester, {({double lat, double lng})? gps}) async {
  final repo = _Repo();
  await tester.pumpWidget(ProviderScope(
    overrides: [
      provincesProvider.overrideWith((ref) async => _provinces),
      inSeasonProvincesProvider.overrideWith((ref) async => _seasons),
      locationServiceProvider.overrideWithValue(_Location(gps)),
      aiRepositoryProvider.overrideWithValue(repo),
    ],
    child: const MaterialApp(
      home: DefaultTabController(
        length: 2,
        child: Scaffold(
          appBar: TabBar(tabs: [Tab(text: S.tabRecommendations), Tab(text: 'Khác')]),
          body: TabBarView(children: [RecommendationsView(), Center(child: Text('tab khác'))]),
        ),
      ),
    ),
  ));
  await tester.pumpAndSettle();
  return repo;
}

/// AI01 tab "Gợi ý" trong Sổ tay (chốt 13/12/2026): tự tải, không có nút "Gợi ý cho bạn".
void main() {
  testWidgets('loads around me at once when GPS is allowed, scope order is Quanh tôi, Theo tỉnh, Vùng bản đồ', (tester) async {
    final repo = await _pump(tester, gps: (lat: 10.77, lng: 106.7));

    expect(find.byType(AppBar), findsNothing, reason: 'the tab has no app bar of its own');
    expect(find.byKey(const Key('load_recommendations')), findsNothing);
    expect(repo.calls, ['gps:null']);
    expect(find.text(S.recommendAroundMeHint), findsOneWidget);
    expect(find.text('Hợp sở thích Thiên nhiên • 4,7★ • Cách 3,2 km'), findsOneWidget);
    expect(find.byKey(const Key('recommend_save')), findsOneWidget);
    expect(find.text(S.addToItinerary), findsOneWidget);

    final x = [S.aroundMe, S.byProvinceShort, S.mapArea].map((t) => tester.getCenter(find.text(t)).dx).toList();
    expect(x[0] < x[1] && x[1] < x[2], isTrue);

    // chip loại tải lại ngay với mã danh mục
    await tester.tap(find.byKey(const Key('recommend_chip_cafe')));
    await tester.pumpAndSettle();
    expect(repo.calls.last, 'gps:cafe');
  });

  testWidgets('without GPS uses the first in-season province; tapping the strip and the map scope', (tester) async {
    final repo = await _pump(tester);

    expect(find.text(S.inSeasonThisMonth), findsOneWidget);
    expect(repo.calls, ['province:14:null']);
    expect(find.text(S.recommendNoGpsHint), findsOneWidget);

    await tester.tap(find.text('Mùa khô'));
    await tester.pumpAndSettle();
    expect(repo.calls.last, 'province:79:null');

    await tester.tap(find.text(S.mapArea));
    await tester.pumpAndSettle();
    expect(find.text(S.openMapToPick), findsOneWidget, reason: 'no map area yet: a button opens the map');
    expect(repo.calls, hasLength(2), reason: 'nothing to load without a map area');

    // đổi tab rồi quay lại vẫn giữ lựa chọn
    await tester.tap(find.text('Khác'));
    await tester.pumpAndSettle();
    await tester.tap(find.text(S.tabRecommendations));
    await tester.pumpAndSettle();
    expect(find.text(S.openMapToPick), findsOneWidget);
  });
}
