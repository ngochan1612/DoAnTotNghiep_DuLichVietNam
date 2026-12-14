import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/api/api_exception.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/core/theme/app_theme.dart';
import 'package:tourv_mobile/features/ai/chatbot_screen.dart';

/// Answers from a list; records what the app sent.
class _FakeChat extends ChatRepository {
  _FakeChat(this.replies) : super(Dio());
  final List<Object> replies;
  final sent = <List<Map<String, dynamic>>>[];

  @override
  Future<ChatReply> ask(List<ChatMessage> conversation) async {
    sent.add([for (final m in conversation) m.toJson()]);
    final r = replies.removeAt(0);
    if (r is ApiException) throw r;
    return r as ChatReply;
  }
}

void main() {
  test('reply JSON with the TourV places it mentions', () {
    final r = ChatReply.fromJson({
      'answer': 'Ghé Cà Phê Xe nhé.',
      'places': [
        {'id': 'c1', 'name': 'Cà Phê Xe', 'categoryName': 'Cà phê', 'provinceName': 'TP. Hồ Chí Minh', 'thumbnailUrl': null},
      ],
      'model': 'llama3.2:3b',
      'latencyMs': 1700,
    });
    expect(r.places.single.name, 'Cà Phê Xe');
  });

  testWidgets('asking shows the answer with its places, the history is sent, an error keeps the screen usable', (tester) async {
    final fake = _FakeChat([
      const ChatReply(answer: 'Bạn thử Cà Phê Xe nhé.', places: [ChatPlace(id: 'c1', name: 'Cà Phê Xe', categoryName: 'Cà phê')]),
      ApiException('Bạn đã dùng gợi ý AI 30 lần trong 1 giờ qua. Vui lòng thử lại sau.', statusCode: 429),
    ]);
    await tester.pumpWidget(ProviderScope(
      overrides: [chatRepositoryProvider.overrideWithValue(fake)],
      child: MaterialApp(theme: TourVTheme.light, home: const ChatbotScreen()),
    ));
    expect(find.text(S.chatWelcome), findsOneWidget);

    await tester.tap(find.text(S.chatExamples.first));
    await tester.pumpAndSettle();
    expect(find.text(S.chatExamples.first), findsOneWidget, reason: 'the question is now a bubble');
    expect(find.text('Bạn thử Cà Phê Xe nhé.'), findsOneWidget);
    expect(find.widgetWithText(ActionChip, 'Cà Phê Xe'), findsOneWidget);

    await tester.enterText(find.byKey(const Key('chat_input')), 'Còn quán nào khác?');
    await tester.tap(find.byKey(const Key('chat_send')));
    await tester.pumpAndSettle();
    expect(fake.sent.last.map((m) => m['role']), ['user', 'assistant', 'user'], reason: 'the conversation so far goes with the question');
    expect(find.text('Bạn đã dùng gợi ý AI 30 lần trong 1 giờ qua. Vui lòng thử lại sau.'), findsOneWidget);
    expect(find.widgetWithText(ChatBubble, 'Còn quán nào khác?'), findsNothing, reason: 'a failed question is removed from sent bubbles');
    expect(find.widgetWithText(TextField, 'Còn quán nào khác?'), findsOneWidget, reason: 'failed question is restored into the input box so the user can retry');
    expect(tester.takeException(), isNull);
  });

  test('the post menu asks about the tagged places only (names, at most 3), never the post text', () {
    expect(S.askAboutPlaces(['Dinh Độc Lập']),
        'Kể cho mình về Dinh Độc Lập: nên đi lúc nào, giá cả ra sao, gần đó có gì hay?');
    expect(S.askAboutPlaces(['A', 'B', 'C', 'D']), startsWith('Kể cho mình về A, B và C:'));
  });

  testWidgets('a question from a post is filled in, and only sent when the user taps send', (tester) async {
    final fake = _FakeChat([const ChatReply(answer: 'Nên đi buổi sáng.', places: [])]);
    final q = S.askAboutPlaces(['Dinh Độc Lập']);
    await tester.pumpWidget(ProviderScope(
      overrides: [chatRepositoryProvider.overrideWithValue(fake)],
      child: MaterialApp(theme: TourVTheme.light, home: ChatbotScreen(initialQuestion: q)),
    ));
    expect(find.widgetWithText(TextField, q), findsOneWidget);
    expect(fake.sent, isEmpty);

    await tester.tap(find.byKey(const Key('chat_send')));
    await tester.pumpAndSettle();
    expect(fake.sent.single.last['content'], q);
    expect(find.text('Nên đi buổi sáng.'), findsOneWidget);
  });
}

