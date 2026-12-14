import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/theme/app_theme.dart';

void main() {
  // The theme makes FilledButton as wide as its parent (Size.fromHeight). In AppBar.actions (no width limit) and
  // ListTile.trailing (the button would take the whole tile) that layout fails: the compose screen lost its title,
  // its "Đăng" button and a working back button, and the safety tab was blank. Those places use compactFilled.
  Widget composeLike() => Scaffold(
        appBar: AppBar(
          title: const Text('Bài viết mới'),
          actions: [FilledButton(style: TourVTheme.compactFilled, onPressed: () {}, child: const Text('Đăng'))],
        ),
        body: ListView(children: [
          ListTile(
            title: const Text('Cấp cứu'),
            subtitle: const Text('115'),
            trailing: FilledButton.tonal(style: TourVTheme.compactFilled, onPressed: () {}, child: const Text('Gọi')),
          ),
        ]),
      );

  testWidgets('compact buttons lay out in AppBar actions and ListTile.trailing, and back still works', (tester) async {
    await tester.pumpWidget(MaterialApp(
      theme: TourVTheme.light,
      home: Builder(
        builder: (context) => Scaffold(
          body: Center(
            child: TextButton(
              onPressed: () => Navigator.push(context, MaterialPageRoute<void>(builder: (_) => composeLike())),
              child: const Text('Mở'),
            ),
          ),
        ),
      ),
    ));
    await tester.tap(find.text('Mở'));
    await tester.pumpAndSettle();

    expect(tester.takeException(), isNull);
    expect(tester.getSize(find.text('Bài viết mới')).width, greaterThan(0));
    expect(find.text('Đăng').hitTestable(), findsOneWidget);
    expect(find.text('Gọi').hitTestable(), findsOneWidget);

    await tester.tap(find.byType(BackButton));
    await tester.pumpAndSettle();
    expect(find.text('Mở'), findsOneWidget);
  });
}
