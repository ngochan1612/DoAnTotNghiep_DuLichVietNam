import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/core/push/push_service.dart';
import 'package:tourv_mobile/features/group_collab/data/group_collab_repository.dart';
import 'package:tourv_mobile/features/group_collab/presentation/group_discussion_screen.dart';
import 'package:tourv_mobile/features/group_collab/presentation/group_polls_screen.dart';
import 'package:tourv_mobile/features/group_collab/presentation/meetup_widgets.dart';
import 'package:tourv_mobile/features/trips/data/trips_repository.dart';

/// Cộng tác trong nhóm (chốt 13/12/2026): điểm hẹn, bình chọn nhanh, danh sách việc chung.
void main() {
  Widget host(Widget child) => ProviderScope(child: MaterialApp(home: Scaffold(body: SingleChildScrollView(child: child))));

  group('Điểm hẹn', () {
    test('parses the meetup of the group detail; no pin = null', () {
      final g = GroupDetail.fromJson({
        'id': 'g1', 'name': 'Đà Lạt', 'myRole': 'member', 'members': [], 'itineraries': [],
        'meetup': {'title': 'Cổng chợ', 'at': '2026-12-14T01:30:00Z', 'note': 'Mang áo ấm', 'placeId': 'p1', 'placeName': 'Chợ Đà Lạt',
          'latitude': 11.9429, 'longitude': 108.4373},
      });
      expect(g.meetup!.title, 'Cổng chợ');
      expect(g.meetup!.at.isUtc, isFalse, reason: 'shown in local time');
      expect(g.meetup!.directionsUri.toString(), 'https://www.google.com/maps/dir/?api=1&destination=11.9429,108.4373');
      expect(GroupDetail.fromJson({'id': 'g1', 'name': 'x', 'myRole': 'leader'}).meetup, isNull);
    });

    test('a meetup without a TourV place opens a Google Maps search by its title', () {
      final m = GroupMeetup.fromJson({'title': 'Bến xe Miền Đông', 'at': '2026-12-14T01:30:00Z'})!;
      expect(m.hasLocation, isFalse);
      expect(m.directionsUri.host, 'www.google.com');
      expect(m.directionsUri.queryParameters['query'], 'Bến xe Miền Đông');
    });

    testWidgets('members see the card with Directions; only the leader can pin', (tester) async {
      final m = GroupMeetup.fromJson({'title': 'Cổng chợ', 'at': '2026-12-14T01:30:00Z', 'note': 'Mang áo ấm'});
      await tester.pumpWidget(host(MeetupCard(groupId: 'g1', meetup: m, isLeader: false, onChanged: () {})));
      expect(find.text('Cổng chợ'), findsOneWidget);
      expect(find.text(S.meetupDirections), findsOneWidget);
      expect(find.byType(PopupMenuButton<String>), findsNothing, reason: 'members cannot edit the pin');

      await tester.pumpWidget(host(MeetupCard(groupId: 'g1', meetup: null, isLeader: false, onChanged: () {})));
      expect(find.byKey(const Key('meetup_pin')), findsNothing);
      await tester.pumpWidget(host(MeetupCard(groupId: 'g1', meetup: null, isLeader: true, onChanged: () {})));
      expect(find.text(S.meetupPin), findsOneWidget);
    });
  });

  group('Bình chọn nhanh', () {
    GroupPoll poll({bool closed = false}) => GroupPoll.fromJson({
          'id': 'p1', 'question': 'Tối nay ăn gì?', 'createdBy': {'id': 'u1', 'fullName': 'Hân'}, 'isClosed': closed, 'totalVotes': 4,
          'myOptionId': 'o2', 'canManage': false, 'createdAt': '2026-12-13T01:00:00Z',
          'options': [
            {'id': 'o1', 'text': 'Phở', 'votes': 1, 'percent': 25},
            {'id': 'o2', 'text': 'Lẩu', 'votes': 3, 'percent': 75},
          ],
        });

    testWidgets('shows percentage bars and votes on tap', (tester) async {
      final votes = <String>[];
      await tester.pumpWidget(host(PollCard(poll: poll(), onVote: votes.add, onClose: () {}, onDelete: () {})));
      expect(find.text('25%'), findsOneWidget);
      expect(find.text('75%'), findsOneWidget);
      expect(find.byIcon(Icons.check_circle), findsOneWidget, reason: 'my vote is marked');
      await tester.tap(find.text('Phở'));
      expect(votes, ['o1']);
    });

    testWidgets('a closed poll takes no vote', (tester) async {
      final votes = <String>[];
      await tester.pumpWidget(host(PollCard(poll: poll(closed: true), onVote: votes.add, onClose: () {}, onDelete: () {})));
      expect(find.text(S.pollClosed), findsOneWidget);
      await tester.tap(find.text('Phở'));
      expect(votes, isEmpty);
    });
  });


  group('Thảo luận nhóm', () {
    Map<String, dynamic> msg(String id, {bool pinned = false, bool canDelete = false}) => {
          'id': id, 'content': 'Mai 6h tập trung', 'author': {'id': 'u1', 'fullName': 'Hân'}, 'isPinned': pinned, 'canDelete': canDelete,
          'createdAt': '2026-12-13T01:00:00Z',
        };

    test('parses pinned notes, items and the next cursor', () {
      final page = GroupMessagesPage.fromJson({
        'isLeader': true, 'pinned': [msg('m1', pinned: true)], 'items': [msg('m2'), msg('m1', pinned: true)], 'nextCursor': 'abc',
      });
      expect(page.pinned.single.isPinned, isTrue);
      expect(page.items, hasLength(2));
      expect(page.nextCursor, 'abc');
      expect(GroupMessagesPage.fromJson({'items': []}).nextCursor, isNull);
    });

    testWidgets('a member without rights sees no menu; the leader can pin', (tester) async {
      final m = GroupMessage.fromJson(msg('m1'));
      await tester.pumpWidget(host(MessageTile(message: m, canPin: false, onPin: () {}, onDelete: () {})));
      expect(find.text('Mai 6h tập trung'), findsOneWidget);
      expect(find.byType(PopupMenuButton<String>), findsNothing);

      var pinned = 0;
      await tester.pumpWidget(host(MessageTile(message: m, canPin: true, onPin: () => pinned++, onDelete: () {})));
      await tester.tap(find.byType(PopupMenuButton<String>));
      await tester.pumpAndSettle();
      expect(find.text(S.discussionDelete), findsNothing, reason: 'not the author');
      await tester.tap(find.text(S.discussionPin));
      await tester.pumpAndSettle();
      expect(pinned, 1);
    });
  });
  test('checklist parses assignee and rights', () {
    final list = GroupChecklist.fromJson({
      'groupId': 'g1', 'isLeader': false, 'doneCount': 1,
      'items': [
        {'id': 'c1', 'title': 'Mang lều', 'assignee': {'id': 'u2', 'fullName': 'Minh'}, 'isDone': true,
          'createdBy': {'id': 'u1', 'fullName': 'Hân'}, 'canEdit': false},
        {'id': 'c2', 'title': 'Đặt xe', 'assignee': null, 'isDone': false, 'createdBy': {'id': 'u2', 'fullName': 'Minh'}, 'canEdit': true},
      ],
    });
    expect(list.items.first.assignee!.fullName, 'Minh');
    expect(list.items.last.assignee, isNull);
    expect(list.items.last.canEdit, isTrue);
  });

  test('meetup and poll notifications open the group', () {
    expect(routeForPush({'type': 'GroupMeetup', 'targetId': 'g1'}), '/groups/g1');
    expect(routeForPush({'type': 'GroupPoll', 'targetId': 'g1'}), '/groups/g1/polls');
  });
}
