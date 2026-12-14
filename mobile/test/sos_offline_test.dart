import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/l10n/safety_guides_vi.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/core/utils/geo.dart';
import 'package:tourv_mobile/features/safety/data/safety_repository.dart';
import 'package:tourv_mobile/features/safety/domain/sos_offline.dart';
import 'package:tourv_mobile/features/safety/presentation/sos_offline_screens.dart';
import 'package:tourv_mobile/features/safety/presentation/safety_providers.dart';

/// SOS hai chế độ Online / Offline (chốt 05/12/2026).
void main() {
  final start = DateTime.utc(2026, 12, 5, 8);

  group('saving positions while there is no network', () {
    test('same rhythm as the server: 90 s, 5 min under 15% battery, only during the 60 minutes of the SOS', () {
      expect(sosIntervalSeconds(80), 90);
      expect(sosIntervalSeconds(14), 300);
      expect(sosIntervalSeconds(null), 90);

      bool due(int sinceStartMin, int sinceLastSec, {int? battery}) => shouldSavePoint(
          startedAt: start,
          lastSavedAt: start.add(Duration(minutes: sinceStartMin)).subtract(Duration(seconds: sinceLastSec)),
          now: start.add(Duration(minutes: sinceStartMin)),
          battery: battery);
      expect(due(5, 89), isFalse);
      expect(due(5, 90), isTrue);
      expect(due(5, 200, battery: 10), isFalse);
      expect(due(5, 300, battery: 10), isTrue);
      expect(due(60, 600), isFalse, reason: 'the SOS ends after 60 minutes');
      expect(shouldSavePoint(startedAt: start, lastSavedAt: null, now: start), isTrue);
    });

    test('the phone keeps at most 120 points, the newest ones, and sends them with their own time', () {
      var queue = <SavedPoint>[];
      for (var i = 0; i < 130; i++) {
        queue = appendPoint(queue, SavedPoint(lat: 10 + i / 1000, lng: 106.7, battery: 50, recordedAt: start.add(Duration(minutes: i)),
            isLastKnown: false));
      }
      expect(queue, hasLength(sosMaxSavedPoints));
      expect(queue.first.recordedAt, start.add(const Duration(minutes: 10)));
      final back = SavedPoint.fromJson(queue.last.toJson());
      expect((back.lat, back.lng, back.battery, back.recordedAt), (queue.last.lat, 106.7, 50, queue.last.recordedAt));
      expect(queue.last.toApi(), {
        'latitude': queue.last.lat, 'longitude': 106.7, 'batteryPercent': 50, 'recordedAt': '2026-12-05T10:09:00.000Z',
        'isLastKnown': false,
      });
    });
  });

  group('nearest facilities without network', () {
    // From Chợ Bến Thành: a hospital ~1 km north, a police station ~3 km east, a fuel station ~60 km away.
    Facility f(String name, String category, double lat, double lng) =>
        Facility(name: name, category: category, latitude: lat, longitude: lng, distanceKm: 0);
    final pack = [
      f('Công an phường', 'Công an', 10.7725, 106.7255),
      f('Cây xăng xa', 'Cây xăng', 11.3, 106.698),
      f('Bệnh viện gần', 'Bệnh viện', 10.7815, 106.698),
    ];

    test('nearest first, with distance and direction, nothing beyond 50 km', () {
      final near = nearestFacilities(pack, 10.7725, 106.698);
      expect(near.map((n) => n.facility.name), ['Bệnh viện gần', 'Công an phường']);
      expect(near[0].km, closeTo(1.0, 0.05));
      expect(compassVi(near[0].bearing), 'Bắc');
      expect(compassVi(near[1].bearing), 'Đông');
      expect(nearestFacilities(pack, 10.7725, 106.698, limit: 1), hasLength(1));
    });

    test('8 directions in Vietnamese', () {
      expect([0, 44, 46, 90, 135, 180, 225, 270, 315, 350].map((d) => compassVi(d.toDouble())),
          ['Bắc', 'Đông Bắc', 'Đông Bắc', 'Đông', 'Đông Nam', 'Nam', 'Tây Nam', 'Tây', 'Tây Bắc', 'Bắc']);
      expect(bearingDeg(10, 106, 10.1, 106), closeTo(0, 0.1));
      expect(bearingDeg(10, 106, 10, 106.1), closeTo(90, 0.1));
    });

    test('coordinates to read to the operator, and the sketch scale', () {
      expect(coordinatesText(10.7725, 106.698), '10.772500, 106.698000');
      expect(<double>[0.4, 1.0, 1.2, 4, 9, 30, 70].map(sketchRadiusKm), [1, 1, 2, 5, 10, 50, 50]);
      final o = sketchOffsetKm(10.7725, 106.698, 10.7815, 106.698);
      expect(o.northKm, closeTo(1.0, 0.01));
      expect(o.eastKm, 0);
    });
  });

  testWidgets('the mode card says what works online and what still works offline', (tester) async {
    Future<void> show(bool? online, {int saved = 0}) => tester.pumpWidget(MaterialApp(
        home: Scaffold(body: SosModeCard(online: online, savedPoints: saved, onTools: () {}, onGuides: () {}))));

    // Online: gọn, chỉ một dòng tóm tắt; danh sách mở khi bấm "Chế độ này làm được gì?".
    await show(true);
    expect(find.text(S.sosOnline), findsOneWidget);
    expect(find.text(S.sosOnlineShort), findsOneWidget);
    expect(find.text(S.sosOnlineItems.first), findsNothing);
    await tester.tap(find.byKey(const Key('sos_mode_more')));
    await tester.pump();
    for (final item in S.sosOnlineItems) {
      expect(find.text(item), findsOneWidget);
    }
    // Vừa mất mạng: danh sách những gì vẫn dùng được mở sẵn.
    await show(false, saved: 3);
    expect(find.text(S.sosOfflineShort), findsOneWidget);
    expect(find.byKey(const Key('sos_mode_offline')), findsOneWidget);
    for (final item in S.sosOfflineItems) {
      expect(find.text(item), findsOneWidget);
    }
    expect(find.text(S.sosOfflineHow), findsOneWidget);
    expect(find.text(S.sosSavedPoints(3)), findsOneWidget);
    expect(find.text(S.sosTools), findsOneWidget);
    await show(null);
    expect(find.text(S.sosChecking), findsOneWidget);
  });

  testWidgets('the sketch puts north at the top and east on the right', (tester) async {
    Facility f(String name, double lat, double lng) => Facility(name: name, category: 'Bệnh viện', latitude: lat, longitude: lng, distanceKm: 0);
    final near = nearestFacilities([f('Bắc', 10.7815, 106.698), f('Đông', 10.7725, 106.7255)], 10.7725, 106.698);
    await tester.pumpWidget(MaterialApp(
        home: Scaffold(body: SizedBox(width: 300, child: SosSketchMap(lat: 10.7725, lng: 106.698, items: near)))));
    final me = tester.getCenter(find.byKey(const Key('sketch_me')));
    final north = tester.getCenter(find.byKey(const Key('sketch_marker_1')));
    final east = tester.getCenter(find.byKey(const Key('sketch_marker_2')));
    expect(north.dy, lessThan(me.dy));
    expect((north.dx - me.dx).abs(), lessThan(1));
    expect(east.dx, greaterThan(me.dx));
    expect((east.dy - me.dy).abs(), lessThan(1));
    expect(find.text(S.sketchNorth), findsOneWidget);
  });

  testWidgets('guides are in the app (offline) with a calm note and an app tip', (tester) async {
    // Directory synced on the phone: only 112 (113/114/115 are hidden).
    await tester.pumpWidget(ProviderScope(
      overrides: [
        provinceHotlinesProvider(null).overrideWith(
            (ref) async => const [Hotline(id: 1, name: 'Khẩn cấp', number: '112', type: 'national')]),
      ],
      child: const MaterialApp(home: SafetyGuidesScreen()),
    ));
    await tester.pumpAndSettle();
    expect(find.text(S.guidesDisclaimer), findsOneWidget);
    expect(safetyGuides, hasLength(8));
    expect(safetyGuides.map((g) => g.key), containsAll(['hiking', 'first_aid']));
    expect(safetyGuides.every((g) => g.calmNote != null && g.appTip != null), isTrue);
    // The directory only keeps 112 (04/12/2026): guides must not send people to 113/114/115.
    for (final g in safetyGuides) {
      expect([g.title, g.calmNote, g.appTip, ...g.steps].join(' '), isNot(matches(RegExp(r'\b11[345]\b'))));
    }
    await tester.tap(find.text(safetyGuides.first.title));
    await tester.pumpAndSettle();
    expect(find.text(safetyGuides.first.steps.first), findsOneWidget);
    expect(find.text(safetyGuides.first.calmNote!), findsOneWidget);
    expect(find.text(safetyGuides.first.appTip!), findsOneWidget);
    // The call button only dials numbers that are in the directory.
    expect(find.byKey(const Key('guide_call_call')), findsOneWidget);
    expect(find.text(S.callHotline('112')), findsOneWidget);
    expect(safetyGuides.where((g) => g.emergencyNumber != null).every((g) => g.emergencyNumber == '112'), isTrue);
  });
}
