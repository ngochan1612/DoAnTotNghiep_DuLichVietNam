import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/api/api_exception.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/core/widgets/state_views.dart';

void main() {
  Widget host(Widget child) => MaterialApp(home: Scaffold(body: child));

  testWidgets('loading shows a skeleton, not a spinner', (tester) async {
    await tester.pumpWidget(host(const SkeletonList()));
    expect(find.byKey(const Key('skeleton_list')), findsOneWidget);
    expect(find.byType(CircularProgressIndicator), findsNothing);
  });

  testWidgets('empty state guides the user and runs its action', (tester) async {
    var tapped = false;
    await tester.pumpWidget(host(EmptyState(
      icon: Icons.inbox_outlined,
      title: 'Chưa có bài viết',
      message: 'Đăng bài đầu tiên của bạn',
      actionLabel: 'Đăng bài',
      onAction: () => tapped = true,
    )));
    expect(find.text('Chưa có bài viết'), findsOneWidget);
    await tester.tap(find.text('Đăng bài'));
    expect(tapped, isTrue);
  });

  testWidgets('error state shows the server message and retries', (tester) async {
    var retries = 0;
    await tester.pumpWidget(host(ErrorState(error: ApiException('Máy chủ đang bận', statusCode: 503), onRetry: () => retries++)));
    expect(find.text(S.errorTitle), findsOneWidget);
    expect(find.text('Máy chủ đang bận'), findsOneWidget);
    await tester.tap(find.text(S.retry));
    expect(retries, 1);
  });

  testWidgets('no connection says offline; other errors get a generic message', (tester) async {
    await tester.pumpWidget(host(ErrorState(error: ApiException(S.networkError), onRetry: () {})));
    expect(find.text(S.errorOfflineTitle), findsOneWidget);
    await tester.pumpWidget(host(ErrorState(error: StateError('x'))));
    expect(find.text(S.unknownError), findsOneWidget);
    expect(find.text(S.retry), findsNothing);
  });

  testWidgets('success toast appears with its message', (tester) async {
    await tester.pumpWidget(host(Builder(
      builder: (context) => TextButton(onPressed: () => showToast(context, 'Đã lưu'), child: const Text('go')),
    )));
    await tester.tap(find.text('go'));
    await tester.pump();
    expect(find.text('Đã lưu'), findsOneWidget);
    expect(find.byIcon(Icons.check_circle_rounded), findsOneWidget);
  });
}
