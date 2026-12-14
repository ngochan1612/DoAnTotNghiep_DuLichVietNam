import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/features/ai/ai_screens.dart';

Map<String, dynamic> _draftJson() => {
      'title': 'Lạng Sơn 2 ngày',
      'provinceId': 20,
      'provinceName': 'Lạng Sơn',
      'startDate': '2026-12-02',
      'summary': 'Hai ngày ở Lạng Sơn.',
      'days': [
        {
          'day': 1,
          'date': '2026-12-02',
          'km': 12.5,
          'items': [
            {'placeId': 'a', 'name': 'Mẫu Sơn', 'categoryName': 'Thiên nhiên', 'time': '08:00:00', 'referencePrice': 50000},
            {'placeId': 'b', 'name': 'Chợ Đông Kinh', 'categoryName': 'Tham quan', 'time': '10:30:00', 'referencePrice': null},
          ],
        },
        {
          'day': 2,
          'date': '2026-12-03',
          'km': 3,
          'items': [
            {'placeId': 'c', 'name': 'Quán vịt quay', 'categoryName': 'Ẩm thực', 'time': '11:00:00', 'referencePrice': 120000},
          ],
        },
      ],
      'meta': {'model': 'llama3.2:3b', 'attempts': 1, 'latencyMs': 4200, 'removed': 0, 'kmSaved': 1.2},
      'cost': {'budget': 150000, 'estimatedTotal': 170000, 'pricedItems': 2, 'unpricedItems': 1, 'overBudget': true},
      'focusPlace': 'Mẫu Sơn',
    };

Widget _wrap(Widget child) => MaterialApp(home: Scaffold(body: child));

void main() {
  test('AI02 draft JSON with budget, reference prices and the specific place', () {
    final d = ItineraryDraft.fromJson(_draftJson());
    expect(d.focusPlace, 'Mẫu Sơn');
    expect(d.cost!.budget, 150000);
    expect(d.cost!.overBudget, isTrue);
    expect(d.days[0].items[0].referencePrice, 50000);
    expect(d.days[0].items[1].referencePrice, isNull);
  });

  testWidgets('the cost card warns above the budget and counts places without price', (tester) async {
    final d = ItineraryDraft.fromJson(_draftJson());
    await tester.pumpWidget(_wrap(DraftCostCard(days: d.days, budget: d.cost!.budget)));
    expect(find.text(S.costEstimate('170.000 đ', 1, '170.000 đ')), findsOneWidget);
    expect(find.text(S.costBudget('150.000 đ')), findsOneWidget);
    expect(find.text(S.overBudget), findsOneWidget);
    expect(find.text(S.unpricedItems(1)), findsOneWidget);
  });

  testWidgets('removing a place lowers the total under the budget', (tester) async {
    final d = ItineraryDraft.fromJson(_draftJson());
    d.days[1].items.clear(); // the user removed the 120.000 đ restaurant
    await tester.pumpWidget(_wrap(DraftCostCard(days: d.days, budget: 150000)));
    expect(find.text(S.costEstimate('50.000 đ', 1, '50.000 đ')), findsOneWidget);
    expect(find.text(S.overBudget), findsNothing);
  });

  testWidgets('without a budget only the reference total is shown', (tester) async {
    final d = ItineraryDraft.fromJson(_draftJson());
    await tester.pumpWidget(_wrap(DraftCostCard(days: d.days)));
    expect(find.text(S.costEstimate('170.000 đ', 1, '170.000 đ')), findsOneWidget);
    expect(find.textContaining('Ngân sách:'), findsNothing);
    expect(find.text(S.overBudget), findsNothing);
  });

  testWidgets('with 3 people the card shows the cost per person and the total of the group against the budget', (tester) async {
    final d = ItineraryDraft.fromJson(_draftJson());
    d.days[1].items.clear(); // 50.000 đ per person left
    await tester.pumpWidget(_wrap(DraftCostCard(days: d.days, budget: 120000, people: 3)));
    expect(find.text('Ước tính: 50.000 đ/người · Tổng 3 người: 150.000 đ'), findsOneWidget);
    expect(find.text(S.overBudget), findsOneWidget, reason: '150.000 đ for the group is above 120.000 đ, one person alone is not');
  });

  test('cost per person and number of people come from the API; older drafts count one person', () {
    final cost = DraftCost.fromJson(
        {'budget': 600000, 'estimatedTotal': 150000, 'estimatedCostPerPerson': 50000, 'peopleCount': 3, 'pricedItems': 1, 'unpricedItems': 0, 'overBudget': false});
    expect(cost.estimatedCostPerPerson, 50000);
    expect(cost.peopleCount, 3);
    final back = DraftCost.fromJson(cost.toJson());
    expect((back.estimatedCostPerPerson, back.peopleCount, back.estimatedTotal), (50000, 3, 150000));
    final old = ItineraryDraft.fromJson(_draftJson()).cost!;
    expect((old.peopleCount, old.estimatedCostPerPerson), (1, 170000));
  });
}
