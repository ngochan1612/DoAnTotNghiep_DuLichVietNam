import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../features/auth/domain/auth_user.dart';
import '../../features/auth/presentation/providers/auth_controller.dart';
import '../../features/auth/presentation/screens/login_screen.dart';
import '../../features/auth/presentation/screens/register_screen.dart';
import '../../features/auth/presentation/screens/verify_email_screen.dart';
import '../../features/places/presentation/screens/explore_screen.dart';
import '../../features/places/presentation/screens/my_proposals_screen.dart';
import '../../features/places/presentation/screens/place_detail_screen.dart';
import '../../features/places/presentation/screens/price_hotspots_screen.dart';
import '../../features/community/presentation/group_expenses_screen.dart';
import '../../features/group_collab/presentation/group_checklist_screen.dart';
import '../../features/group_collab/presentation/group_discussion_screen.dart';
import '../../features/group_collab/presentation/group_polls_screen.dart';
import '../../features/community/presentation/leaderboard_screen.dart';
import '../../features/community/presentation/trip_recap_screen.dart';
import '../../features/places/presentation/screens/propose_place_screen.dart';
import '../../features/places/presentation/screens/reviews_screen.dart';
import '../../features/account/presentation/screens/account_screens.dart';
import '../../features/journal/presentation/screens/journal_screen.dart';
import '../../features/trips/presentation/screens/itinerary_lodging_screen.dart';
import '../../features/trips/presentation/screens/trips_screens.dart';
import '../../features/safety/presentation/safety_screens.dart';
import '../../features/safety/presentation/sos_offline_screens.dart';
import '../../features/seasons/presentation/season_screens.dart';
import '../../features/ai/ai_screens.dart';
import '../../features/ai/chatbot_screen.dart';
import '../../features/social/presentation/screens/compose_post_screen.dart';
import '../../features/social/presentation/screens/feed_screen.dart';
import '../../features/social/presentation/screens/friends_screens.dart';
import '../../features/social/presentation/screens/people_screens.dart';
import '../../features/social/presentation/screens/post_detail_screen.dart';
import '../../features/social/presentation/screens/saved_posts_screen.dart';
import '../../features/places/domain/place_models.dart' show PlaceSummary;
import '../../features/shell/presentation/home_shell.dart';
import '../../features/shell/presentation/splash_screen.dart';

abstract final class Routes {
  static const splash = '/splash';
  static const login = '/login';
  static const register = '/register';
  static const verifyEmail = '/verify-email';
  static const forgotPassword = '/forgot-password';
  static const feed = '/feed';
  static const explore = '/explore';
  static const journal = '/journal';
  static const safety = '/safety';
  static const profile = '/profile';
  static const proposePlace = '/propose-place';
  static const myProposals = '/my-proposals';
  static String place(String id) => '/places/$id';

  static const _authPages = {login, register, verifyEmail, forgotPassword};
  static bool isAuthPage(String path) => _authPages.contains(path);
}

/// Chuyển hướng theo phiên: đang tải -> splash; chưa đăng nhập và không phải khách -> đăng nhập;
/// đã vào app (đăng nhập hoặc khách) mà còn ở trang đăng nhập/splash -> Bảng tin.
/// Khách muốn đăng nhập thì thoát chế độ khách (về signedOut) rồi mới tới trang đăng nhập.
String? authRedirect(AsyncValue<AuthState> auth, String location) {
  final state = auth.value;
  if (state == null) return location == Routes.splash ? null : Routes.splash;

  final onAuthPage = Routes.isAuthPage(location);
  if (!state.canBrowse) return onAuthPage ? null : Routes.login;
  if (onAuthPage || location == Routes.splash) return Routes.feed;
  return null;
}

final routerProvider = Provider<GoRouter>((ref) {
  final refresh = ValueNotifier<AsyncValue<AuthState>>(const AsyncLoading());
  ref.listen(authControllerProvider, (_, next) => refresh.value = next, fireImmediately: true);
  ref.onDispose(refresh.dispose);

  return GoRouter(
    initialLocation: Routes.splash,
    refreshListenable: refresh,
    redirect: (context, state) => authRedirect(refresh.value, state.matchedLocation),
    routes: [
      GoRoute(path: Routes.splash, builder: (_, _) => const SplashScreen()),
      GoRoute(path: Routes.login, builder: (_, _) => const LoginScreen()),
      GoRoute(path: Routes.register, builder: (_, _) => const RegisterScreen()),
      GoRoute(path: Routes.forgotPassword, builder: (_, _) => const ForgotPasswordScreen()),
      // Mạng xã hội (bước 3)
      GoRoute(
        path: '/compose',
        builder: (_, s) => ComposePostScreen(
          initialPlace: s.extra is PlaceSummary ? s.extra as PlaceSummary : null,
          args: s.extra is ComposeArgs ? s.extra as ComposeArgs : null,
        ),
      ),
      GoRoute(path: '/users/:id/itineraries', builder: (_, s) => UserItinerariesScreen(userId: s.pathParameters['id']!)),
      GoRoute(path: '/posts/:id', builder: (_, s) => PostDetailScreen(postId: s.pathParameters['id']!)),
      GoRoute(path: '/users/:id', builder: (_, s) => UserProfileScreen(userId: s.pathParameters['id']!)),
      GoRoute(path: '/users/:id/friends', builder: (_, s) => FriendsScreen(userId: s.pathParameters['id']!, name: s.extra as String?)),
      GoRoute(path: '/friend-requests', builder: (_, _) => const FriendRequestsScreen()),
      GoRoute(path: '/settings/blocked', builder: (_, _) => const BlockedUsersScreen()),
      GoRoute(path: '/saved-posts', builder: (_, _) => const SavedPostsScreen()),
      GoRoute(path: '/hashtags/:tag', builder: (_, s) => HashtagScreen(tag: s.pathParameters['tag']!)),
      GoRoute(path: '/search', builder: (_, _) => const SearchScreen()),
      GoRoute(path: '/notifications', builder: (_, _) => const NotificationsScreen()),
      // Tài khoản (TK03-TK06)
      GoRoute(path: '/collections/:id', builder: (_, s) => CollectionScreen(id: s.pathParameters['id']!)),
      GoRoute(path: '/itineraries/:id', builder: (_, s) => ItineraryScreen(id: s.pathParameters['id']!)),
      GoRoute(path: '/itineraries/:id/lodging', builder: (_, s) => ItineraryLodgingScreen(id: s.pathParameters['id']!)),
      GoRoute(path: '/group-invites', builder: (_, _) => const GroupInvitesScreen()),
      GoRoute(path: '/groups/:id', builder: (_, s) => GroupScreen(id: s.pathParameters['id']!)),
      // Chốt 06/12/2026: chi tiêu nhóm, tóm tắt chuyến đi, bảng xếp hạng đóng góp, bản đồ điểm giá cao.
      GoRoute(path: '/groups/:id/expenses', builder: (_, s) => GroupExpensesScreen(groupId: s.pathParameters['id']!)),
      GoRoute(path: '/groups/:id/discussion', builder: (_, s) => GroupDiscussionScreen(groupId: s.pathParameters['id']!)),
      GoRoute(path: '/groups/:id/polls', builder: (_, s) => GroupPollsScreen(groupId: s.pathParameters['id']!)),
      GoRoute(path: '/groups/:id/checklist', builder: (_, s) => GroupChecklistScreen(groupId: s.pathParameters['id']!)),
      GoRoute(path: '/itineraries/:id/recap', builder: (_, s) => TripRecapScreen(itineraryId: s.pathParameters['id']!)),
      GoRoute(
          path: '/leaderboard',
          builder: (_, s) => LeaderboardScreen(provinceId: int.tryParse(s.uri.queryParameters['provinceId'] ?? ''))),
      GoRoute(
          path: '/prices/hotspots',
          builder: (_, s) => PriceHotspotsScreen(provinceId: int.tryParse(s.uri.queryParameters['provinceId'] ?? ''))),
      // An toàn (bước 6)
      GoRoute(path: '/sos/:id', builder: (_, s) => SosDetailScreen(id: s.pathParameters['id']!)),
      GoRoute(path: '/safety/contacts', builder: (_, _) => const EmergencyContactsScreen()),
      GoRoute(path: '/safety/tools', builder: (_, _) => const SosToolsScreen()),
      GoRoute(path: '/safety/guides', builder: (_, _) => const SafetyGuidesScreen()),
      // Gợi ý (bước 7)
      GoRoute(path: '/ai-itinerary', builder: (_, _) => const AiItineraryScreen()),
      GoRoute(path: '/chatbot', builder: (_, s) => ChatbotScreen(initialQuestion: s.uri.queryParameters['q'])),
      GoRoute(path: '/seasons', builder: (_, _) => const SeasonCalendarScreen()),
      GoRoute(path: '/seasons/:id', builder: (_, s) => SeasonDetailScreen(id: s.pathParameters['id']!)),
      GoRoute(path: '/seasons-map', builder: (_, s) => SeasonMapScreen(month: s.extra as int?)),
      GoRoute(path: '/settings', builder: (_, _) => const SettingsScreen()),
      GoRoute(path: '/settings/profile', builder: (_, _) => const EditProfileScreen()),
      GoRoute(path: '/settings/privacy', builder: (_, _) => const PrivacyScreen()),
      GoRoute(path: '/settings/password', builder: (_, _) => const ChangePasswordScreen()),
      GoRoute(path: '/interests', builder: (_, s) => InterestsScreen(onboarding: s.extra == true)),
      GoRoute(
        path: Routes.verifyEmail,
        builder: (_, state) {
          final args = state.extra as VerifyEmailArgs?;
          if (args == null) return const LoginScreen();
          return VerifyEmailScreen(email: args.email, resendAfterSeconds: args.resendAfterSeconds);
        },
      ),
      // Màn hình toàn trang (ngoài thanh tab): chi tiết địa điểm, đánh giá, đề xuất.
      GoRoute(path: '/places/:id', builder: (_, s) => PlaceDetailScreen(placeId: s.pathParameters['id']!)),
      GoRoute(
        path: '/places/:id/reviews',
        builder: (_, s) => ReviewsScreen(placeId: s.pathParameters['id']!, placeName: s.extra as String?),
      ),
      GoRoute(path: Routes.proposePlace, builder: (_, _) => const ProposePlaceScreen()),
      GoRoute(path: Routes.myProposals, builder: (_, _) => const MyProposalsScreen()),
      StatefulShellRoute.indexedStack(
        builder: (_, _, shell) => HomeShell(shell: shell),
        branches: [
          _tab(Routes.feed, const FeedScreen()),
          _tab(Routes.explore, const ExploreScreen()),
          _tab(Routes.journal, const JournalScreen()),
          _tab(Routes.safety, const SafetyScreen()),
          _tab(Routes.profile, const MyProfileScreen()),
        ],
      ),
    ],
  );
});

StatefulShellBranch _tab(String path, Widget page) =>
    StatefulShellBranch(routes: [GoRoute(path: path, builder: (_, _) => page)]);
