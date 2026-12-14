import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/core/utils/format.dart';
import 'package:tourv_mobile/features/places/domain/insight_models.dart';
import 'package:tourv_mobile/features/places/presentation/widgets/insight_widgets.dart';

Map<String, dynamic> _idealJson({required bool enough}) => {
      'enoughData': enough,
      'totalCheckIns': enough ? 20 : 3,
      'minCheckIns': 20,
      'byMonth': enough
          ? [for (var m = 1; m <= 12; m++) {'month': m, 'checkIns': m == 3 ? 12 : (m == 7 ? 8 : 0), 'averageRating': m == 3 ? 4.5 : null}]
          : [],
      'byWeekday': enough
          ? [
              for (var d = 1; d <= 7; d++)
                {'dayOfWeek': d, 'counts': d == 6 ? [12, 0, 0, 0, 0] : (d == 7 ? [0, 0, 0, 8, 0] : [0, 0, 0, 0, 0])},
            ]
          : [],
      'slotNames': ['Sáng', 'Trưa', 'Chiều', 'Tối', 'Đêm'],
      'bestMonths': enough ? [3, 7] : [],
      'busiestDayOfWeek': enough ? 6 : null,
      'busiestSlot': enough ? 0 : null,
      'quietestDayOfWeek': enough ? 1 : null,
    };

Widget _wrap(Widget child) => MaterialApp(home: Scaffold(body: SingleChildScrollView(child: child)));

void main() {
  group('format', () {
    test('VND uses dots as thousand separators', () {
      expect(formatVnd(0), '0 đ');
      expect(formatVnd(500), '500 đ');
      expect(formatVnd(50000), '50.000 đ');
      expect(formatVnd(1234567.6), '1.234.568 đ');
    });

    test('dates for the API and for display', () {
      expect(isoDate(DateTime(2026, 3, 7)), '2026-03-07');
      expect(formatDay(DateTime(2026, 3, 7)), '07/03/2026');
    });
  });

  group('JSON from the API (PR, TI)', () {
    test('price board with stats, recent reports and the tourism hotline', () {
      final b = PriceBoard.fromJson({
        'stats': [
          {'itemType': 'ticket', 'count': 5, 'enoughData': true, 'median': 50000, 'p10': 42000.0, 'p90': 58000.0},
          {'itemType': 'food', 'count': 2, 'enoughData': false, 'median': null, 'p10': null, 'p90': null},
        ],
        'recent': [
          {
            'id': 'a1', 'itemType': 'ticket', 'itemName': 'Vé người lớn', 'price': 50000, 'paidAt': '2026-11-20',
            'hasReceipt': false, 'verifiedByLocation': true, 'status': 'approved', 'createdAt': '2026-11-20T03:00:00Z',
          },
        ],
        'tourismHotline': {'id': 9, 'name': 'Đường dây nóng du lịch', 'number': '0200000000'},
        'minReports': 5,
        'windowMonths': 6,
      });
      expect(b.stats.first.median, 50000);
      expect(b.stats.last.enoughData, isFalse);
      expect(b.recent.single.paidAt, DateTime(2026, 11, 20));
      expect(b.recent.single.verifiedByLocation, isTrue);
      expect(b.tourismHotline?.number, '0200000000');
      expect(PriceBoard.fromJson({'stats': [], 'recent': [], 'tourismHotline': null, 'minReports': 5, 'windowMonths': 6}).tourismHotline,
          isNull);
    });

    test('report result in the moderation queue', () {
      final r = PriceReportResult.fromJson({
        'report': {
          'id': 'b2', 'itemType': 'ticket', 'itemName': 'Vé', 'price': 160000, 'paidAt': '2026-11-25', 'hasReceipt': true,
          'verifiedByLocation': false, 'status': 'pending', 'createdAt': '2026-11-25T03:00:00Z',
        },
        'unusual': true,
        'pendingModeration': true,
        'median': 50000.0,
        'tourismHotline': null,
      });
      expect(r.pendingModeration, isTrue);
      expect(r.report.status, 'pending');
      expect(r.tourismHotline, isNull);
    });

    test('ideal time', () {
      final t = IdealTime.fromJson(_idealJson(enough: true));
      expect(t.byMonth[2].checkIns, 12);
      expect(t.byMonth[2].averageRating, 4.5);
      expect(t.byWeekday[5].counts, [12, 0, 0, 0, 0]);
      expect(t.bestMonths, [3, 7]);
    });
  });

  group('widgets', () {
    testWidgets('ideal time below 20 check-ins says "Chưa đủ dữ liệu"', (tester) async {
      await tester.pumpWidget(_wrap(IdealTimeView(data: IdealTime.fromJson(_idealJson(enough: false)))));
      expect(find.text(S.notEnoughData), findsOneWidget);
      expect(find.text(S.idealTimeNeed(3, 20)), findsOneWidget);
    });

    testWidgets('ideal time with data shows the best months and the busiest slot', (tester) async {
      await tester.pumpWidget(_wrap(IdealTimeView(data: IdealTime.fromJson(_idealJson(enough: true)))));
      expect(find.text(S.idealBestMonths('tháng 3, tháng 7')), findsOneWidget);
      expect(find.text(S.idealBusiest('Thứ Bảy', 'sáng')), findsOneWidget);
      expect(find.text('T12'), findsOneWidget);
      expect(find.text('CN'), findsOneWidget);
    });

    testWidgets('a price type shows the median only with enough reports', (tester) async {
      await tester.pumpWidget(_wrap(const Column(children: [
        PriceStatTile(
          stat: PriceStat(itemType: 'ticket', count: 5, enoughData: true, median: 50000, p10: 42000, p90: 58000),
          minReports: 5,
        ),
        PriceStatTile(stat: PriceStat(itemType: 'food', count: 2, enoughData: false), minReports: 5),
      ])));
      expect(find.text('${S.priceMedian} 50.000 đ'), findsOneWidget);
      expect(find.text(S.priceRange('42.000 đ', '58.000 đ')), findsOneWidget);
      expect(find.text(S.priceNeedMore(2, 5)), findsOneWidget);
    });

    testWidgets('an unusual price offers the tourism hotline, or the directory when there is none', (tester) async {
      await tester.pumpWidget(_wrap(const Column(children: [
        UnusualPriceWarning(median: 50000, hotline: HotlineRef(id: 1, name: 'Đường dây nóng du lịch', number: '0200000000')),
        UnusualPriceWarning(median: 50000),
      ])));
      expect(find.text(S.priceUnusual), findsNWidgets(2));
      expect(find.text(S.callHotline('0200000000')), findsOneWidget);
      expect(find.text(S.seeDirectory), findsOneWidget);
    });
  });
}
