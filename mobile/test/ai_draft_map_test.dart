import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/features/ai/ai_screens.dart';

/// AI02: bản đồ của bản nháp theo từng ngày và mục đích chuyến đi.
void main() {
  Map<String, dynamic> item(String id, String name, double lat, double lng, String time) =>
      {'placeId': id, 'name': name, 'categoryName': 'Tham quan', 'time': time, 'latitude': lat, 'longitude': lng, 'stayMinutes': 90};

  ItineraryDraft draft() => ItineraryDraft.fromJson({
        'title': 'Đà Lạt 2 ngày',
        'provinceId': 68,
        'provinceName': 'Lâm Đồng',
        'startDate': '2026-12-11',
        'days': [
          {'day': 1, 'date': '2026-12-11', 'km': 3.2, 'items': [
            item('hx', 'Hồ Xuân Hương', 11.9416, 108.4419, '08:00:00'),
            item('dc', 'Đồi Cù', 11.9480, 108.4440, '09:40:00'),
          ]},
          {'day': 2, 'date': '2026-12-12', 'km': 6.1, 'items': [
            item('tl', 'Hồ Tuyền Lâm', 11.8960, 108.4330, '08:00:00'),
          ]},
        ],
        'meta': {'model': 'llama3.2:3b', 'attempts': 1, 'latencyMs': 3000, 'removed': 0},
      });

  testWidgets('the draft map shows one day at a time, numbered in visiting order', (tester) async {
    await tester.pumpWidget(MaterialApp(home: Scaffold(body: ListView(children: [DraftMapCard(days: draft().days)]))));
    await tester.pump();

    expect(find.text(S.aiDraftMap), findsOneWidget);
    expect(find.text('${S.dayLabel(1)} · 3.2 km'), findsOneWidget);
    expect(find.byKey(const Key('pin_hx')), findsOneWidget);
    expect(find.byKey(const Key('pin_dc')), findsOneWidget);
    expect(find.byKey(const Key('pin_tl')), findsNothing);

    await tester.tap(find.byKey(const Key('pin_dc')));
    await tester.pump();
    expect(find.text('2. Đồi Cù'), findsOneWidget);

    await tester.tap(find.byKey(const Key('draft_map_day_2')));
    await tester.pump();
    expect(find.byKey(const Key('pin_tl')), findsOneWidget);
    expect(find.byKey(const Key('pin_hx')), findsNothing);
  });

  test('each trip purpose explains its day plan', () {
    expect(S.purposeDayPlan(null), 'Mỗi ngày: 2 điểm tham quan, 1 quán ăn, 1 quán cà phê.');
    expect(S.purposeDayPlan('food'), contains('2 quán ăn (trưa, tối)'));
    expect(S.purposeDayPlan('nature'), contains('2 điểm thiên nhiên'));
  });
}
