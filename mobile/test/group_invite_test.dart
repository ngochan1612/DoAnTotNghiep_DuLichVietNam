import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/core/push/push_service.dart';
import 'package:tourv_mobile/core/theme/app_theme.dart';
import 'package:tourv_mobile/features/social/domain/social_models.dart';
import 'package:tourv_mobile/features/social/presentation/widgets/social_widgets.dart';
import 'package:tourv_mobile/features/trips/data/trips_repository.dart';
import 'package:tourv_mobile/features/trips/presentation/screens/trips_screens.dart';

/// Chốt 06/12/2026: trưởng nhóm mời bạn bè (họ tự Chấp nhận) hoặc gửi mã mời qua bảng chia sẻ của điện thoại.
class _FakeRepo extends TripsRepository {
  _FakeRepo() : super(Dio());
  final invited = <String>[];
  final answered = <(String, bool)>[];
  int codes = 0;
  var friends = [
    const InvitableFriend(user: UserSummary(id: 'u2', fullName: 'Minh'), invited: false),
    const InvitableFriend(user: UserSummary(id: 'u3', fullName: 'Nga'), invited: true),
  ];
  var offers = [
    GroupInviteOffer(
      id: 'i1', groupId: 'g1', groupName: 'Phú Quốc', provinceName: 'An Giang', startDate: DateTime(2026, 12, 12), memberCount: 1,
      inviter: const UserSummary(id: 'u1', fullName: 'Hân'), expiresAt: DateTime.utc(2026, 12, 9, 1),
    ),
  ];

  @override
  Future<List<InvitableFriend>> invitableFriends(String groupId) async => friends;

  @override
  Future<void> inviteFriend(String groupId, String userId) async {
    invited.add(userId);
    friends = [for (final f in friends) f.user.id == userId ? InvitableFriend(user: f.user, invited: true) : f];
  }

  @override
  Future<({String code, DateTime expiresAt})> invite(String id) async {
    codes++;
    return (code: 'ABCD2345', expiresAt: DateTime.utc(2026, 12, 9, 1));
  }

  @override
  Future<List<GroupInviteOffer>> groupInvites() async => offers;

  @override
  Future<void> declineGroupInvite(String inviteId) async {
    answered.add((inviteId, false));
    offers = [];
  }

  @override
  Future<GroupDetail> acceptGroupInvite(String inviteId) async {
    answered.add((inviteId, true));
    offers = [];
    return GroupDetail.fromJson({'id': 'g1', 'name': 'Phú Quốc', 'myRole': 'member', 'members': [], 'itineraries': []});
  }
}

void main() {
  test('a group invite notification opens the list of invites', () {
    expect(routeForPush({'type': 'GroupMemberInvite', 'targetId': 'g1'}), '/group-invites');
    expect(routeForPush({'type': 'GroupInvite', 'targetId': 'g1'}), '/groups/g1');
  });

  test('invite JSON is read', () {
    final o = GroupInviteOffer.fromJson({
      'id': 'i1', 'groupId': 'g1', 'groupName': 'Phú Quốc', 'provinceName': null, 'startDate': '2026-12-12', 'memberCount': 2,
      'inviter': {'id': 'u1', 'fullName': 'Hân'}, 'expiresAt': '2026-12-09T01:00:00Z',
    });
    expect(o.inviter!.fullName, 'Hân');
    expect(o.memberCount, 2);
    final f = InvitableFriend.fromJson({'user': {'id': 'u2', 'fullName': 'Minh'}, 'invited': true});
    expect(f.invited, isTrue);
  });

  testWidgets('leader invites a friend, gets the code and shares it', (tester) async {
    final repo = _FakeRepo();
    final shared = <(String, String)>[];
    await tester.pumpWidget(ProviderScope(
      overrides: [
        tripsRepositoryProvider.overrideWithValue(repo),
        shareTextProvider.overrideWithValue((text, subject) async => shared.add((text, subject))),
      ],
      child: MaterialApp(
        theme: TourVTheme.light,
        home: const Scaffold(body: GroupInviteSheet(groupId: 'g1', groupName: 'Phú Quốc')),
      ),
    ));
    await tester.pumpAndSettle();

    expect(find.text('Minh'), findsOneWidget);
    expect(find.text(S.invitedFriend), findsOneWidget); // Nga already has an open invite
    await tester.tap(find.byKey(const Key('invite_friend_u2')));
    await tester.pumpAndSettle();
    expect(repo.invited, ['u2']);
    expect(find.text(S.invitedFriend), findsNWidgets(2));

    expect(repo.codes, 0); // no code until asked
    await tester.tap(find.byKey(const Key('get_invite_code')));
    await tester.pumpAndSettle();
    expect(find.text('ABCD2345'), findsOneWidget);
    await tester.tap(find.byKey(const Key('share_invite_code')));
    await tester.pumpAndSettle();
    expect(shared.single.$1, contains('ABCD2345'));
    expect(shared.single.$1, contains('"Phú Quốc"'));
    expect(shared.single.$1, contains('Tham gia bằng mã'));
  });

  Future<GoRouter> pumpInvites(WidgetTester tester, _FakeRepo repo) async {
    final router = GoRouter(routes: [
      GoRoute(path: '/', builder: (_, _) => const GroupInvitesScreen()),
      GoRoute(path: '/groups/:id', builder: (_, s) => Scaffold(body: Text('group ${s.pathParameters['id']}'))),
    ]);
    await tester.pumpWidget(ProviderScope(
      overrides: [tripsRepositoryProvider.overrideWithValue(repo)],
      child: MaterialApp.router(theme: TourVTheme.light, routerConfig: router),
    ));
    await tester.pumpAndSettle();
    return router;
  }

  testWidgets('the invited friend accepts and opens the group', (tester) async {
    final repo = _FakeRepo();
    await pumpInvites(tester, repo);
    expect(find.text('Phú Quốc'), findsOneWidget);
    expect(find.textContaining(S.groupInviteFrom('Hân')), findsOneWidget);
    await tester.tap(find.byKey(const Key('accept_invite_i1')));
    await tester.pumpAndSettle();
    expect(repo.answered, [('i1', true)]);
    expect(find.text('group g1'), findsOneWidget);
  });

  testWidgets('declining removes the invite', (tester) async {
    final repo = _FakeRepo();
    await pumpInvites(tester, repo);
    await tester.tap(find.byKey(const Key('decline_invite_i1')));
    await tester.pumpAndSettle();
    expect(repo.answered, [('i1', false)]);
    expect(find.text(S.noGroupInvites), findsOneWidget);
  });
}
