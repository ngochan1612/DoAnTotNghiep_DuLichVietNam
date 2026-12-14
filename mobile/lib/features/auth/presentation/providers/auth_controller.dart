import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/api/api_client.dart';
import '../../../../core/api/api_exception.dart';
import '../../../../core/push/push_service.dart';
import '../../../../core/storage/local_store.dart';
import '../../data/auth_repository.dart';
import '../../data/google_auth.dart';
import '../../domain/auth_user.dart';

final authControllerProvider = AsyncNotifierProvider<AuthController, AuthState>(AuthController.new);

/// Quản lý phiên đăng nhập. Widget chỉ gọi controller, không gọi API trực tiếp.
class AuthController extends AsyncNotifier<AuthState> {
  AuthRepository get _repo => ref.read(authRepositoryProvider);

  @override
  Future<AuthState> build() async {
    final sub = ref.read(sessionExpiredProvider).stream.listen((_) {
      unawaited(LocalStore.clearSafetyUserData());
      state = const AsyncData(AuthState.signedOut());
    });
    ref.onDispose(sub.cancel);

    if (!await _repo.hasSession()) return const AuthState.signedOut();
    try {
      final user = await _repo.me();
      await LocalStore.ensureSafetyOwner(user.id);
      return AuthState.signedIn(user);
    } on ApiException catch (e) {
      // Mất mạng lúc mở app: vẫn cho vào như khách, không xóa phiên.
      if (e.statusCode == null) return const AuthState.guest();
      await LocalStore.clearSafetyUserData();
      return const AuthState.signedOut();
    }
  }

  Future<OtpSent> register({required String fullName, required String email, required String password, String? phoneNumber}) =>
      _repo.register(fullName: fullName, email: email, password: password, phoneNumber: phoneNumber);

  Future<OtpSent> resendOtp(String email) => _repo.resendOtp(email);

  Future<void> verifyEmail({required String email, required String code}) async {
    final user = await _repo.verifyEmail(email: email, code: code);
    await LocalStore.ensureSafetyOwner(user.id);
    state = AsyncData(AuthState.signedIn(user));
  }

  /// beforeSignIn: chạy sau khi đăng nhập thành công, trước khi vào app (màn hình đăng nhập hỏi "Nhớ mật khẩu?").
  Future<void> login({required String email, required String password, Future<void> Function()? beforeSignIn}) async {
    final user = await _repo.login(email: email, password: password);
    await LocalStore.ensureSafetyOwner(user.id);
    if (beforeSignIn != null) await beforeSignIn();
    state = AsyncData(AuthState.signedIn(user));
  }

  /// TK02 bằng Google. Trả false khi người dùng đóng hộp chọn tài khoản.
  Future<bool> loginWithGoogle() async {
    final idToken = await ref.read(googleAuthProvider).idToken();
    if (idToken == null) return false;
    final user = await _repo.loginWithGoogle(idToken);
    await LocalStore.ensureSafetyOwner(user.id);
    state = AsyncData(AuthState.signedIn(user));
    return true;
  }

  /// Cập nhật tên/ảnh trong phiên hiện tại ngay sau khi sửa hồ sơ (TK04) để SMS SOS không dùng tên cũ.
  void updateUserProfile({required String fullName, String? avatarUrl}) {
    final current = state.value?.user;
    if (current == null) return;
    state = AsyncData(AuthState.signedIn(current.copyWith(fullName: fullName, avatarUrl: () => avatarUrl)));
  }

  void continueAsGuest() => state = const AsyncData(AuthState.guest());

  Future<void> logout() async {
    // Gỡ token FCM khi còn phiên (cần access token), rồi mới xóa phiên và dữ liệu SOS/danh bạ trên máy.
    await ref.read(pushServiceProvider).unregister();
    await ref.read(googleAuthProvider).signOut();
    await _repo.logout();
    await LocalStore.clearSafetyUserData();
    state = const AsyncData(AuthState.signedOut());
  }
}
