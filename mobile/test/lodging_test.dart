import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/features/trips/data/trips_repository.dart';
import 'package:tourv_mobile/features/trips/presentation/screens/itinerary_lodging_screen.dart';

/// LT01: gợi ý chỗ ở gần lịch trình, xếp từ dữ liệu cộng đồng.
void main() {
  // Same shape as GET /api/v1/itineraries/{id}/lodging
  Map<String, dynamic> json(int? maxPrice) => {
        'maxPrice': maxPrice,
        'days': [
          {
            'dayNumber': 1,
            'date': '2026-12-10',
            'hasStops': true,
            'places': [
              {
                'placeId': 'good', 'name': 'Khách Sạn Được Khen', 'address': '12 Trần Phú', 'thumbnailUrl': null, 'distanceKm': 1.2,
                'rating': 4.6, 'ratingCount': 40, 'roomPrice': 820000, 'postCount': 3,
              },
              if (maxPrice == null)
                {
                  'placeId': 'resort', 'name': 'Resort Giá Cao', 'address': null, 'thumbnailUrl': null, 'distanceKm': 0.4,
                  'rating': 3.9, 'ratingCount': 30, 'roomPrice': 2500000, 'postCount': 0,
                },
              {
                'placeId': 'new', 'name': 'Nhà Nghỉ Mới', 'address': null, 'thumbnailUrl': null, 'distanceKm': 0.08,
                'rating': null, 'ratingCount': 0, 'roomPrice': null, 'postCount': 0,
              },
            ],
          },
          {'dayNumber': 2, 'date': '2026-12-11', 'hasStops': false, 'places': []},
          {'dayNumber': 3, 'date': '2026-12-12', 'hasStops': true, 'places': []},
        ],
      };

  test('JSON: rating and room price may be missing', () {
    final l = ItineraryLodging.fromJson(json(null));
    expect(l.days, hasLength(3));
    final first = l.days[0].places[0];
    expect(first.roomPrice, 820000);
    expect(first.rating, 4.6);
    expect(first.postCount, 3);
    final unknown = l.days[0].places.last;
    expect(unknown.rating, isNull);
    expect(unknown.roomPrice, isNull);
    expect(l.days[1].hasStops, isFalse);
  });

  testWidgets('shows each day, community facts and filters by room price', (tester) async {
    final asked = <int?>[];
    final list = find.byWidgetPredicate((w) => w is Scrollable && w.axisDirection == AxisDirection.down);
    await tester.pumpWidget(ProviderScope(
      overrides: [
        itineraryLodgingProvider.overrideWith((ref, arg) async {
          asked.add(arg.maxPrice);
          return ItineraryLodging.fromJson(json(arg.maxPrice));
        }),
      ],
      child: const MaterialApp(home: ItineraryLodgingScreen(id: 'it1')),
    ));
    await tester.pumpAndSettle();

    expect(find.text(S.lodgingDay(1, '10/12/2026')), findsOneWidget);
    expect(find.text('Khách Sạn Được Khen'), findsOneWidget);
    expect(find.text(S.lodgingRoomPrice('820.000 đ')), findsOneWidget);
    expect(find.text(S.lodgingPosts(3)), findsOneWidget);
    expect(find.text(S.lodgingFromCentre('1.2 km')), findsOneWidget);
    expect(find.text('Resort Giá Cao'), findsOneWidget);
    expect(find.text(S.lodgingNoPrice), findsOneWidget, reason: 'no room price yet');
    expect(find.text(S.ratingCount(0)), findsOneWidget, reason: 'no reviews yet');

    await tester.scrollUntilVisible(find.text(S.lodgingNoneNearby), 200, scrollable: list);
    expect(find.text(S.lodgingDayNoStops), findsOneWidget);
    expect(find.text(S.lodgingNoneNearby), findsOneWidget);

    await tester.scrollUntilVisible(find.byKey(const Key('lodging_price_1000000')), -200, scrollable: list);
    await tester.tap(find.byKey(const Key('lodging_price_1000000')));
    await tester.pumpAndSettle();
    expect(asked, [null, 1000000]);
    expect(find.text('Resort Giá Cao'), findsNothing);
    expect(find.text('Khách Sạn Được Khen'), findsOneWidget);
  });

  // Chốt 09/12/2026: không có giá cộng đồng lẫn ước tính khu vực → khoảng giá tham khảo mặc định, ghi rõ "Giá tham khảo".
  testWidgets('a place without any price shows the default reference price with its source', (tester) async {
    Future<void> pump(Map<String, dynamic> j) => tester.pumpWidget(MaterialApp(
        home: Scaffold(body: LodgingCard(place: LodgingSuggestion.fromJson(j), onTap: () {}))));
    final base = <String, dynamic>{
      'placeId': 'p', 'name': 'Homestay Bản', 'address': null, 'thumbnailUrl': null, 'distanceKm': 0.5,
      'rating': null, 'ratingCount': 0, 'roomPrice': null, 'postCount': 0,
      'defaultRoomPriceMin': 300000, 'defaultRoomPriceMax': 700000, 'defaultPriceSource': 'Khảo sát',
    };

    await pump(base);
    final price = tester.widget<Text>(find.byKey(const Key('lodging_room_price_p'))).data!;
    expect(price, startsWith('Giá tham khảo'));
    expect(price, contains('/đêm'));
    expect(find.text(S.lodgingDefaultPriceNote('Khảo sát')), findsOneWidget);

    // A community price or an area estimate always wins over the default.
    await pump({...base, 'roomPriceEstimate': 450000});
    expect(tester.widget<Text>(find.byKey(const Key('lodging_room_price_p'))).data, startsWith('Ước tính'));
    expect(find.textContaining('Theo loại chỗ ở'), findsNothing);

    await pump({...base, 'defaultRoomPriceMin': null, 'defaultRoomPriceMax': null});
    expect(find.text(S.lodgingNoPrice), findsOneWidget);
  });
}
