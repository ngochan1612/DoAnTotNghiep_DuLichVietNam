import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/features/trips/data/trips_repository.dart';
import 'package:tourv_mobile/features/trips/presentation/widgets/add_to_itinerary_sheet.dart';

ItineraryDay _day(String id, int n, List<String> placeIds) => ItineraryDay(
      id: id,
      dayNumber: n,
      date: DateTime(2026, 12, 19 + n),
      items: [
        for (final p in placeIds)
          ItineraryItem(
            id: 'i$p',
            place: ItineraryPlace(id: p, name: 'Điểm $p', categoryName: 'Tham quan', latitude: 10, longitude: 106),
            plannedTime: null,
            stayMinutes: 60,
          ),
      ],
    );

class _Repo extends TripsRepository {
  _Repo({this.canEdit = true}) : super(Dio());
  final bool canEdit;
  final added = <String>[];

  @override
  Future<List<ItinerarySummary>> itineraries() async => [
        ItinerarySummary(id: 'a', title: 'Đà Lạt cuối tuần', startDate: DateTime(2026, 12, 20), dayCount: 2, placeCount: 1, source: 'Manual'),
      ];

  @override
  Future<Itinerary> itinerary(String id) async => Itinerary(
        id: id,
        title: 'Đà Lạt cuối tuần',
        startDate: DateTime(2026, 12, 20),
        isPublic: false,
        source: 'Manual',
        canEdit: canEdit,
        days: [_day('d1', 1, ['p1']), _day('d2', 2, [])],
      );

  @override
  Future<Itinerary> addItem(String id, String dayId, String placeId) async {
    added.add('$id/$dayId/$placeId');
    return itinerary(id);
  }
}

Future<void> _pump(WidgetTester tester, _Repo repo) async {
  await tester.pumpWidget(ProviderScope(
    overrides: [tripsRepositoryProvider.overrideWithValue(repo)],
    child: const MaterialApp(home: Scaffold(body: AddToItinerarySheet(placeId: 'p1'))),
  ));
  await tester.pumpAndSettle();
}

/// "+ Thêm vào lịch trình" từ thẻ gợi ý AI01: chọn lịch trình → chọn ngày, dùng API thêm điểm sẵn có.
void main() {
  testWidgets('picks an itinerary then a day; a day that already has the place is disabled', (tester) async {
    final repo = _Repo();
    await _pump(tester, repo);

    expect(find.text(S.addToItineraryTitle), findsOneWidget);
    await tester.tap(find.text('Đà Lạt cuối tuần'));
    await tester.pumpAndSettle();
    expect(find.text(S.addToItineraryPickDay('Đà Lạt cuối tuần')), findsOneWidget);
    expect(find.text(S.addToItineraryAlready), findsOneWidget, reason: 'day 1 already has p1');

    await tester.tap(find.byKey(const Key('add_to_day_1')));
    await tester.pumpAndSettle();
    expect(repo.added, isEmpty);

    await tester.tap(find.byKey(const Key('add_to_day_2')));
    await tester.pumpAndSettle();
    expect(repo.added, ['a/d2/p1']);
  });

  testWidgets('an itinerary the user cannot edit says so', (tester) async {
    await _pump(tester, _Repo(canEdit: false));
    await tester.tap(find.text('Đà Lạt cuối tuần'));
    await tester.pumpAndSettle();
    expect(find.text(S.addToItineraryCannotEdit), findsOneWidget);
  });

  testWidgets('no itinerary: empty state opens the Lịch trình tab and never creates one', (tester) async {
    var opened = 0;
    await tester.pumpWidget(ProviderScope(
      overrides: [tripsRepositoryProvider.overrideWithValue(_EmptyRepo())],
      child: MaterialApp(
        home: Builder(
          builder: (context) => Scaffold(
            body: Consumer(
              builder: (context, ref, _) => TextButton(
                onPressed: () => showModalBottomSheet<void>(
                  context: context,
                  builder: (_) => AddToItinerarySheet(placeId: 'p1', onOpenItineraries: () => opened++),
                ),
                child: const Text('mở'),
              ),
            ),
          ),
        ),
      ),
    ));
    await tester.tap(find.text('mở'));
    await tester.pumpAndSettle();
    expect(find.text(S.addToItineraryNone), findsOneWidget);
    await tester.tap(find.text(S.openItinerariesTab));
    await tester.pumpAndSettle();
    expect(opened, 1);
    expect(find.text(S.addToItineraryNone), findsNothing, reason: 'the sheet closes');
  });
}

class _EmptyRepo extends TripsRepository {
  _EmptyRepo() : super(Dio());
  @override
  Future<List<ItinerarySummary>> itineraries() async => const [];
}
