import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/core/theme/app_theme.dart';
import 'package:tourv_mobile/features/social/data/social_repository.dart';
import 'package:tourv_mobile/features/social/domain/social_models.dart';
import 'package:tourv_mobile/features/social/presentation/widgets/social_widgets.dart';

/// Bài viết: nút Chia sẻ (ra ngoài), menu ⋯ của tác giả (sửa, chế độ, ẩn) và thẻ thời tiết.
Map<String, dynamic> _json({String visibility = 'public', bool mine = false, bool weather = true}) => {
      'id': 'p1',
      'author': {'id': 'u1', 'fullName': 'Gia Phong Phạm'},
      'content': 'Ghé Dinh Độc Lập hôm nay, trời đẹp.',
      'visibility': visibility,
      'createdAt': '2026-12-05T03:00:00Z',
      'places': [
        {'id': 'dl', 'name': 'Dinh Độc Lập', 'provinceName': 'TP. Hồ Chí Minh'},
      ],
      'images': [
        {'url': 'https://res.cloudinary.com/demo/dinh.jpg', 'width': 800, 'height': 600},
      ],
      'hashtags': <String>[],
      'likeCount': 7,
      'commentCount': 2,
      'shareCount': 0,
      'isMine': mine,
      if (weather) 'weather': {'icon': '01d', 'temperature': 31.0, 'description': 'nắng nhẹ'},
    };

class _FakeSocial extends SocialRepository {
  _FakeSocial() : super(Dio());
  final updates = <({String content, Audience visibility, bool keepWeather})>[];

  @override
  Future<Post> updatePost(String id, {required String content, required Audience visibility, bool keepWeather = true}) async {
    updates.add((content: content, visibility: visibility, keepWeather: keepWeather));
    return Post.fromJson({
      ..._json(visibility: visibility.name, mine: true, weather: keepWeather),
      'content': content,
    });
  }
}

void main() {
  late _FakeSocial repo;
  late List<(String, String)> shared;

  Future<void> pump(WidgetTester tester, Post initial, {double width = 360}) async {
    tester.view.physicalSize = Size(width * 3, 2400);
    tester.view.devicePixelRatio = 3;
    addTearDown(tester.view.reset);
    repo = _FakeSocial();
    shared = [];
    var post = initial;
    await tester.pumpWidget(ProviderScope(
      overrides: [
        socialRepositoryProvider.overrideWithValue(repo),
        shareTextProvider.overrideWithValue((text, subject) async => shared.add((text, subject))),
      ],
      child: MaterialApp(
        theme: TourVTheme.light,
        home: Scaffold(
          body: StatefulBuilder(
            builder: (context, setState) => SingleChildScrollView(
              child: PostCard(post: post, openOnTap: false, onChanged: (p) => setState(() => post = p)),
            ),
          ),
        ),
      ),
    ));
    await tester.pump();
  }

  testWidgets('a public post has Chia sẻ right of Đăng lại, and shares its text, places and weather', (tester) async {
    await pump(tester, Post.fromJson(_json()));
    expect(tester.takeException(), isNull, reason: 'the action row fits a 360 dp wide phone');
    final repost = tester.getCenter(find.byKey(const Key('repost_post')));
    final share = tester.getCenter(find.byKey(const Key('share_post')));
    expect(share.dx, greaterThan(repost.dx), reason: 'Chia sẻ is right of Đăng lại');
    expect((share.dy - repost.dy).abs(), lessThan(1));

    // the weather tag: icon + temperature next to the place
    expect(find.byKey(const Key('post_weather')), findsOneWidget);
    expect(find.text('31°C'), findsOneWidget);

    await tester.tap(find.byKey(const Key('share_post')));
    await tester.pump();
    expect(shared, hasLength(1));
    final (text, subject) = shared.single;
    expect(subject, S.sharePostSubject('Gia Phong Phạm'));
    expect(text, contains('Ghé Dinh Độc Lập hôm nay'));
    expect(text, contains('Địa điểm: Dinh Độc Lập'));
    expect(text, contains('Thời tiết lúc đăng: 31°C, nắng nhẹ'));
    expect(text, contains('https://res.cloudinary.com/demo/dinh.jpg'));
  });

  testWidgets('posts that are not public cannot be shared outside', (tester) async {
    await pump(tester, Post.fromJson(_json(visibility: 'followers', weather: false)));
    expect(find.byKey(const Key('share_post')), findsNothing);
    expect(find.byKey(const Key('post_weather')), findsNothing, reason: 'the weather tag is optional');
  });

  testWidgets("the author's menu hides the post, with undo", (tester) async {
    await pump(tester, Post.fromJson(_json(mine: true)));
    await tester.tap(find.byType(PopupMenuButton<String>));
    await tester.pumpAndSettle();
    expect(find.text(S.editPost), findsOneWidget);
    expect(find.text(S.postAudience(S.visibilityPublic)), findsOneWidget);
    expect(find.text(S.deletePost), findsOneWidget);
    await tester.tap(find.text(S.hidePost));
    await tester.pumpAndSettle();
    expect(repo.updates.single.visibility, Audience.private);
    expect(find.text(S.postHidden), findsOneWidget);
    expect(find.byIcon(Icons.lock_outline), findsOneWidget, reason: 'the card now shows "only me"');
    expect(find.byKey(const Key('share_post')), findsNothing);

    await tester.tap(find.text(S.undo));
    await tester.pumpAndSettle();
    expect(repo.updates.last.visibility, Audience.public);

    // the visibility sheet
    await tester.tap(find.byType(PopupMenuButton<String>));
    await tester.pumpAndSettle();
    await tester.tap(find.text(S.postAudience(S.visibilityPublic)));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('audience_followers')));
    await tester.pumpAndSettle();
    expect(repo.updates.last.visibility, Audience.followers);
  });

  testWidgets('editing changes the text and can drop the weather tag', (tester) async {
    await pump(tester, Post.fromJson(_json(mine: true)));
    await tester.tap(find.byType(PopupMenuButton<String>));
    await tester.pumpAndSettle();
    await tester.tap(find.text(S.editPost));
    await tester.pumpAndSettle();
    expect(find.text(S.editPostNote), findsOneWidget);
    await tester.enterText(find.byKey(const Key('edit_post_content')), 'Dinh Độc Lập buổi sáng rất đông.');
    await tester.tap(find.byKey(const Key('edit_post_keep_weather')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('edit_post_save')));
    await tester.pumpAndSettle();

    expect(repo.updates.single, (content: 'Dinh Độc Lập buổi sáng rất đông.', visibility: Audience.public, keepWeather: false));
    expect(find.text('Dinh Độc Lập buổi sáng rất đông.'), findsOneWidget);
    expect(find.byKey(const Key('post_weather')), findsNothing);
    expect(find.text(S.postUpdated), findsOneWidget);
  });

  test('weather codes map to day and night icons', () {
    expect(weatherIconData('01d'), Icons.wb_sunny);
    expect(weatherIconData('01n'), Icons.nightlight_round);
    expect(weatherIconData('10d'), Icons.water_drop_outlined);
    expect(weatherIconData('11n'), Icons.thunderstorm_outlined);
    expect(const PostWeather(icon: '03d', temperature: 27.6, description: 'mây').temperatureLabel, '28°C');
  });
}
