import 'dart:async';

import 'package:firebase_core/firebase_core.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../features/auth/presentation/providers/auth_controller.dart';
import '../../features/social/data/social_repository.dart';
import '../router/app_router.dart';

/// Đường dẫn trong app khi người dùng bấm vào thông báo đẩy (dữ liệu do backend gửi: type, postId, targetId).
/// Cùng quy tắc với danh sách thông báo trong app.
String routeForPush(Map<String, dynamic> data) {
  final raw = '${data['type'] ?? ''}';
  final type = raw.isEmpty ? '' : raw[0].toLowerCase() + raw.substring(1);
  String? id(String key) {
    final v = '${data[key] ?? ''}';
    return v.isEmpty ? null : v;
  }

  final postId = id('postId');
  final targetId = id('targetId');
  final actorId = id('actorId');
  if (postId != null) return '/posts/$postId';
  // Cùng cách mở như khi bấm trong màn Thông báo.
  if (type.startsWith('season') && targetId != null) return '/seasons/$targetId';
  if (type.startsWith('safetyTimer')) return actorId != null ? '/users/$actorId' : '/safety';
  if (type == 'friendRequest') return '/friend-requests';
  if ((type == 'follow' || type == 'friendAccepted') && actorId != null) return '/users/$actorId';
  if (type.startsWith('sos') && targetId != null) return '/sos/$targetId';
  if (type.startsWith('proposal')) return '/my-proposals';
  if (type == 'groupItinerary' && targetId != null) return '/itineraries/$targetId';
  if (type == 'groupInvite' && targetId != null) return '/groups/$targetId';
  if (type == 'groupMemberInvite') return '/group-invites';
  if (type == 'groupExpense' && targetId != null) return '/groups/$targetId/expenses';
  if (type == 'groupMeetup' && targetId != null) return '/groups/$targetId';
  if (type == 'groupPoll' && targetId != null) return '/groups/$targetId/polls';
  return '/notifications';
}

/// Khởi tạo Firebase từ android/app/google-services.json. Không có file đó (chưa cấu hình) thì bỏ qua:
/// app vẫn nhận thông báo realtime qua SignalR khi đang mở, SOS vẫn có SMS dự phòng.
Future<bool> initFirebase() async {
  try {
    await Firebase.initializeApp();
    return true;
  } catch (e) {
    debugPrint('FCM tắt: chưa cấu hình Firebase ($e)');
    return false;
  }
}

/// Không phụ thuộc AuthController: AuthController.logout gọi PushService.unregister (tránh phụ thuộc vòng).
final pushServiceProvider = Provider<PushService>((ref) {
  final push = PushService(ref);
  ref.onDispose(push.dispose);
  return push;
});

/// Đăng ký token FCM mỗi khi có người dùng đăng nhập (kể cả phiên khôi phục lúc mở app).
final pushRegistrationProvider = Provider<void>((ref) {
  ref.listen(authControllerProvider.select((a) => a.value?.isSignedIn ?? false), (_, signedIn) {
    if (signedIn) ref.read(pushServiceProvider).register();
  }, fireImmediately: true);
});

/// XH07, AT02: đăng ký token FCM của máy với backend sau khi đăng nhập, gỡ khi đăng xuất,
/// mở đúng màn hình khi bấm vào thông báo.
class PushService {
  PushService(this._ref);

  final Ref _ref;
  final _subs = <StreamSubscription<dynamic>>[];
  String? _token;
  bool _listening = false;
  bool _signedIn = false;

  bool get enabled => Firebase.apps.isNotEmpty;

  Future<void> register() async {
    _signedIn = true;
    if (!enabled) return;
    try {
      final fm = FirebaseMessaging.instance;
      // Android 13+: hỏi quyền hiển thị thông báo.
      final settings = await fm.requestPermission();
      if (settings.authorizationStatus == AuthorizationStatus.denied) return;
      // Registration token (not the newer installation ID): the backend sends with FirebaseAdmin Message.Token.
      // ignore: deprecated_member_use
      final token = await fm.getToken();
      if (token != null) await _send(token);
      _listen(fm);
    } catch (e) {
      debugPrint('Không đăng ký được FCM: $e');
    }
  }

  /// Gọi trước khi xóa phiên đăng nhập (cần access token).
  Future<void> unregister() async {
    _signedIn = false;
    final token = _token;
    _token = null;
    if (!enabled || token == null) return;
    try {
      await _ref.read(socialRepositoryProvider).unregisterDevice(token);
    } catch (_) {
      // Token cũ sẽ bị backend bỏ khi FCM báo không còn hợp lệ.
    }
  }

  Future<void> _send(String token) async {
    _token = token;
    await _ref.read(socialRepositoryProvider).registerDevice(token);
  }

  void _listen(FirebaseMessaging fm) {
    if (_listening) return;
    _listening = true;
    // ignore: deprecated_member_use
    _subs.add(fm.onTokenRefresh.listen((t) {
      if (_signedIn) _send(t);
    }));
    // Bấm vào thông báo khi app đang chạy nền, hoặc app được mở từ thông báo.
    _subs.add(FirebaseMessaging.onMessageOpenedApp.listen((m) => _open(m.data)));
    fm.getInitialMessage().then((m) {
      if (m != null) _open(m.data);
    });
  }

  void _open(Map<String, dynamic> data) => _ref.read(routerProvider).push(routeForPush(data));

  void dispose() {
    for (final s in _subs) {
      s.cancel();
    }
  }
}
