import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/theme/app_theme.dart';
import 'package:tourv_mobile/core/theme/scroll_behavior.dart';

/// Thanh trượt dọc kéo được trên mọi danh sách; danh sách ngang không có.
void main() {
  testWidgets('long vertical lists get a draggable scrollbar, horizontal ones do not', (tester) async {
    final controller = ScrollController();
    addTearDown(controller.dispose);
    await tester.pumpWidget(MaterialApp(
      theme: TourVTheme.light,
      scrollBehavior: const TourVScrollBehavior(),
      home: Scaffold(
        body: ListView(controller: controller, children: [
          SizedBox(
            height: 80,
            child: ListView(scrollDirection: Axis.horizontal, children: [for (var i = 0; i < 20; i++) SizedBox(width: 100, child: Text('Ảnh $i'))]),
          ),
          for (var i = 0; i < 200; i++) SizedBox(height: 60, child: Text('Bài viết $i')),
        ]),
      ),
    ));

    expect(find.byType(Scrollbar), findsOneWidget, reason: 'only the vertical list');
    expect(tester.widget<Scrollbar>(find.byType(Scrollbar)).interactive, isTrue);

    // Drag the thumb from the top-right edge to the bottom: the list jumps far down.
    final size = tester.getSize(find.byType(Scaffold));
    final scroll = await tester.startGesture(tester.getCenter(find.byType(ListView).first)); // show the thumb
    await scroll.moveBy(const Offset(0, -20));
    await tester.pump(const Duration(milliseconds: 300));
    await scroll.up();
    await tester.pump(const Duration(milliseconds: 300));
    final gesture = await tester.startGesture(Offset(size.width - 4, 30));
    await tester.pump(const Duration(milliseconds: 50));
    await gesture.moveBy(Offset(0, size.height / 2));
    await tester.pump();
    await gesture.up();
    await tester.pumpAndSettle();
    expect(controller.offset, greaterThan(controller.position.maxScrollExtent / 3));
  });
}
