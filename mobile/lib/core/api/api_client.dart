import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../config/app_config.dart';
import '../storage/token_storage.dart';

final tokenStorageProvider = Provider<TokenStorage>((ref) => TokenStorage());

/// Báo cho tầng auth biết phiên đã hết hạn (refresh token không còn dùng được).
final sessionExpiredProvider = Provider<SessionExpiredNotifier>((ref) => SessionExpiredNotifier());

class SessionExpiredNotifier {
  final _controller = StreamController<void>.broadcast();
  Stream<void> get stream => _controller.stream;
  void notify() => _controller.add(null);
}

final dioProvider = Provider<Dio>((ref) {
  final storage = ref.watch(tokenStorageProvider);
  final expired = ref.watch(sessionExpiredProvider);
  return createApiDio(storage, onSessionExpired: expired.notify);
});

Dio _baseDio(String baseUrl) => Dio(BaseOptions(
      baseUrl: baseUrl,
      connectTimeout: AppConfig.connectTimeout,
      receiveTimeout: AppConfig.receiveTimeout,
      contentType: Headers.jsonContentType,
      responseType: ResponseType.json,
    ));

/// Dio dùng chung: tự gắn access token, gặp 401 thì đổi refresh token một lần rồi gọi lại.
Dio createApiDio(TokenStorage storage, {required void Function() onSessionExpired, String? baseUrl, HttpClientAdapter? adapter}) {
  final url = baseUrl ?? AppConfig.apiBaseUrl;
  final dio = _baseDio(url);
  final refreshDio = _baseDio(url); // không có interceptor, tránh vòng lặp
  if (adapter != null) {
    dio.httpClientAdapter = adapter;
    refreshDio.httpClientAdapter = adapter;
  }
  Future<String?>? refreshing; // gộp nhiều request 401 cùng lúc thành một lần refresh

  Future<String?> refresh() async {
    final tokens = await storage.read();
    if (tokens == null) return null;
    try {
      final r = await refreshDio.post<Map<String, dynamic>>('/api/v1/auth/refresh',
          data: {'refreshToken': tokens.refreshToken});
      final data = r.data!;
      final next = AuthTokens(
        accessToken: data['accessToken'] as String,
        refreshToken: data['refreshToken'] as String,
      );
      await storage.save(next);
      return next.accessToken;
    } on DioException catch (e) {
      final code = e.response?.statusCode;
      if (code == 401 || code == 403) {
        await storage.clear();
        onSessionExpired();
      }
      return null;
    }
  }

  // Not a QueuedInterceptor: retrying inside onError of a queued one can deadlock.
  // Concurrent 401s are merged through the shared `refreshing` future instead.
  dio.interceptors.add(InterceptorsWrapper(
    onRequest: (options, handler) async {
      final tokens = await storage.read();
      if (tokens != null && !options.path.contains('/auth/')) {
        options.headers['Authorization'] = 'Bearer ${tokens.accessToken}';
      }
      handler.next(options);
    },
    onError: (error, handler) async {
      final request = error.requestOptions;
      final isAuthCall = request.path.contains('/auth/');
      if (error.response?.statusCode != 401 || isAuthCall || request.extra['retried'] == true) {
        return handler.next(error);
      }

      refreshing ??= refresh().whenComplete(() => refreshing = null);
      final newAccess = await refreshing;
      if (newAccess == null) return handler.next(error);

      request.headers['Authorization'] = 'Bearer $newAccess';
      request.extra['retried'] = true;
      if (request.data is FormData) {
        request.data = (request.data as FormData).clone();
      }
      try {
        handler.resolve(await dio.fetch(request));
      } on DioException catch (e) {
        handler.next(e);
      }
    },
  ));
  return dio;
}
