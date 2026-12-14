import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/features/auth/data/saved_login.dart';
import 'package:tourv_mobile/features/auth/domain/auth_user.dart';
import 'package:tourv_mobile/features/auth/presentation/providers/auth_controller.dart';
import 'package:tourv_mobile/features/auth/presentation/screens/login_screen.dart';

/// Đăng nhập luôn thành công (không gọi API), ghi lại mật khẩu đã gửi.
class _FakeAuth extends AuthController {
  static final logins = <String>[];

  @override
  Future<AuthState> build() async => const AuthState.signedOut();

  @override
  Future<void> login({required String email, required String password, Future<void> Function()? beforeSignIn}) async {
    logins.add('$email/$password');
    if (beforeSignIn != null) await beforeSignIn();
    state = AsyncData(AuthState.signedIn(AuthUser(id: '1', email: email, fullName: 'A')));
  }
}

void main() {
  late MemorySavedLoginStore store;

  setUp(() {
    store = MemorySavedLoginStore();
    _FakeAuth.logins.clear();
  });

  Future<void> pumpLogin(WidgetTester tester) async {
    await tester.pumpWidget(ProviderScope(
      overrides: [
        savedLoginStoreProvider.overrideWithValue(store),
        authControllerProvider.overrideWith(_FakeAuth.new),
      ],
      child: const MaterialApp(home: LoginScreen()),
    ));
    await tester.pumpAndSettle();
  }

  Future<void> signIn(WidgetTester tester, {String? email, String? password}) async {
    if (email != null) await tester.enterText(find.byKey(const Key('login_email')), email);
    if (password != null) await tester.enterText(find.byKey(const Key('login_password')), password);
    await tester.tap(find.byKey(const Key('login_submit')));
    // the busy spinner keeps turning while the dialog is open, so pumpAndSettle would never settle
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 500));
  }

  testWidgets('the first successful sign-in asks to remember the password, and saving fills the form next time', (tester) async {
    await pumpLogin(tester);
    await signIn(tester, email: 'lan@tourv.vn', password: 'matkhau123');

    expect(find.text(S.savePasswordTitle), findsOneWidget);
    await tester.tap(find.byKey(const Key('save_password_yes')));
    await tester.pumpAndSettle();
    expect(store.saved?.email, 'lan@tourv.vn');
    expect(store.saved?.password, 'matkhau123');

    // next time: email and password are filled in and the box is ticked
    await tester.pumpWidget(const SizedBox());
    await pumpLogin(tester);
    expect(find.widgetWithText(TextFormField, 'lan@tourv.vn'), findsOneWidget);
    final box = tester.widget<Checkbox>(find.descendant(of: find.byKey(const Key('login_remember')), matching: find.byType(Checkbox)));
    expect(box.value, isTrue);
    await signIn(tester);
    expect(_FakeAuth.logins.last, 'lan@tourv.vn/matkhau123');
    expect(find.text(S.savePasswordTitle), findsNothing, reason: 'asked only once');
  });

  testWidgets('saying no is remembered: the question is not asked again for that email', (tester) async {
    await pumpLogin(tester);
    await signIn(tester, email: 'nam@tourv.vn', password: 'matkhau123');
    await tester.tap(find.byKey(const Key('save_password_no')));
    await tester.pumpAndSettle();
    expect(store.saved, isNull);

    await tester.pumpWidget(const SizedBox());
    await pumpLogin(tester);
    await signIn(tester, email: 'NAM@tourv.vn ', password: 'matkhau123');
    expect(find.text(S.savePasswordTitle), findsNothing);
    expect(store.saved, isNull);
  });

  testWidgets('unticking "Nhớ mật khẩu" and signing in forgets the saved password', (tester) async {
    store.saved = const SavedLogin(email: 'mai@tourv.vn', password: 'cu12345678');
    store.asked.add('mai@tourv.vn');
    await pumpLogin(tester);

    await tester.tap(find.byKey(const Key('login_remember')));
    await tester.pump();
    await signIn(tester);

    expect(_FakeAuth.logins.last, 'mai@tourv.vn/cu12345678');
    expect(store.saved, isNull);
  });

  testWidgets('ticking the box before signing in saves without asking', (tester) async {
    await pumpLogin(tester);
    await tester.tap(find.byKey(const Key('login_remember')));
    await tester.pump();
    await signIn(tester, email: 'vy@tourv.vn', password: 'matkhau999');

    expect(find.text(S.savePasswordTitle), findsNothing);
    expect(store.saved?.password, 'matkhau999');
  });

  test('a changed or reset password replaces the saved one; deleting the account forgets it', () async {
    final s = MemorySavedLoginStore(const SavedLogin(email: 'An@tourv.vn', password: 'cu12345678'));
    await s.replacePassword('other@tourv.vn', 'khac1234');
    expect(s.saved?.password, 'cu12345678');
    await s.replacePassword('an@tourv.vn', 'moi12345678');
    expect(s.saved?.password, 'moi12345678');
    await s.forget('other@tourv.vn');
    expect(s.saved, isNotNull);
    await s.forget('an@TOURV.vn');
    expect(s.saved, isNull);
  });
}
