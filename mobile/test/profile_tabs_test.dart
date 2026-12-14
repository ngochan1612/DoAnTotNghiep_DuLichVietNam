import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/core/theme/app_theme.dart';
import 'package:tourv_mobile/features/auth/domain/auth_user.dart';
import 'package:tourv_mobile/features/auth/presentation/providers/auth_controller.dart';
import 'package:tourv_mobile/features/journal/data/journal_repository.dart';
import 'package:tourv_mobile/features/journal/presentation/screens/journal_screen.dart';
import 'package:tourv_mobile/features/social/data/social_repository.dart';
import 'package:tourv_mobile/features/social/domain/social_models.dart';
import 'package:tourv_mobile/features/social/presentation/screens/people_screens.dart';

/// Trang cá nhân: hàng ngang Bài viết | Bài đăng lại | Bộ sưu tập.
Map<String, dynamic> _post(String id, String content) => {
      'id': id,
      'author': {'id': 'u9', 'fullName': 'Oanh Mai'},
      'content': content,
      'visibility': 'public',
      'createdAt': '2026-12-03T10:00:00Z',
      'likeCount': 0,
      'commentCount': 0,
      'shareCount': 1,
      'isMine': false,
    };

Map<String, dynamic> _profile({required bool isMe}) => {
      'id': 'me',
      'fullName': 'n.han',
      'followerCount': 0,
      'followingCount': 0,
      'postCount': 1,
      'isFollowing': false,
      'isMe': isMe,
      'interests': <String>[],
      'friendCount': 0,
      'friend': 'none',
    };

class _FakeSocial extends SocialRepository {
  _FakeSocial() : super(Dio());
  final removedShares = <String>[];

  @override
  Future<PageResult<Post>> postsOfUser(String userId, {String? cursor}) async =>
      PageResult([Post.fromJson({..._post('p1', 'Bài của tôi'), 'author': {'id': 'me', 'fullName': 'n.han'}, 'isMine': true})], null);

  @override
  Future<PageResult<FeedItem>> sharesOfUser(String userId, {String? cursor}) async => PageResult([
        FeedItem(
          key: 's:1',
          post: Post.fromJson(_post('p2', 'Đèn lồng Hội An')),
          sharedBy: SharedBy(shareId: 's1', user: const UserSummary(id: 'me', fullName: 'n.han'), content: 'Phải ghé!', sharedAt: DateTime.utc(2026, 12, 4)),
        ),
      ], null);

  @override
  Future<void> deleteShare(String shareId) async => removedShares.add(shareId);
}

class _SignedIn extends AuthController {
  @override
  Future<AuthState> build() async => const AuthState.signedIn(AuthUser(id: 'me', email: 'me@example.com', fullName: 'n.han'));
}

void main() {
  Future<_FakeSocial> pump(WidgetTester tester, {required bool isMe}) async {
    final repo = _FakeSocial();
    final profile = UserProfile.fromJson(_profile(isMe: isMe));
    await tester.pumpWidget(ProviderScope(
      overrides: [
        socialRepositoryProvider.overrideWithValue(repo),
        authControllerProvider.overrideWith(_SignedIn.new),
        collectionsProvider.overrideWith((ref) async => const [CollectionSummary(id: 'c1', name: 'Quán cà phê muốn thử', placeCount: 3)]),
      ],
      child: MaterialApp(
        theme: TourVTheme.light,
        home: Scaffold(body: ProfileTabsView(profile: profile, header: ProfileHeader(profile: profile))),
      ),
    ));
    await tester.pumpAndSettle();
    return repo;
  }

  testWidgets('my profile has three tabs; reposts show who shared and can be removed', (tester) async {
    tester.view.physicalSize = const Size(1080, 2400);
    addTearDown(tester.view.resetPhysicalSize);
    final repo = await pump(tester, isMe: true);

    expect(find.byKey(const Key('profile_tab_posts')), findsOneWidget);
    expect(find.byKey(const Key('profile_tab_reposts')), findsOneWidget);
    expect(find.byKey(const Key('profile_tab_collections')), findsOneWidget);
    expect(find.text('Bài của tôi'), findsOneWidget, reason: 'the Bài viết tab is open first');

    await tester.tap(find.byKey(const Key('profile_tab_reposts')));
    await tester.pumpAndSettle();
    expect(find.text('Đèn lồng Hội An'), findsOneWidget);
    expect(find.text(S.sharedBy('n.han')), findsOneWidget);
    expect(find.text('Phải ghé!'), findsOneWidget);
    expect(find.text('Bài của tôi'), findsNothing);

    // ⋯ -> Gỡ bài đăng lại -> confirm: the repost leaves the list
    await tester.tap(find.byType(PopupMenuButton<String>).first);
    await tester.pumpAndSettle();
    await tester.tap(find.text(S.removeRepost));
    await tester.pumpAndSettle();
    await tester.tap(find.widgetWithText(TextButton, S.removeRepost));
    await tester.pumpAndSettle();
    expect(repo.removedShares, ['s1']);
    expect(find.text('Đèn lồng Hội An'), findsNothing);
    expect(find.text(S.noRepostsMine), findsOneWidget);

    await tester.tap(find.byKey(const Key('profile_tab_collections')));
    await tester.pumpAndSettle();
    expect(find.text('Quán cà phê muốn thử'), findsOneWidget);
    expect(find.text(S.collectionsOnlyYou), findsOneWidget);
    expect(find.text(S.savedPosts), findsOneWidget);
  });

  testWidgets("another user's profile has no collections tab but shows reposts", (tester) async {
    tester.view.physicalSize = const Size(1080, 2400);
    addTearDown(tester.view.resetPhysicalSize);
    await pump(tester, isMe: false);

    expect(find.byKey(const Key('profile_tab_collections')), findsNothing, reason: 'collections are private (ST01)');
    await tester.tap(find.byKey(const Key('profile_tab_reposts')));
    await tester.pumpAndSettle();
    expect(find.text('Đèn lồng Hội An'), findsOneWidget);
  });
}
