import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/api/api_exception.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/features/places/domain/place_models.dart';
import 'package:tourv_mobile/features/places/presentation/providers/places_providers.dart';
import 'package:tourv_mobile/features/social/data/social_repository.dart';
import 'package:tourv_mobile/features/social/domain/social_models.dart';
import 'package:tourv_mobile/features/social/presentation/screens/compose_post_screen.dart';

class _Repository extends Fake implements SocialRepository {
  final drafts = <String?>[];
  String? failure;
  final submitted = <String>[];

  @override
  Future<Post> createPost({required String content, required List<String> placeIds,
      required List<UploadedImage> images, required Audience visibility, PostVideo? video,
      String? itineraryId, bool addWeather = false}) async {
    submitted.add(content);
    throw ApiException(S.networkError);
  }

  @override
  Future<MyProfile> myProfile() async => throw ApiException('Offline');

  @override
  Future<String> previewPost({required List<String> placeIds, String? draft}) async => draft ?? 'Điểm thử';

  @override
  Future<PostSuggestion> suggestPost({required List<String> placeIds, String? draft, required String approvedContent}) async {
    expect(approvedContent, draft ?? 'Điểm thử');
    expect(placeIds, ['test']);
    drafts.add(draft);
    if (failure != null) throw ApiException(failure!);
    return const PostSuggestion(title: 'Góc phố', content: 'Mình dạo phố.', hashtags: []);
  }
}

void main() {
  testWidgets('AI03 keeps the editable draft across cancel, retry and provider errors', (tester) async {
    final repo = _Repository();
    const place = PlaceSummary(id: 'test', name: 'Điểm thử', categoryId: 1,
      categoryName: 'Tham quan', latitude: 0, longitude: 0, rating: 0, ratingCount: 0);
    await tester.pumpWidget(ProviderScope(overrides: [
      socialRepositoryProvider.overrideWithValue(repo),
      placeWeatherProvider('test').overrideWith((ref) async => null),
    ], child: const MaterialApp(home: ComposePostScreen(initialPlace: place))));
    await tester.pumpAndSettle();
    final editor = find.byKey(const Key('post_content'));
    final ai = find.byKey(const Key('ai_write'));
    Future<void> suggest({bool consent = true}) async {
      await tester.ensureVisible(ai);
      await tester.tap(ai);
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 500));
      expect(find.text('Gửi nội dung cho Google Gemini?'), findsOneWidget);
      await tester.tap(consent ? find.byKey(const Key('approve_gemini')) : find.text('Quay lại soạn'));
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 500));
    }
    await suggest(consent: false);
    expect(repo.drafts, isEmpty);
    await suggest();
    expect(repo.drafts, [null]);
    await tester.tap(find.text(S.cancel));
    await tester.pumpAndSettle();
    await tester.enterText(editor, 'Bản nháp tiếng Việt');
    for (final message in [S.networkError, S.timeoutError]) {
      repo.failure = message;
      await suggest();
      expect(find.text(message), findsOneWidget);
      expect(tester.widget<TextField>(editor).controller!.text, 'Bản nháp tiếng Việt');
      await tester.pump(const Duration(seconds: 5));
      await tester.pumpAndSettle();
    }
    repo.failure = null;
    await suggest();
    await tester.tap(find.byKey(const Key('use_suggestion')));
    await tester.pumpAndSettle();
    expect(tester.widget<TextField>(editor).controller!.text, contains('Mình dạo phố.'));
    await tester.enterText(editor, 'Mình sửa lại trước khi đăng.');
    expect(find.text('Mình sửa lại trước khi đăng.'), findsOneWidget);
    expect(repo.drafts.length, 4);
    expect(repo.submitted, isEmpty);
    await tester.tap(find.byKey(const Key('submit_post')));
    await tester.pumpAndSettle();
    expect(repo.submitted, ['Mình sửa lại trước khi đăng.']);
    expect(tester.widget<TextField>(editor).controller!.text, repo.submitted.single);
  });
}
