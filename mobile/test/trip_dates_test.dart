import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/features/trips/presentation/widgets/trip_dates_field.dart';

/// Form Lịch trình AI: "Ngày bắt đầu" + "Dự kiến kết thúc" thay cho ô "Số ngày".
void main() {
  test('trip length counts both the first and the last day', () {
    expect(tripDayCount(DateTime(2026, 12, 10), DateTime(2026, 12, 10)), 1);
    expect(tripDayCount(DateTime(2026, 12, 10), DateTime(2026, 12, 12)), 3);
    expect(tripDayCount(DateTime(2026, 12, 30, 23), DateTime(2027, 1, 2, 1)), 4, reason: 'across the new year, hours ignored');
    expect(addDays(DateTime(2026, 12, 31), 1), DateTime(2027, 1, 1));
  });

  group('TripDatesField', () {
    late DateTime start;
    late DateTime end;

    Future<void> pump(WidgetTester tester) async {
      start = DateTime(2026, 12, 10);
      end = DateTime(2026, 12, 12);
      await tester.pumpWidget(MaterialApp(
        home: Scaffold(
          body: StatefulBuilder(
            builder: (context, setState) => TripDatesField(
              start: start,
              end: end,
              maxDays: 7,
              firstDate: DateTime(2026, 12, 1),
              onChanged: (s, e) => setState(() {
                start = s;
                end = e;
              }),
            ),
          ),
        ),
      ));
    }

    testWidgets('shows both dates and the number of days', (tester) async {
      await pump(tester);
      expect(find.text(S.startDate), findsOneWidget);
      expect(find.text(S.plannedEndDate), findsOneWidget);
      expect(find.text('10/12/2026'), findsOneWidget);
      expect(find.text('12/12/2026'), findsOneWidget);
      expect(find.text(S.tripLength(3, 7)), findsOneWidget);
    });

    testWidgets('moving the start keeps the trip length', (tester) async {
      await pump(tester);
      await tester.tap(find.byKey(const Key('trip_start')));
      await tester.pumpAndSettle();
      await tester.tap(find.text('15'));
      await tester.tap(find.text('OK'));
      await tester.pumpAndSettle();
      expect(start, DateTime(2026, 12, 15));
      expect(end, DateTime(2026, 12, 17));
      expect(find.text(S.tripLength(3, 7)), findsOneWidget);
    });

    testWidgets('the end date is picked between the start and 7 days later', (tester) async {
      await pump(tester);
      await tester.tap(find.byKey(const Key('trip_end')));
      await tester.pumpAndSettle();
      // 17/12 would be the 8th day: not selectable
      await tester.tap(find.text('17'));
      await tester.pump();
      await tester.tap(find.text('16'));
      await tester.tap(find.text('OK'));
      await tester.pumpAndSettle();
      expect(end, DateTime(2026, 12, 16));
      expect(find.text(S.tripLength(7, 7)), findsOneWidget);
    });
  });
}
