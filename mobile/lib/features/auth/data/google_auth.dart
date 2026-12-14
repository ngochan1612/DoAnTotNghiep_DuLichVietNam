import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:google_sign_in/google_sign_in.dart';

import '../../../core/config/app_config.dart';

final googleAuthProvider = Provider<GoogleAuthService>((ref) => GoogleAuthService());

/// TK02 bằng Google: app chỉ lấy Google ID token trên máy; backend (/auth/google) kiểm tra chữ ký và audience.
/// Cần GOOGLE_SERVER_CLIENT_ID (client "Web") và một client Android khai báo package name + SHA-1 trong Google Cloud.
class GoogleAuthService {
  bool _initialized = false;

  static bool get isConfigured => AppConfig.googleServerClientId.isNotEmpty;

  Future<void> _init() async {
    if (_initialized) return;
    await GoogleSignIn.instance.initialize(serverClientId: AppConfig.googleServerClientId);
    _initialized = true;
  }

  /// Null khi người dùng đóng hộp chọn tài khoản.
  Future<String?> idToken() async {
    await _init();
    try {
      final account = await GoogleSignIn.instance.authenticate();
      return account.authentication.idToken;
    } on GoogleSignInException catch (e) {
      if (e.code == GoogleSignInExceptionCode.canceled) return null;
      rethrow;
    }
  }

  /// Khi đăng xuất: lần sau được chọn lại tài khoản Google.
  Future<void> signOut() async {
    if (!_initialized) return;
    try {
      await GoogleSignIn.instance.signOut();
    } catch (_) {
      // Không quan trọng: phiên TourV đã bị xóa.
    }
  }
}
