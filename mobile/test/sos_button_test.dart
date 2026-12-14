import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/features/safety/presentation/safety_screens.dart';
import 'package:tourv_mobile/features/safety/presentation/sos_controller.dart';

/// Không gọi mạng: chỉ đếm số lần app yêu cầu gửi SOS.
class _FakeSos extends SosController {
  int sent = 0;

  @override
  SosState build() => const SosState();

  @override
  Future<void> send(String myName) async => sent++;
}

/// AT02 (chốt 04/12/2026): giữ nút 3 giây là gửi ngay, không còn hộp đếm ngược 5 giây.
void main() {
  late _FakeSos sos;

  Future<void> pump(WidgetTester tester, {bool enabled = true}) async {
    sos = _FakeSos();
    await tester.pumpWidget(ProviderScope(
      overrides: [sosControllerProvider.overrideWith(() => sos)],
      child: MaterialApp(home: Scaffold(body: Center(child: SosButton(userName: 'An', enabled: enabled)))),
    ));
  }

  testWidgets('letting go before 3 seconds sends nothing', (tester) async {
    await pump(tester);
    final hold = await tester.startGesture(tester.getCenter(find.byKey(const Key('sos_button'))));
    await tester.pump(const Duration(milliseconds: 2500));
    await hold.up();
    await tester.pump(const Duration(seconds: 6));
    expect(sos.sent, 0);
  });

  testWidgets('holding 3 seconds sends at once, with no countdown dialog', (tester) async {
    await pump(tester);
    final hold = await tester.startGesture(tester.getCenter(find.byKey(const Key('sos_button'))));
    await tester.pump(); // first frame starts the 3-second hold animation
    await tester.pump(const Duration(milliseconds: 2900));
    expect(sos.sent, 0, reason: 'not yet at 2.9 s');
    await tester.pump(const Duration(milliseconds: 200));
    expect(sos.sent, 1);
    expect(find.byType(AlertDialog), findsNothing);
    await hold.up();
    await tester.pump();
  });

  testWidgets('a disabled button never sends', (tester) async {
    await pump(tester, enabled: false);
    final hold = await tester.startGesture(tester.getCenter(find.byKey(const Key('sos_button'))));
    await tester.pump(const Duration(seconds: 4));
    await hold.up();
    expect(sos.sent, 0);
  });
}
