import 'package:flutter_test/flutter_test.dart';
import 'package:tourv_mobile/core/push/push_service.dart';
import 'package:tourv_mobile/features/auth/data/google_auth.dart';

void main() {
  group('Bấm vào thông báo đẩy (XH07, AT02)', () {
    test('post notifications open the post', () {
      expect(routeForPush({'type': 'Like', 'postId': 'p1', 'targetId': ''}), '/posts/p1');
      expect(routeForPush({'type': 'Reply', 'postId': 'p2'}), '/posts/p2');
    });

    test('SOS alerts open the SOS screen', () {
      expect(routeForPush({'type': 'SosAlert', 'postId': '', 'targetId': 's9'}), '/sos/s9');
      expect(routeForPush({'type': 'SosResolved', 'targetId': 's9'}), '/sos/s9');
    });

    test('groups, proposals and everything else', () {
      expect(routeForPush({'type': 'GroupInvite', 'targetId': 'g1'}), '/groups/g1');
      expect(routeForPush({'type': 'GroupItinerary', 'targetId': 'i1'}), '/itineraries/i1');
      expect(routeForPush({'type': 'ProposalApproved', 'targetId': 'x'}), '/my-proposals');
      expect(routeForPush({'type': 'Follow'}), '/notifications');
      expect(routeForPush({}), '/notifications');
    });

    test('seasons, safety timers, friends and follows open their screen', () {
      expect(routeForPush({'type': 'SeasonStarted', 'targetId': 'm1'}), '/seasons/m1');
      expect(routeForPush({'type': 'SafetyTimerOverdue', 'actorId': 'u2'}), '/users/u2');
      expect(routeForPush({'type': 'SafetyTimerReminder', 'actorId': ''}), '/safety');
      expect(routeForPush({'type': 'FriendRequest', 'actorId': 'u3'}), '/friend-requests');
      expect(routeForPush({'type': 'FriendAccepted', 'actorId': 'u3'}), '/users/u3');
      expect(routeForPush({'type': 'Follow', 'actorId': 'u4'}), '/users/u4');
    });
  });

  test('Google sign-in is hidden when no client id is configured', () {
    // Test runs have no --dart-define=GOOGLE_SERVER_CLIENT_ID.
    expect(GoogleAuthService.isConfigured, isFalse);
  });
}
