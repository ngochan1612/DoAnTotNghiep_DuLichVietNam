import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/features/ai/ai_screens.dart';

void main() {
  test('recommendation keeps all six score components in order S1..S6', () {
    final r = Recommendation.fromJson({
      'place': {
        'id': 'p', 'name': 'Bãi Sao', 'categoryId': 5, 'categoryName': 'Thiên nhiên', 'provinceName': 'An Giang',
        'latitude': 10.05, 'longitude': 104.03, 'rating': 4.2, 'ratingCount': 3, 'distanceKm': 1.2,
      },
      'score': 0.71,
      'components': {'s1Interest': 0.5, 's2Distance': 0.9, 's3Quality': 0.84, 's4Popularity': 1, 's5Social': 0.25, 's6Season': 1},
      'reasons': ['Hợp sở thích: Biển', 'Cách bạn 1.2 km', 'Đang vào mùa khô'],
    });
    expect(r.components, [0.5, 0.9, 0.84, 1.0, 0.25, 1.0]);
    expect(r.reasons.first, startsWith('Hợp sở thích'));
    expect(r.place.distanceKm, 1.2);
  });

  testWidgets('recommendation card displays all six score bars including S6 season', (tester) async {
    final r = Recommendation.fromJson({
      'place': {
        'id': 'p', 'name': 'Bãi Sao', 'categoryId': 5, 'categoryName': 'Thiên nhiên', 'provinceName': 'An Giang',
        'latitude': 10.05, 'longitude': 104.03, 'rating': 4.2, 'ratingCount': 3, 'distanceKm': 1.2,
      },
      'score': 0.81,
      'contributions': {'s1Interest': 0.15, 's2Distance': 0.20, 's3Quality': 0.17, 's4Popularity': 0.10, 's5Social': 0.09, 's6Season': 0.10},
      'demoSignals': {'reviews': true, 'posts': true},
      'components': {'s1Interest': 0.5, 's2Distance': 0.9, 's3Quality': 0.84, 's4Popularity': 1, 's5Social': 0.25, 's6Season': 1},
      'reasons': ['Hợp sở thích: Biển', 'Đang vào mùa khô'],
    });
    await tester.pumpWidget(ProviderScope(child: MaterialApp(home: Scaffold(body: SingleChildScrollView(child: RecommendationCard(item: r))))));
    expect(find.byType(LinearProgressIndicator), findsNWidgets(6));
    for (final label in S.scoreParts) {
      expect(find.text(label), findsOneWidget);
    }
    expect(tester.takeException(), isNull);
    await tester.tap(find.text('Phù hợp 81/100'));
    await tester.pumpAndSettle();
    expect(find.text('20,00 điểm'), findsOneWidget);
    expect(find.textContaining('có đánh giá, bài viết từ tài khoản mô phỏng'), findsOneWidget);
  });

  test('AI draft toJson recomputes cost after editing items', () {
    final d = ItineraryDraft.fromJson({
      'title': 'Huế 1 ngày',
      'provinceId': 46,
      'provinceName': 'Huế',
      'startDate': '2026-12-10',
      'days': [
        {
          'day': 1,
          'date': '2026-12-10',
          'km': 3.4,
          'items': [
            {'placeId': 'a', 'name': 'Đại Nội', 'categoryName': 'Văn hóa – Lịch sử', 'time': '08:00:00', 'referencePrice': 100000},
            {'placeId': 'b', 'name': 'Quán ăn', 'categoryName': 'Ẩm thực', 'time': '11:30:00', 'referencePrice': 150000},
          ],
        },
      ],
      'meta': {'model': 'gemini-3.5-flash-lite', 'attempts': 1, 'latencyMs': 1200, 'removed': 0, 'kmSaved': 0},
      'cost': {
        'budget': 200000,
        'estimatedTotal': 250000,
        'estimatedCostPerPerson': 250000,
        'peopleCount': 1,
        'pricedItems': 2,
        'unpricedItems': 0,
        'overBudget': true,
      },
    });
    d.days.single.items.removeLast();
    final roundTrip = ItineraryDraft.fromJson(d.toJson());
    expect(roundTrip.cost!.estimatedTotal, 100000);
    expect(roundTrip.cost!.pricedItems, 1);
    expect(roundTrip.cost!.overBudget, isFalse);
  });

  test('AI draft from the API (times shown as HH:mm)', () {
    final d = ItineraryDraft.fromJson({
      'title': 'Khám phá Huế 2 ngày',
      'provinceId': 46,
      'provinceName': 'Huế',
      'startDate': '2026-12-10',
      'days': [
        {
          'day': 1,
          'date': '2026-12-10',
          'km': 3.4,
          'items': [
            {'placeId': 'a', 'name': 'Đại Nội', 'categoryName': 'Văn hóa – Lịch sử', 'time': '08:00:00', 'note': 'Đi sớm', 'stayMinutes': 90},
          ],
        },
      ],
      'summary': 'Hai ngày ở Huế.',
      'meta': {'model': 'llama3.2:3b', 'attempts': 2, 'latencyMs': 41000, 'removed': 1, 'kmSaved': 1.2},
    });
    expect(d.days.single.items.single.time, '08:00');
    expect(d.attempts, 2);
    expect(d.removed, 1);
  });
}
