import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';
import '../../../core/api/api_exception.dart';
import '../../../core/storage/token_storage.dart';
import '../domain/auth_user.dart';

final authRepositoryProvider = Provider<AuthRepository>(
  (ref) => AuthRepository(ref.watch(dioProvider), ref.watch(tokenStorageProvider)),
);

/// Kết quả gửi mã OTP: thời hạn mã và thời gian chờ trước khi được gửi lại.
class OtpSent {
  const OtpSent({required this.email, required this.expiresInSeconds, required this.resendAfterSeconds});

  final String email;
  final int expiresInSeconds;
  final int resendAfterSeconds;

  factory OtpSent.fromJson(Map<String, dynamic> j) => OtpSent(
        email: j['email'] as String,
        expiresInSeconds: (j['otpExpiresInSeconds'] as num).toInt(),
        resendAfterSeconds: (j['resendAfterSeconds'] as num).toInt(),
      );
}

class AuthRepository {
  AuthRepository(this._dio, this._tokens);

  final Dio _dio;
  final TokenStorage _tokens;

  Future<bool> hasSession() async => await _tokens.read() != null;

  Future<OtpSent> register({required String fullName, required String email, required String password, String? phoneNumber}) =>
      _call(() => _dio.post('/api/v1/auth/register',
          data: {'fullName': fullName, 'email': email, 'password': password, 'phoneNumber': phoneNumber})).then(OtpSent.fromJson);

  Future<OtpSent> resendOtp(String email) =>
      _call(() => _dio.post('/api/v1/auth/resend-otp', data: {'email': email})).then(OtpSent.fromJson);

  Future<AuthUser> verifyEmail({required String email, required String code}) =>
      _call(() => _dio.post('/api/v1/auth/verify-email', data: {'email': email, 'code': code})).then(_saveSession);

  Future<AuthUser> login({required String email, required String password}) =>
      _call(() => _dio.post('/api/v1/auth/login', data: {'email': email, 'password': password})).then(_saveSession);

  /// TK02: tài khoản được tạo ở lần đầu đăng nhập bằng Google.
  Future<AuthUser> loginWithGoogle(String idToken) =>
      _call(() => _dio.post('/api/v1/auth/google', data: {'idToken': idToken})).then(_saveSession);

  Future<AuthUser> me() => _call(() => _dio.get('/api/v1/me')).then(AuthUser.fromJson);

  Future<void> logout() async {
    final tokens = await _tokens.read();
    await _tokens.clear();
    if (tokens == null) return;
    try {
      await _dio.post('/api/v1/auth/logout', data: {'refreshToken': tokens.refreshToken});
    } on DioException {
      // Đã xóa token trên máy; nếu không gọi được server thì token tự hết hạn.
    }
  }

  Future<AuthUser> _saveSession(Map<String, dynamic> json) async {
    await _tokens.save(AuthTokens(
      accessToken: json['accessToken'] as String,
      refreshToken: json['refreshToken'] as String,
    ));
    return AuthUser.fromJson(json['user'] as Map<String, dynamic>);
  }

  Future<Map<String, dynamic>> _call(Future<Response<dynamic>> Function() request) async {
    try {
      final r = await request();
      return Map<String, dynamic>.from(r.data as Map);
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }
}
