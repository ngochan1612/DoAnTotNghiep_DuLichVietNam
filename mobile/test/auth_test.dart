import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import 'package:tourv_mobile/core/api/api_exception.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/core/router/app_router.dart';
import 'package:tourv_mobile/features/auth/domain/auth_user.dart';
import 'package:tourv_mobile/features/auth/presentation/screens/login_screen.dart';
import 'package:tourv_mobile/features/auth/presentation/widgets/auth_scaffold.dart';

void main() {
  group('ApiException', () {
    test('reads the Vietnamese title, code and field errors from ProblemDetails', () {
      final e = ApiException.fromResponse(400, {
        'title': 'Dữ liệu không hợp lệ.',
        'status': 400,
        'code': 'validation_failed',
        'errors': {
          'password': ['Mật khẩu phải có ít nhất 8 ký tự, gồm cả chữ và số.'],
        },
      });
      expect(e.message, 'Dữ liệu không hợp lệ.');
      expect(e.code, 'validation_failed');
      expect(e.fieldError('password'), startsWith('Mật khẩu'));
    });

    test('connection errors become a Vietnamese network message', () {
      final e = ApiException.fromDio(DioException(
        requestOptions: RequestOptions(path: '/x'),
        type: DioExceptionType.connectionError,
      ));
      expect(e.message, S.networkError);
      expect(e.statusCode, isNull);
    });
  });

  group('AuthValidators', () {
    test('password needs 8 characters with letters and digits (same rule as backend)', () {
      expect(AuthValidators.newPassword('abc12345'), isNull);
      expect(AuthValidators.newPassword('abc1234'), S.passwordRule);
      expect(AuthValidators.newPassword('abcdefgh'), S.passwordRule);
      expect(AuthValidators.newPassword('12345678'), S.passwordRule);
    });

    test('otp must be exactly six digits', () {
      expect(AuthValidators.otp('123456'), isNull);
      expect(AuthValidators.otp('12345'), S.otpRule);
      expect(AuthValidators.otp('12a456'), S.otpRule);
    });
  });

  group('authRedirect', () {
    const user = AuthUser(id: '1', email: 'a@b.vn', fullName: 'A');

    test('loading goes to splash', () {
      expect(authRedirect(const AsyncLoading(), Routes.feed), Routes.splash);
    });

    test('signed out users can only see auth pages', () {
      const out = AsyncData(AuthState.signedOut());
      expect(authRedirect(out, Routes.feed), Routes.login);
      expect(authRedirect(out, Routes.register), isNull);
    });

    test('signed in users and guests leave the auth pages', () {
      expect(authRedirect(const AsyncData(AuthState.signedIn(user)), Routes.login), Routes.feed);
      expect(authRedirect(const AsyncData(AuthState.guest()), Routes.login), Routes.feed);
      expect(authRedirect(const AsyncData(AuthState.guest()), Routes.explore), isNull);
    });
  });

  testWidgets('login form validates fields before calling the API', (tester) async {
    await tester.pumpWidget(const ProviderScope(child: MaterialApp(home: LoginScreen())));

    await tester.tap(find.byKey(const Key('login_submit')));
    await tester.pump();
    expect(find.text(S.emailRequired), findsOneWidget);
    expect(find.text(S.passwordRequired), findsOneWidget);

    await tester.enterText(find.byKey(const Key('login_email')), 'khong-phai-email');
    await tester.tap(find.byKey(const Key('login_submit')));
    await tester.pump();
    expect(find.text(S.emailInvalid), findsOneWidget);
    expect(find.text(S.continueAsGuest), findsOneWidget);
  });
}
