import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:signalr_netcore/signalr_client.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../../core/api/api_client.dart';
import '../../../core/config/app_config.dart';
import '../../../core/storage/local_store.dart';
import '../../auth/presentation/providers/auth_controller.dart';
import '../data/safety_repository.dart';

final contactsProvider =
    FutureProvider.autoDispose<List<EmergencyContact>>((ref) => ref.watch(safetyRepositoryProvider).contacts());

/// SOS của người khác cần tôi giúp (tôi là liên hệ khẩn cấp hoặc cùng nhóm). Tải lại khi có cập nhật realtime.
final incomingSosProvider = FutureProvider.autoDispose<List<SosEvent>>((ref) {
  ref.watch(sosUpdatesProvider);
  return ref.watch(safetyRepositoryProvider).incomingSos();
});

/// Id của SOS vừa có cập nhật (hub /hubs/sos, sự kiện "sos").
final sosUpdatesProvider = StreamProvider<String>((ref) => ref.watch(sosRealtimeProvider).updates);

final sosRealtimeProvider = Provider<SosRealtime>((ref) {
  final realtime = SosRealtime(ref);
  ref.listen(authControllerProvider.select((a) => a.value?.isSignedIn ?? false), (_, signedIn) {
    signedIn ? realtime.start() : realtime.stop();
  }, fireImmediately: true);
  ref.onDispose(realtime.stop);
  return realtime;
});

class SosRealtime {
  SosRealtime(this._ref);
  final Ref _ref;
  HubConnection? _connection;
  final _updates = StreamController<String>.broadcast();
  Stream<String> get updates => _updates.stream;

  Future<void> start() async {
    if (_connection != null) return;
    final storage = _ref.read(tokenStorageProvider);
    final connection = HubConnectionBuilder()
        .withUrl('${AppConfig.apiBaseUrl}/hubs/sos',
            options: HttpConnectionOptions(
              accessTokenFactory: () async => (await storage.read())?.accessToken ?? '',
              requestTimeout: 15000,
            ))
        .withAutomaticReconnect()
        .build();
    connection.on('sos', (args) {
      final payload = args?.isNotEmpty == true ? args!.first : null;
      if (payload is Map && payload['eventId'] != null) _updates.add('${payload['eventId']}');
    });
    _connection = connection;
    try {
      await connection.start();
    } catch (_) {
      if (_connection == connection) _connection = null;
      // Mất mạng: cho phép start() thử kết nối lại lần sau; các màn hình SOS vẫn tải lại định kỳ.
    }
  }

  Future<void> stop() async {
    final c = _connection;
    _connection = null;
    if (c != null) {
      try {
        await c.stop();
      } catch (_) {}
    }
  }
}

/// DD03: số hỗ trợ của tỉnh (112, số quốc gia, đường dây nóng du lịch). Đồng bộ theo version, lưu Hive để dùng offline.
final provinceHotlinesProvider = FutureProvider.autoDispose.family<List<Hotline>, int?>(
  (ref, provinceId) => ref.watch(safetyRepositoryProvider).syncHotlines(provinceId),
);

/// Mở trình quay số với số điền sẵn (không tự gọi).
Future<bool> dial(String number) => launchUrl(Uri(scheme: 'tel', path: number));

/// Mở bản đồ tại một vị trí.
Future<bool> openMapAt(double lat, double lng) => launchUrl(
      Uri.parse('https://maps.google.com/?q=${lat.toStringAsFixed(6)},${lng.toStringAsFixed(6)}'),
      mode: LaunchMode.externalApplication,
    );

/// Số khẩn cấp đầu tiên của danh bạ đã tải (112 đứng đầu theo quy tắc AT03), lấy từ bảng Hotlines.
Hotline? firstEmergencyNumber(SafetyRepository repo) {
  for (final provinceId in [savedDirectoryProvince(), null]) {
    final list = repo.cachedHotlines(provinceId);
    if (list.isNotEmpty) return list.first;
  }
  return null;
}

/// Tỉnh/thành người dùng chọn cho danh bạ (lưu Hive để dùng lại khi mất mạng).
int? savedDirectoryProvince() => LocalStore.box(LocalStore.safety).get('directoryProvinceId') as int?;

Future<void> saveDirectoryProvince(int? id) => LocalStore.box(LocalStore.safety).put('directoryProvinceId', id);
