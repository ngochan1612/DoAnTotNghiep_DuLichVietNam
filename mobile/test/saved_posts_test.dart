import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/features/social/domain/social_models.dart';
import 'package:tourv_mobile/features/social/presentation/widgets/social_widgets.dart';

/// Lưu bài viết để đọc lại: nút 🔖 trên bài, danh sách "Bài viết đã lưu" chỉ mình thấy.
Map<String, dynamic> _json({bool? saved}) => {
      'id': 'p1',
      'author': {'id': 'u1', 'fullName': 'Lan Hồ'},
      'content': 'Hoàng hôn trên biển',
      'visibility': 'public',
      'createdAt': '2026-12-03T10:00:00Z',
      'likeCount': 0,
      'commentCount': 0,
      'shareCount': 0,
      'isMine': false,
      'savedByMe': ?saved,
    };

void main() {
  test('a post says whether the viewer saved it; other changes keep it', () {
    expect(Post.fromJson(_json()).savedByMe, isFalse);
    final saved = Post.fromJson(_json(saved: true));
    expect(saved.savedByMe, isTrue);
    expect(saved.reacted(Reaction.love).savedByMe, isTrue, reason: 'reacting keeps the bookmark');
    expect(saved.copyWith(savedByMe: false).savedByMe, isFalse);
  });

  testWidgets('the post card shows an empty or filled bookmark', (tester) async {
    Future<void> pump(bool saved) => tester.pumpWidget(MaterialApp(
          home: Scaffold(body: SingleChildScrollView(child: PostCard(post: Post.fromJson(_json(saved: saved)), openOnTap: false))),
        ));
    await pump(false);
    expect(find.byIcon(Icons.bookmark_border), findsOneWidget);
    expect(find.byTooltip(S.savePost), findsOneWidget);
    await pump(true);
    expect(find.byIcon(Icons.bookmark), findsOneWidget);
    expect(find.byTooltip(S.unsavePost), findsOneWidget);
  });
}
