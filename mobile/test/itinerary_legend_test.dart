import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/features/trips/data/trips_repository.dart';
import 'package:tourv_mobile/features/trips/presentation/screens/trips_screens.dart';

/// Sổ tay → Lịch trình: chú thích biểu tượng "Thủ công" / "AI đề xuất", chỉ khi có lịch trình.
void main() {
  Future<void> pumpTab(WidgetTester tester, List<ItinerarySummary> list) async {
    await tester.pumpWidget(ProviderScope(
      overrides: [itinerariesProvider.overrideWith((ref) async => list)],
      child: const MaterialApp(home: ItinerariesTab()),
    ));
    await tester.pumpAndSettle();
  }

  testWidgets('the legend explains both icons above a non-empty list', (tester) async {
    await pumpTab(tester, [
      ItinerarySummary(id: '1', title: 'Đà Lạt', startDate: DateTime(2026, 12, 20), dayCount: 2, placeCount: 6, source: 'ai'),
      ItinerarySummary(id: '2', title: 'Huế', startDate: DateTime(2026, 12, 24), dayCount: 1, placeCount: 3, source: 'manual'),
    ]);
    final legend = find.byKey(const Key('itinerary_legend'));
    expect(legend, findsOneWidget);
    expect(find.descendant(of: legend, matching: find.text(S.itineraryManual)), findsOneWidget);
    expect(find.descendant(of: legend, matching: find.text(S.itineraryByAi)), findsOneWidget);
    expect(find.descendant(of: legend, matching: find.byIcon(Icons.route_outlined)), findsOneWidget);
    expect(find.descendant(of: legend, matching: find.byIcon(Icons.auto_awesome)), findsOneWidget);
  });

  testWidgets('no legend when there is no itinerary yet', (tester) async {
    await pumpTab(tester, const []);
    expect(find.byKey(const Key('itinerary_legend')), findsNothing);
    expect(find.text(S.noItineraries), findsOneWidget);
  });
}
