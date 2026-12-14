import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/core/utils/format.dart';
import 'package:tourv_mobile/features/auth/domain/auth_user.dart';
import 'package:tourv_mobile/features/auth/presentation/providers/auth_controller.dart';
import 'package:tourv_mobile/features/community/data/community_repository.dart';
import 'package:tourv_mobile/features/community/domain/community_models.dart';
import 'package:tourv_mobile/features/community/presentation/badges_widgets.dart';
import 'package:tourv_mobile/features/community/presentation/group_expenses_screen.dart';
import 'package:tourv_mobile/features/community/presentation/trip_recap_screen.dart';
import 'package:tourv_mobile/features/places/domain/insight_models.dart';
import 'package:tourv_mobile/features/places/presentation/widgets/insight_widgets.dart';
import 'package:tourv_mobile/features/trips/data/trips_repository.dart' show GroupDetail;
import 'package:tourv_mobile/features/trips/presentation/screens/trips_screens.dart' show groupProvider;

class _User extends AuthController {
  _User(this.id);
  final String id;
  @override
  Future<AuthState> build() async => AuthState.signedIn(AuthUser(id: id, email: '$id@example.com', fullName: id));
}

Map<String, dynamic> _u(String id, String name) => {'id': id, 'fullName': name, 'avatarUrl': null};

final _expensesJson = {
  'groupId': 'g1',
  'groupName': 'Đi Đà Lạt',
  'total': 300000,
  'balances': [
    {'user': _u('a', 'An'), 'paid': 300000, 'owed': 150000, 'net': 150000, 'isMember': true},
    {'user': _u('b', 'Bình'), 'paid': 0, 'owed': 150000, 'net': -150000, 'isMember': true},
  ],
  'transfers': [
    {'from': _u('b', 'Bình'), 'to': _u('a', 'An'), 'amount': 150000},
  ],
  'expenses': [
    {
      'id': 'e1', 'title': 'Ăn tối', 'amount': 300000, 'paidBy': _u('a', 'An'), 'spentOn': '2026-12-06', 'note': null,
      'isSettlement': false, 'createdById': 'a', 'canEdit': true, 'createdAt': '2026-12-06T12:00:00Z',
      'shares': [
        {'user': _u('a', 'An'), 'amount': 150000},
        {'user': _u('b', 'Bình'), 'amount': 150000},
      ],
    },
  ],
};

final _recapJson = {
  'itineraryId': 'i1',
  'title': 'Đà Lạt 3 ngày',
  'startDate': '2026-12-10',
  'endDate': '2026-12-12',
  'status': 'finished',
  'plannedStops': 6,
  'visitedPlannedStops': 4,
  'extraPlaces': 1,
  'distanceKm': 23.4,
  'roadFactor': 1.3,
  'activeDays': 3,
  'provinces': ['Lâm Đồng'],
  'checkIns': [
    {'placeId': 'p1', 'name': 'Hồ Xuân Hương', 'latitude': 11.94, 'longitude': 108.44, 'checkedInAt': '2026-12-10T02:00:00Z', 'planned': true},
    {'placeId': 'p9', 'name': 'Quán Bánh Căn', 'latitude': 11.95, 'longitude': 108.45, 'checkedInAt': '2026-12-10T05:00:00Z', 'planned': false},
  ],
  'photos': [],
  'postCount': 2,
};

void main() {
  group('JSON from the API', () {
    test('price board estimates and hotspots', () {
      final b = PriceBoard.fromJson({
        'stats': [
          {'itemType': 'room', 'count': 1, 'enoughData': false, 'median': null, 'p10': null, 'p90': null},
        ],
        'recent': [],
        'tourismHotline': null,
        'minReports': 5,
        'windowMonths': 6,
        'estimates': [
          {'itemType': 'room', 'scope': 'nearby', 'count': 6, 'placeCount': 3, 'median': 440000, 'p10': 405000, 'p90': 490000, 'radiusKm': 2},
        ],
      });
      expect(b.estimateFor('room')?.median, 440000);
      expect(b.estimateFor('room')?.nearby, isTrue);
      expect(b.estimateFor('food'), isNull);

      final h = PriceHotspots.fromJson({
        'places': [
          {
            'placeId': 'p1', 'name': 'Quán A', 'address': null, 'latitude': 10.1, 'longitude': 106.2, 'provinceId': 79,
            'provinceName': 'TP. Hồ Chí Minh', 'reports': 5, 'unusual': 2, 'rate': 0.4, 'itemTypes': ['food'], 'tourismHotline': null,
          },
        ],
        'minUnusual': 2,
        'minRate': 0.2,
        'unusualFactor': 1.5,
        'windowMonths': 6,
      });
      expect(h.places.single.itemTypes, ['food']);
      expect(h.minRate, 0.2);
    });

    test('badges, expenses and recap', () {
      final badges = UserBadges.fromJson({
        'userId': 'u1',
        'score': 25,
        'counts': {'checkIns': 0, 'provinces': 0, 'approvedPrices': 5, 'reviews': 0, 'approvedProposals': 0, 'publicPosts': 0},
        'badges': [
          {'kind': 'priceHunter', 'level': 1, 'maxLevel': 3, 'value': 5, 'nextTarget': 20},
          {'kind': 'explorer', 'level': 0, 'maxLevel': 4, 'value': 0, 'nextTarget': 3},
        ],
      });
      expect(badges.badges.where((b) => b.earned).single.kind, 'priceHunter');

      final e = GroupExpenses.fromJson(_expensesJson);
      expect(e.members.map((m) => m.fullName), ['An', 'Bình']);
      expect(e.transfers.single.amount, 150000);

      final r = TripRecap.fromJson(_recapJson);
      expect(r.checkIns.where((c) => !c.planned).single.name, 'Quán Bánh Căn');
      expect(recapShareText(r), contains('4/6'));
      expect(recapShareText(r), isNot(contains('Quán Bánh Căn')), reason: 'only totals and provinces are shared, never the places');
    });
  });

  test('equal split preview matches the backend: remainder đồng go to the first people', () {
    expect(splitEqually(100000, 3), [33334, 33333, 33333]);
    expect(splitEqually(100000, 3).reduce((a, b) => a + b), 100000);
    expect(splitEqually(0, 3), isEmpty);
    expect(splitEqually(1000, 0), isEmpty);
  });

  testWidgets('price board shows an area estimate, clearly labelled, when the place has too few reports', (tester) async {
    final board = PriceBoard.fromJson({
      'stats': [
        {'itemType': 'room', 'count': 1, 'enoughData': false, 'median': null, 'p10': null, 'p90': null},
      ],
      'recent': [],
      'tourismHotline': null,
      'minReports': 5,
      'windowMonths': 6,
      'estimates': [
        {'itemType': 'room', 'scope': 'nearby', 'count': 6, 'placeCount': 3, 'median': 440000, 'p10': 405000, 'p90': 490000, 'radiusKm': 2},
        {'itemType': 'food', 'scope': 'province', 'count': 8, 'placeCount': 4, 'median': 50000, 'p10': 40000, 'p90': 70000, 'radiusKm': 2},
      ],
    });
    await tester.pumpWidget(MaterialApp(home: Scaffold(body: SingleChildScrollView(child: PriceBoardView(board: board)))));
    expect(find.byKey(const Key('price_estimate_room')), findsOneWidget);
    expect(find.text('${S.priceEstimateLabel}: ${formatVnd(440000)}'), findsOneWidget);
    expect(find.text(S.priceNeedMore(1, 5)), findsOneWidget);
    // a type with no report here at all still gets its own tile with the estimate
    expect(find.byKey(const Key('price_estimate_food')), findsOneWidget);
    expect(find.textContaining(S.priceEstimateScope(false, 2)), findsOneWidget);
  });

  testWidgets('badges sheet shows progress to the next level', (tester) async {
    final badges = UserBadges.fromJson({
      'userId': 'u1',
      'score': 25,
      'counts': {'checkIns': 0, 'provinces': 0, 'approvedPrices': 5, 'reviews': 0, 'approvedProposals': 0, 'publicPosts': 0},
      'badges': [
        {'kind': 'priceHunter', 'level': 1, 'maxLevel': 3, 'value': 5, 'nextTarget': 20},
        {'kind': 'explorer', 'level': 4, 'maxLevel': 4, 'value': 34, 'nextTarget': null},
      ],
    });
    await tester.pumpWidget(MaterialApp(home: Scaffold(body: BadgesSheet(badges: badges, isMe: false))));
    expect(find.text('${S.badgeName('priceHunter')} · ${S.badgeLevel(1, 3)}'), findsOneWidget);
    expect(find.text(S.badgeNext(5, 20, S.badgeMeasure('priceHunter'))), findsOneWidget);
    expect(find.text(S.badgeMax), findsOneWidget);
    expect(find.text(S.badgesNote), findsOneWidget, reason: "someone else's page only counts public check-ins");
  });

  testWidgets('group expenses show balances and the repayment only the people involved can mark', (tester) async {
    Future<void> pump(String me) async {
      await tester.pumpWidget(ProviderScope(
        key: UniqueKey(),
        overrides: [
          authControllerProvider.overrideWith(() => _User(me)),
          groupExpensesProvider.overrideWith((ref, id) async => GroupExpenses.fromJson(_expensesJson)),
          groupProvider.overrideWith((ref, id) => Completer<GroupDetail>().future),
        ],
        child: const MaterialApp(home: GroupExpensesScreen(groupId: 'g1')),
      ));
      await tester.pumpAndSettle();
    }

    await pump('b');
    expect(find.text(S.expenseTotal(formatVnd(300000))), findsOneWidget);
    expect(find.text(S.expenseGetsBack(formatVnd(150000))), findsOneWidget);
    expect(find.text(S.expenseOwes(formatVnd(150000))), findsOneWidget);
    expect(find.text(S.expenseTransfer('Bình', 'An')), findsOneWidget);
    expect(find.widgetWithText(OutlinedButton, S.expenseMarkPaid), findsOneWidget);

    await pump('c');
    expect(find.widgetWithText(OutlinedButton, S.expenseMarkPaid), findsNothing, reason: 'neither payer, receiver nor leader');
  });

  testWidgets('trip recap shows the numbers and planned vs extra check-ins', (tester) async {
    await tester.pumpWidget(ProviderScope(
      overrides: [tripRecapProvider.overrideWith((ref, id) async => TripRecap.fromJson(_recapJson))],
      child: const MaterialApp(home: TripRecapScreen(itineraryId: 'i1')),
    ));
    await tester.pumpAndSettle();
    expect(find.text(S.recapVisited(4, 6)), findsOneWidget);
    expect(find.text(S.recapExtra(1)), findsOneWidget);
    expect(find.text(S.recapDistance('23,4')), findsOneWidget);
    expect(find.byKey(const Key('share_recap')), findsOneWidget);
    await tester.scrollUntilVisible(find.text('Quán Bánh Căn'), 200);
    expect(find.textContaining(S.recapUnplanned), findsWidgets);
  });
}
