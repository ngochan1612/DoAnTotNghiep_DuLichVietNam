import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/core/theme/app_theme.dart';
import 'package:tourv_mobile/features/community/data/community_repository.dart';
import 'package:tourv_mobile/features/community/domain/community_models.dart';
import 'package:tourv_mobile/features/social/data/social_repository.dart';
import 'package:tourv_mobile/features/social/domain/social_models.dart';
import 'package:tourv_mobile/features/social/presentation/screens/friends_screens.dart';
import 'package:tourv_mobile/features/social/presentation/screens/people_screens.dart';

Map<String, dynamic> _profile(String friend) => {
      'id': 'u2',
      'fullName': 'Bình',
      'followerCount': 3,
      'followingCount': 4,
      'postCount': 5,
      'isFollowing': false,
      'isMe': false,
      'interests': <String>[],
      'friendCount': 2,
      'friend': friend,
    };

class _FakeRepo extends SocialRepository {
  _FakeRepo() : super(Dio());
  final answered = <(String, bool)>[];

  @override
  Future<({List<FriendRequest> incoming, List<FriendRequest> outgoing})> friendRequests() async => (
        incoming: [FriendRequest(user: const UserSummary(id: 'u3', fullName: 'Cường'), since: DateTime.now().toUtc())],
        outgoing: [FriendRequest(user: const UserSummary(id: 'u4', fullName: 'Dung'), since: DateTime.now().toUtc())],
      );

  @override
  Future<UserProfile> friend(String userId, {required bool add}) async {
    answered.add((userId, add));
    return UserProfile.fromJson(_profile('friends'));
  }
}

void main() {
  test('profile JSON carries the friend count and the relation to the viewer', () {
    final p = UserProfile.fromJson(_profile('requestReceived'));
    expect(p.friendCount, 2);
    expect(p.friend, FriendState.requestReceived);
    expect(UserProfile.fromJson({..._profile('x'), 'friend': null}).friend, FriendState.none);
  });

  const emptyBadges = UserBadges(
    userId: 'u2',
    score: 0,
    counts: ContributionCounts(checkIns: 0, provinces: 0, approvedPrices: 0, reviews: 0, approvedProposals: 0, publicPosts: 0),
    badges: [],
  );

  Future<void> pumpHeader(WidgetTester tester, String friend) => tester.pumpWidget(ProviderScope(
        overrides: [
          userBadgesProvider('u2').overrideWith((_) async => emptyBadges),
        ],
        child: MaterialApp(
          theme: TourVTheme.light,
          home: Scaffold(body: SingleChildScrollView(child: ProfileHeader(profile: UserProfile.fromJson(_profile(friend))))),
        ),
      ));

  testWidgets('profile shows the friend action for each state, next to follow', (tester) async {
    await pumpHeader(tester, 'none');
    expect(tester.takeException(), isNull);
    expect(find.text(S.addFriend), findsOneWidget);
    expect(find.text(S.follow), findsOneWidget);
    expect(find.text(S.friends), findsOneWidget, reason: 'friend count label');

    await pumpHeader(tester, 'requestReceived');
    expect(find.text(S.accept), findsOneWidget);
    expect(find.text(S.decline), findsOneWidget);
    expect(find.text(S.friendRequestFrom('Bình')), findsOneWidget);

    await pumpHeader(tester, 'requestSent');
    expect(find.text(S.friendRequestSent), findsOneWidget);
    expect(tester.takeException(), isNull);
  });

  testWidgets('requests screen lists received and sent requests and answers them', (tester) async {
    final repo = _FakeRepo();
    await tester.pumpWidget(ProviderScope(
      overrides: [socialRepositoryProvider.overrideWithValue(repo)],
      child: MaterialApp(theme: TourVTheme.light, home: const FriendRequestsScreen()),
    ));
    await tester.pumpAndSettle();
    expect(tester.takeException(), isNull, reason: 'Accept button in ListTile.trailing must lay out');
    expect(find.text(S.friendRequestsReceived), findsOneWidget);
    expect(find.text('Cường'), findsOneWidget);
    expect(find.text(S.friendRequestsSent), findsOneWidget);
    expect(find.text('Dung'), findsOneWidget);

    await tester.tap(find.text(S.accept));
    await tester.pumpAndSettle();
    expect(repo.answered, [('u3', true)]);
  });

  testWidgets('a blocked profile shows the banner and no follow or friend buttons', (tester) async {
    await tester.pumpWidget(ProviderScope(
      overrides: [
        userBadgesProvider('u2').overrideWith((_) async => emptyBadges),
      ],
      child: MaterialApp(
        theme: TourVTheme.light,
        home: Scaffold(
          body: SingleChildScrollView(child: ProfileHeader(profile: UserProfile.fromJson({..._profile('none'), 'isBlocked': true}))),
        ),
      ),
    ));
    expect(tester.takeException(), isNull);
    expect(find.text(S.blockedBanner), findsOneWidget);
    expect(find.text(S.unblock), findsOneWidget);
    expect(find.text(S.follow), findsNothing);
    expect(find.text(S.addFriend), findsNothing);
  });
}
