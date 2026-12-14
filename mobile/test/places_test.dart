import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/core/theme/app_theme.dart';
import 'package:tourv_mobile/features/places/presentation/screens/place_detail_screen.dart';
import 'package:tourv_mobile/features/places/domain/place_models.dart';
import 'package:tourv_mobile/features/places/presentation/widgets/place_widgets.dart';
import 'package:tourv_mobile/features/places/presentation/widgets/places_map.dart';
import 'package:tourv_mobile/features/places/presentation/widgets/review_widgets.dart';

void main() {
  group('PlaceFilter (DD01)', () {
    test('empty filter only sends paging', () {
      expect(const PlaceFilter().toQuery(), {'page': 1, 'size': 20});
      expect(const PlaceFilter().isEmpty, isTrue);
    });

    test('radius is sent only together with a position', () {
      final f = const PlaceFilter(q: '  cho ben thanh ', categoryId: 3)
          .copyWith(near: () => (lat: 10.77, lng: 106.7, radiusKm: 5));
      expect(f.toQuery(page: 2), {
        'q': 'cho ben thanh',
        'categoryId': 3,
        'lat': 10.77,
        'lng': 106.7,
        'radiusKm': 5,
        'page': 2,
        'size': 20,
      });
      final off = f.copyWith(near: () => null);
      expect(off.nearMe, isFalse);
      expect(off.toQuery().containsKey('radiusKm'), isFalse);
      expect(off.categoryId, 3, reason: 'other filters are kept');
    });

    test('typing a keyword searches the whole country: the near-me radius is dropped, other filters kept', () {
      final near = const PlaceFilter(categoryId: 3, provinceId: 79).copyWith(near: () => (lat: 10.77, lng: 106.7, radiusKm: 5));
      final typed = near.withKeyword('Đồi Cù');
      expect(typed.nearMe, isFalse);
      expect(typed.toQuery(), {'q': 'Đồi Cù', 'provinceId': 79, 'categoryId': 3, 'page': 1, 'size': 20});
      expect(near.withKeyword('  ').nearMe, isTrue, reason: 'an empty keyword changes nothing else');
    });

    test('copyWith can clear a province', () {
      final f = const PlaceFilter(provinceId: 79).copyWith(provinceId: () => null);
      expect(f.provinceId, isNull);
    });
  });

  group('Map search (DD02)', () {
    PlaceMarker at(String id, double lat, double lng) =>
        PlaceMarker(id: id, name: id, categoryId: 1, latitude: lat, longitude: lng, rating: 4);

    test('the camera fits all results of a search', () {
      final b = resultBounds([at('a', 10.77, 106.70), at('b', 16.05, 108.22), at('c', 11.94, 108.44)])!;
      expect(b.south, 10.77);
      expect(b.west, 106.70);
      expect(b.north, 16.05);
      expect(b.east, 108.44);
    });

    test('a single result or results at the same spot zoom to that place', () {
      expect(resultBounds([]), isNull);
      expect(resultBounds([at('a', 10.7725, 106.6980)]), isNull);
      expect(resultBounds([at('a', 10.7725, 106.6980), at('b', 10.7730, 106.6985)]), isNull);
    });
  });

  group('JSON from the API', () {
    test('place detail with opening hours, reviews and distribution', () {
      final d = PlaceDetail.fromJson({
        'id': 'p1',
        'name': 'Chợ Bến Thành',
        'description': null,
        'address': 'Lê Lợi',
        'latitude': 10.7725,
        'longitude': 106.698,
        'categoryId': 1,
        'categoryName': 'Tham quan',
        'provinceId': 79,
        'provinceName': 'TP. Hồ Chí Minh',
        'isOutdoor': false,
        'openingHours': {
          'text': 'Mo-Su 07:00-17:00',
          'alwaysOpen': false,
          'days': [
            {'dayOfWeek': 1, 'ranges': ['07:00-17:00'], 'isToday': true},
          ],
          'isOpenNow': true,
        },
        'images': [
          {'id': 'i1', 'url': 'https://example.com/a.jpg', 'attribution': 'Wikimedia Commons', 'sourceUrl': null},
        ],
        'tags': [
          {'id': 8, 'code': 'heritage', 'name': 'Di tích lịch sử'},
        ],
        'rating': 4.2,
        'ratingAverage': 4.5,
        'ratingCount': 2,
        'ratingDistribution': [0, 0, 0, 1, 1],
        'myReview': null,
        'latestReviews': [
          {
            'id': 'r1',
            'userId': 'u1',
            'userName': 'Lan',
            'userAvatarUrl': null,
            'rating': 5,
            'content': 'Đẹp',
            'createdAt': '2026-11-22T00:31:43.55Z',
            'updatedAt': '2026-11-22T00:31:43.55Z',
            'isMine': false,
          },
        ],
        'source': 'osm',
      });
      expect(d.openingHours!.isOpenNow, isTrue);
      expect(d.openingHours!.days.single.isToday, isTrue);
      expect(d.images.single.attribution, 'Wikimedia Commons');
      expect(d.ratingDistribution, [0, 0, 0, 1, 1]);
      expect(d.latestReviews.single.createdAt.isUtc, isTrue);
    });

    test('search page', () {
      final page = PlacePage.fromJson({
        'items': [
          {
            'id': 'a', 'name': 'A', 'categoryId': 3, 'categoryName': 'Cà phê', 'provinceId': 79,
            'provinceName': 'TP. Hồ Chí Minh', 'address': null, 'latitude': 10, 'longitude': 106,
            'rating': 3.5, 'ratingCount': 0, 'thumbnailUrl': null, 'distanceKm': 0.07,
          },
        ],
        'page': 1,
        'size': 20,
        'total': 1,
        'hasMore': false,
      });
      expect(page.items.single.distanceKm, 0.07);
      expect(page.hasMore, isFalse);
    });

    test('5-day weather with rain volume and humidity', () {
      final w = Weather.fromJson({
        'now': {'time': '2026-11-29T03:00:00Z', 'temperature': 31, 'description': 'mây rải rác', 'icon': '03d', 'rainChance': 0.1, 'humidity': 70},
        'days': [
          {'date': '2026-11-29', 'minTemperature': 25, 'maxTemperature': 32, 'description': 'mưa nhẹ', 'icon': '10d', 'rainChance': 0.6, 'humidity': 78, 'rainMm': 3.6},
        ],
        'fetchedAt': '2026-11-29T03:10:00Z',
      });
      expect(w.days.single.humidity, 78);
      expect(w.days.single.rainMm, 3.6);
    });
  });

  group('Vietnamese formatting', () {
    test('distance', () {
      expect(S.distance(0.07), '70 m');
      expect(S.distance(2.345), '2.3 km');
    });
    test('rating count', () {
      expect(S.ratingCount(0), 'Chưa có đánh giá');
      expect(S.ratingCount(12), '12 đánh giá');
    });
    test('rain volume and humidity', () {
      expect(S.rainAmount(0), '0 mm');
      expect(S.rainAmount(3.6), '3,6 mm');
      expect(S.rainAmount(12.04), '12 mm');
      expect(S.humidity(77.6), 'Độ ẩm 78%');
    });
  });

  testWidgets('place card shows name, category, province, rating and distance', (tester) async {
    var tapped = false;
    await tester.pumpWidget(MaterialApp(
      home: Scaffold(
        body: PlaceCard(
          place: const PlaceSummary(
            id: 'a',
            name: 'Nhà thờ Đức Bà',
            categoryId: 6,
            categoryName: 'Văn hóa – Lịch sử',
            provinceName: 'TP. Hồ Chí Minh',
            latitude: 10.78,
            longitude: 106.7,
            rating: 4.3,
            ratingCount: 12,
            distanceKm: 0.8,
          ),
          onTap: () => tapped = true,
        ),
      ),
    ));
    expect(find.text('Nhà thờ Đức Bà'), findsOneWidget);
    expect(find.text('Văn hóa – Lịch sử · TP. Hồ Chí Minh'), findsOneWidget);
    expect(find.text('4.3'), findsOneWidget);
    expect(find.text('800 m'), findsOneWidget);
    await tester.tap(find.byType(PlaceCard));
    expect(tapped, isTrue);
  });

  testWidgets('weather day cards fit rain chance, rain volume and humidity without overflow', (tester) async {
    WeatherDay day(int d, double mm) => WeatherDay(
        date: DateTime(2026, 11, d), min: 25, max: 33, description: 'mưa nhẹ', icon: '10d', rainChance: 0.6, humidity: 81, rainMm: mm);
    // normal text size, then the large text size some users set in Android settings
    for (final scale in [1.0, 1.5]) {
      await tester.pumpWidget(MaterialApp(
        theme: TourVTheme.light,
        home: Builder(
          builder: (context) => MediaQuery(
            data: MediaQuery.of(context).copyWith(textScaler: TextScaler.linear(scale)),
            child: Scaffold(body: WeatherDaysRow(days: [day(29, 3.6), day(30, 0), day(1, 12.4)])),
          ),
        ),
      ));
      expect(tester.takeException(), isNull, reason: 'text scale $scale');
      expect(find.text('Hôm nay'), findsOneWidget);
      expect(find.text('3,6 mm'), findsOneWidget);
      expect(find.text('0 mm'), findsOneWidget);
      expect(find.text('Độ ẩm 81%'), findsNWidgets(3));
    }
  });

  testWidgets('rating summary scales bars to the largest group', (tester) async {
    await tester.pumpWidget(const MaterialApp(
      home: Scaffold(body: RatingSummary(rating: 4.0, count: 3, distribution: [0, 0, 1, 0, 2])),
    ));
    final bars = tester.widgetList<LinearProgressIndicator>(find.byType(LinearProgressIndicator)).toList();
    // rows are 5★..1★
    expect(bars.first.value, 1.0);
    expect(bars[2].value, 0.5);
    expect(find.text('3 đánh giá'), findsOneWidget);
  });
}
