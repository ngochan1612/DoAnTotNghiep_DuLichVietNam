import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/features/social/domain/social_models.dart';
import 'package:tourv_mobile/features/social/presentation/widgets/reaction_widgets.dart';

/// XH03: 6 cảm xúc như bản cũ. Nhấn = Thích, nhấn giữ = chọn cảm xúc khác.
Post _post({int likeCount = 3, Object? myReaction, List<String>? top, bool? likedByMe}) => Post.fromJson({
      'id': 'p1',
      'author': {'id': 'u1', 'fullName': 'Chi Lê'},
      'content': 'Đồi chè',
      'visibility': 'public',
      'createdAt': '2026-12-01T00:00:00Z',
      'likeCount': likeCount,
      'commentCount': 0,
      'shareCount': 0,
      'isMine': false,
      'likedByMe': ?likedByMe,
      'myReaction': ?myReaction,
      'topReactions': ?top,
    });

void main() {
  test('six reactions in the order of the old app, each with its own name', () {
    expect(Reaction.values.map((r) => r.emoji).join(), '👍❤️🤔😮😡😢');
    expect(Reaction.values.map(reactionLabel), ['Thích', 'Yêu thích', 'Tò mò', 'Bất ngờ', 'Phẫn nộ', 'Tiếc nuối']);
  });

  test('a post reads its reaction and its most given ones from the API', () {
    final p = _post(myReaction: 'surprised', top: ['love', 'surprised', 'haha']);
    expect(p.myReaction, Reaction.surprised);
    expect(p.likedByMe, isTrue);
    expect(p.topReactions, [Reaction.love, Reaction.surprised], reason: 'unknown reactions are skipped');
    expect(_post(likedByMe: true).myReaction, Reaction.like, reason: 'an older API only says "liked"');
    expect(_post().myReaction, isNull);
  });

  test('changing a reaction keeps the total, taking it back lowers it', () {
    final liked = _post(likeCount: 3, top: ['like']).reacted(Reaction.like);
    expect(liked.likeCount, 4);
    final sad = liked.reacted(Reaction.sad);
    expect(sad.likeCount, 4);
    expect(sad.myReaction, Reaction.sad);
    expect(sad.topReactions, [Reaction.like, Reaction.sad]);
    final none = sad.reacted(null);
    expect(none.likeCount, 3);
    expect(none.myReaction, isNull);
    expect(_post(likeCount: 1, myReaction: 'love', top: ['love']).reacted(null).topReactions, isEmpty);
  });

  Future<List<Reaction?>> pumpButton(WidgetTester tester, Reaction? current) async {
    final picked = <Reaction?>[];
    await tester.pumpWidget(MaterialApp(
      home: Scaffold(
        body: Padding(
          padding: const EdgeInsets.only(top: 300),
          child: ReactionButton(reaction: current, onChanged: picked.add),
        ),
      ),
    ));
    return picked;
  }

  testWidgets('a tap likes, a tap on a liked post takes it back', (tester) async {
    var picked = await pumpButton(tester, null);
    expect(find.text(S.like), findsOneWidget);
    await tester.tap(find.byKey(const Key('reaction_button')));
    expect(picked, [Reaction.like]);

    picked = await pumpButton(tester, Reaction.love);
    expect(find.text('❤️'), findsOneWidget);
    expect(find.text('Yêu thích'), findsOneWidget);
    await tester.tap(find.byKey(const Key('reaction_button')));
    expect(picked, [null]);
  });

  testWidgets('holding the button shows the six reactions to choose from', (tester) async {
    final picked = await pumpButton(tester, null);
    await tester.longPress(find.byKey(const Key('reaction_button')));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('reaction_dock')), findsOneWidget);
    for (final r in Reaction.values) {
      expect(find.byKey(Key('reaction_${r.name}')), findsOneWidget);
    }
    await tester.tap(find.byKey(const Key('reaction_surprised')));
    await tester.pumpAndSettle();
    expect(picked, [Reaction.surprised]);
    expect(find.byKey(const Key('reaction_dock')), findsNothing, reason: 'the bar closes after a choice');

    // tapping outside closes the bar without reacting
    await tester.longPress(find.byKey(const Key('reaction_button')));
    await tester.pumpAndSettle();
    await tester.tapAt(const Offset(5, 5));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('reaction_dock')), findsNothing);
    expect(picked, [Reaction.surprised]);
  });

  testWidgets('choosing the current reaction again takes it back', (tester) async {
    final picked = await pumpButton(tester, Reaction.angry);
    await tester.longPress(find.byKey(const Key('reaction_button')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('reaction_angry')));
    expect(picked, [null]);
  });

  testWidgets('the summary shows the most given reactions and the total', (tester) async {
    await tester.pumpWidget(const MaterialApp(
      home: Scaffold(body: ReactionSummary(top: [Reaction.love, Reaction.like], total: 12)),
    ));
    expect(find.text('❤️'), findsOneWidget);
    expect(find.text('👍'), findsOneWidget);
    expect(find.text('12'), findsOneWidget);
    await tester.pumpWidget(const MaterialApp(home: Scaffold(body: ReactionSummary(top: [], total: 0))));
    expect(find.text('0'), findsNothing);
  });
}
