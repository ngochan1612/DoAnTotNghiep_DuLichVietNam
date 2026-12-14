import 'dart:convert';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

/// Email và mật khẩu người dùng chọn "Nhớ mật khẩu" (TK02, chốt 06/12/2026).
class SavedLogin {
  const SavedLogin({required this.email, required this.password});

  final String email;
  final String password;
}

bool sameEmail(String a, String b) => a.trim().toLowerCase() == b.trim().toLowerCase();

/// Một tài khoản được nhớ trên máy (tài khoản đăng nhập gần nhất chọn Lưu), và danh sách email đã được hỏi
/// "Nhớ mật khẩu?" để chỉ hỏi ở lần đăng nhập thành công đầu tiên. Chỉ nằm trên máy, không gửi lên máy chủ.
abstract class SavedLoginStore {
  Future<SavedLogin?> read();
  Future<void> save(SavedLogin login);
  Future<void> clear();
  Future<bool> wasAsked(String email);
  Future<void> markAsked(String email);

  /// Đổi / đặt lại mật khẩu: nếu đang nhớ tài khoản này thì nhớ mật khẩu mới.
  Future<void> replacePassword(String email, String password) async {
    final saved = await read();
    if (saved != null && sameEmail(saved.email, email)) await save(SavedLogin(email: saved.email, password: password));
  }

  /// Xóa tài khoản (TK06): quên luôn mật khẩu đã nhớ của tài khoản đó.
  Future<void> forget(String email) async {
    final saved = await read();
    if (saved != null && sameEmail(saved.email, email)) await clear();
  }
}

/// Lưu trong Android Keystore / iOS Keychain (đã mã hóa), như token đăng nhập.
class SecureSavedLoginStore extends SavedLoginStore {
  SecureSavedLoginStore([FlutterSecureStorage? storage]) : _storage = storage ?? const FlutterSecureStorage();

  static const _emailKey = 'saved_login_email';
  static const _passwordKey = 'saved_login_password';
  static const _askedKey = 'saved_login_asked';
  static const maxAsked = 20;

  final FlutterSecureStorage _storage;

  @override
  Future<SavedLogin?> read() async {
    final email = await _storage.read(key: _emailKey);
    final password = await _storage.read(key: _passwordKey);
    return email != null && password != null ? SavedLogin(email: email, password: password) : null;
  }

  @override
  Future<void> save(SavedLogin login) async {
    await _storage.write(key: _emailKey, value: login.email.trim());
    await _storage.write(key: _passwordKey, value: login.password);
  }

  @override
  Future<void> clear() async {
    await _storage.delete(key: _emailKey);
    await _storage.delete(key: _passwordKey);
  }

  Future<List<String>> _asked() async {
    final raw = await _storage.read(key: _askedKey);
    if (raw == null) return [];
    try {
      return (jsonDecode(raw) as List).cast<String>();
    } catch (_) {
      return [];
    }
  }

  @override
  Future<bool> wasAsked(String email) async => (await _asked()).contains(email.trim().toLowerCase());

  @override
  Future<void> markAsked(String email) async {
    final key = email.trim().toLowerCase();
    final asked = (await _asked())..remove(key)..insert(0, key);
    await _storage.write(key: _askedKey, value: jsonEncode(asked.take(maxAsked).toList()));
  }
}

/// Bản trong bộ nhớ cho test.
class MemorySavedLoginStore extends SavedLoginStore {
  MemorySavedLoginStore([this.saved]);

  SavedLogin? saved;
  final asked = <String>{};

  @override
  Future<SavedLogin?> read() async => saved;

  @override
  Future<void> save(SavedLogin login) async => saved = login;

  @override
  Future<void> clear() async => saved = null;

  @override
  Future<bool> wasAsked(String email) async => asked.contains(email.trim().toLowerCase());

  @override
  Future<void> markAsked(String email) async => asked.add(email.trim().toLowerCase());
}

final savedLoginStoreProvider = Provider<SavedLoginStore>((ref) => SecureSavedLoginStore());
