import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/core/theme/app_theme.dart';
import 'package:tourv_mobile/features/ai/ai_screens.dart';
import 'package:tourv_mobile/features/ai/draft_history.dart';
import 'package:tourv_mobile/features/auth/domain/auth_user.dart';
import 'package:tourv_mobile/features/auth/presentation/providers/auth_controller.dart';
import 'package:tourv_mobile/features/places/domain/place_models.dart';
import 'package:tourv_mobile/features/places/presentation/providers/places_providers.dart';
import 'package:tourv_mobile/features/trips/data/trips_repository.dart' show ItineraryWeather;

/// AI02: lịch sử lịch trình AI (yêu cầu + bản nháp), chỉ lưu trên máy, theo tài khoản.
Map<String, dynamic> _draftJson(String title) => {
      'title': title,
      'provinceId': 68,
      'provinceName': 'Lâm Đồng',
      'startDate': '2026-12-11',
      'summary': 'Hồ, thác và cà phê Đà Lạt.',
      'days': [
        {'day': 1, 'date': '2026-12-11', 'km': 3.2, 'items': [
          {'placeId': 'hx', 'name': 'Hồ Xuân Hương', 'categoryName': 'Thiên nhiên', 'time': '08:00:00', 'latitude': 11.9416,
            'longitude': 108.4419, 'stayMinutes': 90, 'note': 'Đi dạo quanh hồ'},
          {'placeId': 'dc', 'name': 'Đồi Cù', 'categoryName': 'Thiên nhiên', 'time': '09:40:00', 'latitude': 11.9480,
            'longitude': 108.4440, 'stayMinutes': 90, 'referencePrice': 50000},
        ]},
      ],
      'meta': {'model': 'llama3.2:3b', 'attempts': 1, 'latencyMs': 4200, 'removed': 0},
      'cost': {'budget': 2000000, 'estimatedTotal': 50000, 'pricedItems': 1, 'unpricedItems': 1, 'overBudget': false},
      'notePlaces': [{'name': 'Đồi Cù', 'day': 1}],
    };

final _request = DraftRequest(
  provinceId: 68, provinceName: 'Lâm Đồng', start: DateTime(2026, 12, 11), end: DateTime(2026, 12, 12),
  purpose: 'nature', budget: 2000000, note: 'Ngày 1 đi Đồi Cù');

class _User extends AuthController {
  _User(this.id);
  final String id;
  @override
  Future<AuthState> build() async => AuthState.signedIn(AuthUser(id: id, email: '$id@example.com', fullName: id));
}

class _FakeAi extends AiRepository {
  _FakeAi() : super(Dio());
  int? people;
  @override
  Future<ItineraryDraft> draft(
      {required int provinceId, required DateTime start, required int days, int? budgetVnd, String? destination, String? note,
      String? purpose, int peopleCount = 1}) async {
    people = peopleCount;
    return ItineraryDraft.fromJson(_draftJson('Đà Lạt thiên nhiên'));
  }

  @override
  Future<ItineraryWeather?> draftWeather(ItineraryDraft d, {DateTime? today}) async => null;
}

void main() {
  test('a draft survives the round trip to storage, including the user edits', () {
    final d = ItineraryDraft.fromJson(_draftJson('Đà Lạt'));
    d.days[0].items.insert(0, d.days[0].items.removeLast());
    d.days[0].retime();
    final back = ItineraryDraft.fromJson(d.toJson());
    expect(back.days[0].items.map((i) => i.placeId), ['dc', 'hx']);
    expect(back.days[0].items.map((i) => i.time), d.days[0].items.map((i) => i.time));
    expect(back.days[0].items[1].note, 'Đi dạo quanh hồ');
    expect(back.days[0].items[0].referencePrice, 50000);
    expect(back.cost?.budget, 2000000);
    expect(back.notePlaces.single.day, 1);
    expect(back.model, 'llama3.2:3b');
  });

  test('the number of people is kept with the request; older entries count one person', () {
    final group = DraftRequest(
        provinceId: 68, provinceName: 'Lâm Đồng', start: DateTime(2026, 12, 11), end: DateTime(2026, 12, 12), budget: 2000000, peopleCount: 4);
    expect(DraftRequest.fromJson(group.toJson()).peopleCount, 4);
    expect(requestSummary(group), contains(S.peopleCountValue(4)));
    expect(DraftRequest.fromJson(_request.toJson()..remove('peopleCount')).peopleCount, 1);
    expect(requestSummary(_request), isNot(contains('người')));
  });

  test('history is per account, newest first, capped, and can be cleared', () async {
    final store = MemoryDraftHistoryStore();
    ProviderContainer forUser(String id) => ProviderContainer(overrides: [
          draftHistoryStoreProvider.overrideWithValue(store),
          authControllerProvider.overrideWith(() => _User(id)),
        ]);
    final a = forUser('a');
    await a.read(authControllerProvider.future);
    final history = a.read(draftHistoryProvider.notifier);
    for (var i = 0; i < DraftHistoryController.maxEntries + 2; i++) {
      await history.add(_request, ItineraryDraft.fromJson(_draftJson('Chuyến $i')));
    }
    expect(a.read(draftHistoryProvider), hasLength(DraftHistoryController.maxEntries));
    expect(a.read(draftHistoryProvider).first.draft.title, 'Chuyến ${DraftHistoryController.maxEntries + 1}');

    final first = a.read(draftHistoryProvider).first;
    final edited = first.draft..days[0].items.removeLast();
    await history.update(first.id, edited, itineraryId: 'it-1');

    // Read back from storage in a new container (like reopening the app).
    final again = forUser('a');
    await again.read(authControllerProvider.future);
    final restored = again.read(draftHistoryProvider).first;
    expect(restored.itineraryId, 'it-1');
    expect(restored.draft.days[0].items, hasLength(1));
    expect(restored.request.purpose, 'nature');
    expect(restored.request.note, 'Ngày 1 đi Đồi Cù');

    final b = forUser('b');
    await b.read(authControllerProvider.future);
    expect(b.read(draftHistoryProvider), isEmpty, reason: 'another account on the same phone sees nothing');

    await history.clear();
    expect(store.data.containsKey('a'), isFalse);
    a.dispose();
    again.dispose();
    b.dispose();
  });

  testWidgets('a created draft lands in the history, which reopens it with the form filled in', (tester) async {
    tester.view.physicalSize = const Size(1080, 2400);
    addTearDown(tester.view.resetPhysicalSize);
    final store = MemoryDraftHistoryStore();
    final ai = _FakeAi();
    await tester.pumpWidget(ProviderScope(
      overrides: [
        draftHistoryStoreProvider.overrideWithValue(store),
        authControllerProvider.overrideWith(() => _User('me')),
        aiRepositoryProvider.overrideWithValue(ai),
        provincesProvider.overrideWith((ref) async => const [Province(id: 68, name: 'Lâm Đồng')]),
      ],
      child: MaterialApp(theme: TourVTheme.light, home: const AiItineraryScreen()),
    ));
    await tester.pumpAndSettle();

    await tester.tap(find.byType(DropdownButtonFormField<int>));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Lâm Đồng').last);
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('ai_purpose_nature')));
    await tester.scrollUntilVisible(find.byKey(const Key('ai_people_plus')), 200, scrollable: find.byType(Scrollable).first);
    expect(find.text(S.peopleCountValue(1)), findsOneWidget, reason: 'one person by default');
    await tester.tap(find.byKey(const Key('ai_people_plus')));
    await tester.tap(find.byKey(const Key('ai_people_plus')));
    await tester.pump();
    expect(find.text(S.peopleCountValue(3)), findsOneWidget);
    await tester.scrollUntilVisible(find.byKey(const Key('create_ai_itinerary')), 300, scrollable: find.byType(Scrollable).first);
    await tester.enterText(find.byKey(const Key('ai_note')), 'Ngày 1 đi Đồi Cù');
    await tester.tap(find.byKey(const Key('create_ai_itinerary')));
    await tester.pumpAndSettle();
    expect(ai.people, 3, reason: 'the number of people is sent with the request');
    expect(store.data.keys, ['me']);
    expect(find.text('Đà Lạt thiên nhiên', skipOffstage: false), findsOneWidget);

    // Start over: the form is cleared by hand, then the history brings the request and the draft back.
    await tester.scrollUntilVisible(find.byKey(const Key('ai_note')), -300, scrollable: find.byType(Scrollable).first);
    await tester.enterText(find.byKey(const Key('ai_note')), '');
    await tester.scrollUntilVisible(find.byKey(const Key('ai_people_minus')), -200, scrollable: find.byType(Scrollable).first);
    await tester.tap(find.byKey(const Key('ai_people_minus')));
    await tester.tap(find.byKey(const Key('ai_people_minus')));
    await tester.pump();
    expect(find.text(S.peopleCountValue(1)), findsOneWidget);
    await tester.scrollUntilVisible(find.byKey(const Key('ai_purpose_mixed')), -300, scrollable: find.byType(Scrollable).first);
    await tester.drag(find.byType(Scrollable).first, const Offset(0, 200));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('ai_purpose_mixed')));
    await tester.pumpAndSettle();
    expect(tester.widget<ChoiceChip>(find.byKey(const Key('ai_purpose_mixed'))).selected, isTrue);
    await tester.tap(find.byKey(const Key('ai_history')));
    await tester.pumpAndSettle();
    expect(find.text(S.aiHistoryTitle), findsOneWidget);
    expect(find.textContaining('Lâm Đồng · '), findsOneWidget);
    expect(find.textContaining(S.purposeNature), findsOneWidget);
    expect(find.textContaining(S.peopleCountValue(3)), findsOneWidget);
    expect(find.text('${S.aiNote}: Ngày 1 đi Đồi Cù'), findsOneWidget);
    expect(find.text(S.aiHistoryReply(2, '3.2')), findsOneWidget);

    await tester.tap(find.text('Đà Lạt thiên nhiên'));
    await tester.pumpAndSettle();
    expect(find.text(S.aiHistoryRestored), findsOneWidget);
    await tester.scrollUntilVisible(find.byKey(const Key('ai_note')), -300, scrollable: find.byType(Scrollable).first);
    expect(find.text('Ngày 1 đi Đồi Cù'), findsOneWidget, reason: 'the note is filled in again');
    await tester.scrollUntilVisible(find.byKey(const Key('ai_purpose_nature')), -300, scrollable: find.byType(Scrollable).first);
    final nature = tester.widget<ChoiceChip>(find.byKey(const Key('ai_purpose_nature')));
    expect(nature.selected, isTrue);
    await tester.scrollUntilVisible(find.byKey(const Key('ai_people')), 200, scrollable: find.byType(Scrollable).first);
    expect(find.text(S.peopleCountValue(3)), findsOneWidget, reason: 'the number of people is filled in again');
    expect(find.text('Đà Lạt thiên nhiên', skipOffstage: false), findsOneWidget, reason: 'the draft is shown again');
  });

  testWidgets('an entry can be removed from the history', (tester) async {
    final store = MemoryDraftHistoryStore();
    final container = ProviderContainer(overrides: [
      draftHistoryStoreProvider.overrideWithValue(store),
      authControllerProvider.overrideWith(() => _User('me')),
    ]);
    addTearDown(container.dispose);
    await container.read(authControllerProvider.future);
    final id = await container.read(draftHistoryProvider.notifier).add(_request, ItineraryDraft.fromJson(_draftJson('Đà Lạt')));
    await container.read(draftHistoryProvider.notifier).update(id, ItineraryDraft.fromJson(_draftJson('Đà Lạt')), itineraryId: 'it-9');

    await tester.pumpWidget(UncontrolledProviderScope(
      container: container,
      child: MaterialApp(theme: TourVTheme.light, home: const DraftHistoryScreen()),
    ));
    await tester.pumpAndSettle();
    expect(find.byKey(Key('ai_history_saved_$id')), findsOneWidget, reason: 'a saved draft links to its itinerary');

    await tester.tap(find.byKey(Key('ai_history_menu_$id')));
    await tester.pumpAndSettle();
    await tester.tap(find.text(S.aiHistoryDelete));
    await tester.pumpAndSettle();
    expect(find.text(S.aiHistoryEmpty), findsOneWidget);
    expect(store.data, isEmpty);
  });
}
