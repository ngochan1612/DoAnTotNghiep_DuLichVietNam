import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/features/ai/ai_screens.dart';
import 'package:tourv_mobile/features/trips/data/trips_repository.dart' show ItineraryWeather;
import 'package:tourv_mobile/features/ai/draft_timing.dart';

/// AI02 (chốt 04/12/2026): ghi chú "ngày nào đi đâu" và tự đổi thứ tự, chuyển ngày trong bản nháp.
void main() {
  // Chợ Bến Thành → Dinh Độc Lập (~1 km) → Địa đạo Củ Chi (~40 km), same shape as POST /api/v1/ai/itinerary-draft.
  Map<String, dynamic> json() => {
        'title': 'Khám phá TP. Hồ Chí Minh 2 ngày',
        'provinceId': 79,
        'provinceName': 'TP. Hồ Chí Minh',
        'startDate': '2026-12-11',
        'days': [
          {
            'day': 1,
            'date': '2026-12-11',
            'km': 1.5,
            'items': [
              {'placeId': 'bt', 'name': 'Chợ Bến Thành', 'categoryName': 'Tham quan', 'time': '08:00:00', 'latitude': 10.7725,
                'longitude': 106.6980, 'stayMinutes': 90},
              {'placeId': 'dl', 'name': 'Dinh Độc Lập', 'categoryName': 'Văn hóa – Lịch sử', 'time': '09:35:00', 'latitude': 10.7770,
                'longitude': 106.6953, 'stayMinutes': 90},
            ],
          },
          {
            'day': 2,
            'date': '2026-12-12',
            'km': 0,
            'items': [
              {'placeId': 'cc', 'name': 'Địa đạo Củ Chi', 'categoryName': 'Văn hóa – Lịch sử', 'time': '08:30:00', 'latitude': 11.1430,
                'longitude': 106.4630, 'stayMinutes': 90},
            ],
          },
        ],
        'meta': {'model': 'llama3.2:3b', 'attempts': 1, 'latencyMs': 3000, 'removed': 0},
        'notePlaces': [
          {'placeId': 'cc', 'name': 'Địa đạo Củ Chi', 'day': 2},
          {'placeId': 'bt', 'name': 'Chợ Bến Thành', 'day': null},
        ],
      };

  test('estimated times follow the route rule: distance x 1.3 at 25 km/h plus the stay', () {
    const a = DraftStop(latitude: 10.7725, longitude: 106.6980, stayMinutes: 90);
    const b = DraftStop(latitude: 10.7770, longitude: 106.6953, stayMinutes: 60);
    final one = estimateDay([a, b], '08:00');
    final leg = haversineKm(10.7725, 106.6980, 10.7770, 106.6953) * 1.3;
    expect(one.km, double.parse(leg.toStringAsFixed(1)));
    expect(one.times, ['08:00', '09:${(30 + (leg / 25 * 60).round()).toString().padLeft(2, '0')}']);
    expect(estimateDay([], '08:00').times, isEmpty);
    // Never past midnight.
    expect(estimateDay([a, a, a, a, a, a, a, a, a, a], '20:00').times.last, '23:59');
  });

  test('JSON: places named in the note with their day', () {
    final d = ItineraryDraft.fromJson(json());
    expect(d.notePlaces.map((n) => S.aiNotePlace(n.name, n.day)), ['Địa đạo Củ Chi (ngày 2)', 'Chợ Bến Thành']);
    expect(d.days[0].items[0].latitude, 10.7725);
    expect(d.days[0].startTime, '08:00');
  });

  Future<ItineraryDraft> pump(WidgetTester tester) async {
    final d = ItineraryDraft.fromJson(json());
    await tester.pumpWidget(MaterialApp(
      home: Scaffold(
        body: StatefulBuilder(
          builder: (context, setState) => ListView(children: [DraftDaysEditor(days: d.days, onChanged: () => setState(() {}))]),
        ),
      ),
    ));
    return d;
  }

  testWidgets('a stop can be moved to another day, and both days are re-timed', (tester) async {
    final d = await pump(tester);
    await tester.tap(find.byKey(const Key('draft_item_menu_dl')));
    await tester.pumpAndSettle();
    await tester.tap(find.text(S.aiMoveToDay(2)));
    await tester.pumpAndSettle();

    expect(d.days[0].items.map((i) => i.placeId), ['bt']);
    expect(d.days[0].km, 0);
    expect(d.days[1].items.map((i) => i.placeId), ['cc', 'dl']);
    // Củ Chi → Dinh Độc Lập is about 50 km on the road: arrival well after 10:00 (08:30 + 90 min stay + ~2 h drive).
    expect(d.days[1].items.last.time.compareTo('11:00') > 0, isTrue);
    expect(find.textContaining('${S.dayLabel(2)} · 12/12 · ${d.days[1].km.toStringAsFixed(1)} km'), findsOneWidget);
  });

  testWidgets('stops of the next 5 days show a short weather line; other days show nothing', (tester) async {
    final d = ItineraryDraft.fromJson(json());
    final weather = ItineraryWeather.fromPreview({
      'alertCount': 1,
      'days': [
        {'dayId': '00000000-0000-0000-0000-000000000000', 'date': '2026-12-11', 'hasForecast': true, 'summary': null, 'items': [
          {'itemId': 'bt', 'time': '2026-12-11T03:00:00Z', 'temperature': 31, 'description': 'ít mây', 'weatherIcon': '02d', 'humidity': 60,
            'rainMm': 0, 'rainChance': 0.1, 'alerts': [], 'drierTime': null},
          {'itemId': 'dl', 'time': '2026-12-11T06:00:00Z', 'temperature': 36, 'description': 'trời quang', 'weatherIcon': '01d', 'humidity': 40,
            'rainMm': 0, 'rainChance': 0, 'alerts': [{'kind': 'heat', 'level': 'warning', 'time': '2026-12-11T06:00:00Z', 'value': 36}],
            'drierTime': null},
        ]},
        {'dayId': '00000000-0000-0000-0000-000000000000', 'date': '2026-12-12', 'hasForecast': false, 'summary': null, 'items': []},
      ],
    });
    await tester.pumpWidget(MaterialApp(home: Scaffold(body: ListView(children: [DraftDaysEditor(days: d.days, onChanged: () {}, weather: weather)]))));
    expect(tester.takeException(), isNull);
    expect(find.text('31°C · Ít mây'), findsOneWidget);
    expect(find.text('36°C · Trời quang'), findsOneWidget);
    expect(find.text('Nắng nóng 36°C (13:00–16:00)'), findsOneWidget, reason: 'the warning badge stays');
    expect(find.byKey(const Key('item_weather_line')), findsNWidgets(2), reason: 'day 2 has no forecast: no line, no error');
  });

  testWidgets('a stop can be removed, and an empty day says so', (tester) async {
    final d = await pump(tester);
    await tester.tap(find.byKey(const Key('draft_item_menu_cc')));
    await tester.pumpAndSettle();
    await tester.tap(find.text(S.aiRemoveItem));
    await tester.pumpAndSettle();
    expect(d.days[1].items, isEmpty);
    expect(find.text(S.aiDayEmpty), findsOneWidget);
  });

  testWidgets('dragging the handle changes the order inside the day', (tester) async {
    final d = await pump(tester);
    final handle = find.byIcon(Icons.drag_handle).first;
    final gesture = await tester.startGesture(tester.getCenter(handle));
    await tester.pump(const Duration(milliseconds: 100));
    for (var i = 0; i < 8; i++) {
      await gesture.moveBy(const Offset(0, 20));
      await tester.pump(const Duration(milliseconds: 50));
    }
    await gesture.up();
    await tester.pumpAndSettle();
    expect(d.days[0].items.map((i) => i.placeId), ['dl', 'bt']);
    expect(d.days[0].items.first.time, '08:00', reason: 'the day still starts at the time the AI chose');
  });
}
