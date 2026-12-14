import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/core/media/media_url.dart';
import 'package:tourv_mobile/features/social/domain/social_models.dart';
import 'package:tourv_mobile/features/social/presentation/widgets/post_suggestion_sheet.dart';
import 'package:tourv_mobile/features/social/presentation/widgets/social_widgets.dart';

Map<String, dynamic> _postJson({String visibility = 'followers'}) => {
      'id': 'p1',
      'author': {'id': 'u1', 'fullName': 'Chi Lê', 'avatarUrl': null},
      'content': 'Đẹp quá #ĐàLạt',
      'visibility': visibility,
      'createdAt': '2026-11-22T00:00:00Z',
      'updatedAt': '2026-11-22T00:00:00Z',
      'places': [
        {'id': 'pl1', 'name': 'Hồ Xuân Hương', 'provinceName': 'Lâm Đồng'},
      ],
      'images': [
        {'url': '/media/posts/a.jpg', 'width': 800, 'height': 600},
      ],
      'hashtags': ['ĐàLạt'],
      'likeCount': 3,
      'commentCount': 1,
      'shareCount': 0,
      'likedByMe': false,
      'isMine': false,
    };

void main() {
  test('post, feed item with share and visibility parse from the API', () {
    final item = FeedItem.fromJson({
      'key': 's:1',
      'post': _postJson(),
      'sharedBy': {
        'shareId': 's1',
        'user': {'id': 'u2', 'fullName': 'Dũng'},
        'content': 'Nên đi',
        'sharedAt': '2026-11-22T01:00:00Z',
      },
    });
    expect(item.post.visibility, Audience.followers);
    expect(item.post.places.single.name, 'Hồ Xuân Hương');
    expect(item.sharedBy!.user.fullName, 'Dũng');
    final liked = item.post.reacted(Reaction.love);
    expect(liked.likeCount, 4);
    expect(liked.myReaction, Reaction.love);
    expect(liked.content, item.post.content);
  });

  test('privacy goes back to the API in camelCase', () {
    const p = Privacy(defaultPost: Audience.public, defaultCheckIn: Audience.private, footprint: Audience.followers, searchable: false);
    expect(p.toJson(), {
      'defaultPostVisibility': 'public',
      'defaultCheckInVisibility': 'private',
      'footprintVisibility': 'followers',
      'searchable': false,
    });
  });

  test('uploaded images in development are relative to the API', () {
    expect(mediaUrl('/media/posts/a.jpg'), endsWith(':5000/media/posts/a.jpg'));
    expect(mediaUrl('https://res.cloudinary.com/x/a.jpg'), 'https://res.cloudinary.com/x/a.jpg');
  });

  test('time labels', () {
    expect(S.timeAgo(const Duration(seconds: 20)), 'Vừa xong');
    expect(S.timeAgo(const Duration(minutes: 5)), '5 phút');
    expect(S.timeAgo(const Duration(hours: 3)), '3 giờ');
    expect(S.timeAgo(const Duration(days: 2)), '2 ngày');
  });

  testWidgets('post card shows author, place chip, hashtag and counters', (tester) async {
    await tester.pumpWidget(MaterialApp(
      home: Scaffold(body: SingleChildScrollView(child: PostCard(post: Post.fromJson(_postJson(visibility: 'public')), openOnTap: false))),
    ));
    expect(find.text('Chi Lê'), findsOneWidget);
    expect(find.text('Hồ Xuân Hương'), findsOneWidget);
    expect(find.text('#ĐàLạt'), findsOneWidget);
    expect(find.text('3'), findsOneWidget); // likes
    expect(find.byIcon(Icons.repeat), findsOneWidget, reason: 'public posts of others can be shared');
  });

  testWidgets('a post with a video shows a play button and its length, without loading the video', (tester) async {
    final post = Post.fromJson({
      ..._postJson(visibility: 'public'),
      'images': <Map<String, dynamic>>[],
      'video': {'url': '/media/videos/a.mp4', 'durationSeconds': 45, 'width': 1080, 'height': 1920},
    });
    expect(post.video!.aspectRatio, closeTo(0.5625, 0.001));
    expect(post.copyWith(likeCount: 9).video, isNotNull, reason: 'liking keeps the video');
    await tester.pumpWidget(MaterialApp(home: Scaffold(body: SingleChildScrollView(child: PostCard(post: post, openOnTap: false)))));
    expect(tester.takeException(), isNull);
    expect(find.text('0:45'), findsOneWidget);
    expect(find.byIcon(Icons.play_circle_fill), findsOneWidget);
    expect(S.videoDuration(5), '0:05');
    expect(S.videoDuration(60), '1:00');
  });

  testWidgets('a post sharing a public itinerary shows it as a chip', (tester) async {
    final post = Post.fromJson({
      ..._postJson(visibility: 'public'),
      'itinerary': {'id': 'it1', 'title': 'Đà Nẵng cuối tuần', 'startDate': '2026-12-05', 'dayCount': 2, 'placeCount': 5},
    });
    expect(post.reacted(Reaction.like).itinerary?.id, 'it1');
    await tester.pumpWidget(MaterialApp(home: Scaffold(body: SingleChildScrollView(child: PostCard(post: post, openOnTap: false)))));
    expect(tester.takeException(), isNull);
    expect(find.text('Đà Nẵng cuối tuần · 2 ngày · 5 điểm'), findsOneWidget);
  });

  group('AI03 post suggestion', () {
    const suggestion = PostSuggestion(title: 'Đêm se lạnh ở chợ', content: 'Mình dạo chợ đêm.', hashtags: ['#DaLat', '#ChoDem']);

    test('JSON and the text put in the editor', () {
      final s = PostSuggestion.fromJson({'title': 'T', 'content': 'C', 'hashtags': ['#A', '#B'], 'model': 'llama'});
      expect(s.hashtags, ['#A', '#B']);
      expect(suggestion.compose(['#DaLat']), 'Đêm se lạnh ở chợ\n\nMình dạo chợ đêm.\n\n#DaLat');
      expect(suggestion.compose(const []), 'Đêm se lạnh ở chợ\n\nMình dạo chợ đêm.');
    });

    testWidgets('a hashtag can be left out before using the suggestion', (tester) async {
      String? result;
      await tester.pumpWidget(MaterialApp(
        home: Builder(
          builder: (context) => Scaffold(
            body: TextButton(
              onPressed: () async => result = await showModalBottomSheet<String>(
                context: context,
                builder: (_) => const PostSuggestionSheet(suggestion: suggestion),
              ),
              child: const Text('mở'),
            ),
          ),
        ),
      ));
      await tester.tap(find.text('mở'));
      await tester.pumpAndSettle();
      expect(find.text(S.aiWriteTitle), findsOneWidget);
      expect(find.text('Mình dạo chợ đêm.'), findsOneWidget);
      await tester.tap(find.text('#ChoDem'));
      await tester.pump();
      await tester.tap(find.byKey(const Key('use_suggestion')));
      await tester.pumpAndSettle();
      expect(result, 'Đêm se lạnh ở chợ\n\nMình dạo chợ đêm.\n\n#DaLat');
    });
  });
}
