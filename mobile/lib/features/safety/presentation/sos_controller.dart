import 'dart:async';

import 'package:battery_plus/battery_plus.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:geolocator/geolocator.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../../core/api/api_exception.dart';
import '../../../core/l10n/strings_vi.dart';
import '../../../core/storage/local_store.dart';
import '../../auth/presentation/providers/auth_controller.dart';
import '../data/safety_repository.dart';
import '../domain/sos_offline.dart';

/// Tạo URI `sms:` dự phòng từ mẫu cố định (không dùng AI, mã hóa `%20` thay vì `+` cho app SMS Android).
Uri buildSosSmsUri({
  required List<String> phones,
  required String name,
  required DateTime startedAt,
  required double lat,
  required double lng,
  int? battery,
}) {
  final local = startedAt.toUtc().add(const Duration(hours: 7));
  String two(int n) => n.toString().padLeft(2, '0');
  final time = '${two(local.hour)}:${two(local.minute)} ${two(local.day)}/${two(local.month)}/${local.year}';
  final body = S.sosSms(name, time, lat, lng, battery);
  return Uri(scheme: 'sms', path: phones.join(','), query: 'body=${Uri.encodeComponent(body)}');
}

/// Vị trí cho SOS: GPS hiện tại; nếu chậm thì vị trí đã biết gần nhất kèm thời điểm đo (AT02).
typedef SosFix = ({double lat, double lng, DateTime recordedAt, bool isLastKnown});

Future<SosFix?> sosFix() async {
  try {
    var permission = await Geolocator.checkPermission();
    if (permission == LocationPermission.denied) permission = await Geolocator.requestPermission();
    if (permission == LocationPermission.denied || permission == LocationPermission.deniedForever) return null;
    try {
      final p = await Geolocator.getCurrentPosition(
          locationSettings: const LocationSettings(accuracy: LocationAccuracy.high, timeLimit: Duration(seconds: 10)));
      return (lat: p.latitude, lng: p.longitude, recordedAt: DateTime.now().toUtc(), isLastKnown: false);
    } catch (_) {
      final last = await Geolocator.getLastKnownPosition();
      if (last == null) return null;
      return (lat: last.latitude, lng: last.longitude, recordedAt: last.timestamp.toUtc(), isLastKnown: true);
    }
  } catch (_) {
    return null;
  }
}

Future<int?> batteryLevel() async {
  try {
    return await Battery().batteryLevel;
  } catch (_) {
    return null;
  }
}

/// Trạng thái SOS phía app: idle -> (giữ nút 3 giây) -> sending -> active | pendingOffline.
/// [savedPoints]: số vị trí lưu trên máy chờ gửi bù khi có mạng; [lastPoint]: vị trí mới nhất đã lưu (để đọc/gửi SMS).
class SosState {
  const SosState({this.active, this.pendingOffline = false, this.sending = false, this.error, this.savedPoints = 0, this.lastPoint});
  final SosEvent? active;
  final bool pendingOffline;
  final bool sending;
  final String? error;
  final int savedPoints;
  final SavedPoint? lastPoint;
}

final sosControllerProvider = NotifierProvider<SosController, SosState>(SosController.new);

class SosController extends Notifier<SosState> {
  Timer? _timer;
  /// Khi SOS đang chờ mạng: 30 giây kiểm tra một lần — lưu vị trí theo nhịp SOS và thử gửi lại.
  Timer? _offlineTimer;

  SafetyRepository get _repo => ref.read(safetyRepositoryProvider);

  @override
  SosState build() {
    ref.onDispose(() {
      _timer?.cancel();
      _offlineTimer?.cancel();
    });
    final userId = ref.watch(authControllerProvider.select((a) => a.value?.user?.id));
    final signedIn = userId != null;
    if (signedIn) {
      Future.microtask(refresh);
      if (_hasPending) _startOfflineLog();
    }
    return _with();
  }

  // ---- SOS Offline (chốt 05/12/2026): vị trí lưu trên máy, gửi bù khi có mạng
  List<SavedPoint> get _queue => [
        for (final p in (LocalStore.box(LocalStore.safety).get('sosQueue') as List? ?? const []))
          SavedPoint.fromJson(Map<String, dynamic>.from(p as Map)),
      ];

  Future<void> _saveQueue(List<SavedPoint> queue) => queue.isEmpty
      ? LocalStore.box(LocalStore.safety).delete('sosQueue')
      : LocalStore.box(LocalStore.safety).put('sosQueue', [for (final p in queue) p.toJson()]);

  SavedPoint? get _pendingPoint {
    final p = LocalStore.box(LocalStore.safety).get('pendingSos') as Map?;
    return p == null ? null : SavedPoint.fromJson(Map<String, dynamic>.from(p));
  }

  SosState _with({SosEvent? active, bool sending = false, String? error}) {
    final queue = _queue;
    return SosState(active: active, sending: sending, error: error, pendingOffline: _hasPending, savedPoints: queue.length,
        lastPoint: queue.isEmpty ? _pendingPoint : queue.last);
  }

  void _startOfflineLog() {
    if (_offlineTimer?.isActive ?? false) return;
    _offlineTimer = Timer.periodic(const Duration(seconds: 30), (_) => _offlineTick());
  }

  Future<void> _offlineTick() async {
    final pending = LocalStore.box(LocalStore.safety).get('pendingSos') as Map?;
    if (pending == null) {
      _offlineTimer?.cancel();
      return;
    }
    final queue = _queue;
    final battery = await batteryLevel();
    final due = shouldSavePoint(
      startedAt: DateTime.parse(pending['startedAt'] as String),
      lastSavedAt: queue.isEmpty ? DateTime.parse(pending['recordedAt'] as String) : queue.last.recordedAt,
      now: DateTime.now().toUtc(),
      battery: battery,
    );
    if (due) {
      final fix = await sosFix();
      if (fix != null) {
        await _saveQueue(appendPoint(queue,
            SavedPoint(lat: fix.lat, lng: fix.lng, battery: battery, recordedAt: fix.recordedAt, isLastKnown: fix.isLastKnown)));
      }
    }
    await retryPending();
    if (!_hasPending) {
      _offlineTimer?.cancel();
    } else {
      state = _with(active: state.active);
    }
  }

  /// Gửi bù các vị trí đã lưu cho SOS [id]. SOS đã kết thúc hoặc lỗi 4xx (trừ 401): bỏ hàng chờ; mất mạng/5xx/401: giữ lại.
  Future<void> _flush(String id) async {
    var queue = _queue;
    while (queue.isNotEmpty) {
      if (!ref.mounted) return;
      final chunk = queue.take(sosMaxSavedPoints).toList();
      try {
        final e = await _repo.syncLocations(id, [for (final p in chunk) p.toApi()]);
        if (!ref.mounted) return;
        queue = queue.skip(chunk.length).toList();
        await _saveQueue(queue);
        if (!ref.mounted) return;
        state = _with(active: e.isOpen ? e : null);
      } on ApiException catch (err) {
        if (!ref.mounted) return;
        if (err.statusCode != null && err.statusCode != 401 && err.statusCode! < 500) {
          await _saveQueue(const []);
        }
        if (ref.mounted) state = _with(active: state.active);
        return;
      }
    }
  }

  /// Mở lại app SMS với vị trí mới nhất đã lưu (người dùng tự bấm Gửi).
  Future<void> smsLatest(String myName) async {
    final pending = LocalStore.box(LocalStore.safety).get('pendingSos') as Map?;
    final point = state.lastPoint ?? _pendingPoint;
    if (point == null) return;
    final startedAt = pending == null ? DateTime.now().toUtc() : DateTime.parse(pending['startedAt'] as String);
    await openSms(myName, startedAt, point.lat, point.lng, point.battery);
  }

  /// Lấy SOS đang bật và gửi lại SOS chờ (nếu đã có mạng).
  Future<void> refresh() async {
    if (!ref.mounted) return;
    await retryPending();
    if (!ref.mounted) return;
    try {
      final active = await _repo.activeSos();
      if (!ref.mounted) return;
      state = _with(active: active);
      if (active != null && active.isOpen && _queue.isNotEmpty) await _flush(active.id);
      if (ref.mounted) _schedule();
    } on ApiException {
      // giữ trạng thái
    }
  }

  bool get _hasPending => LocalStore.box(LocalStore.safety).get('pendingSos') != null;

  /// Gửi SOS. Mất mạng: lưu Hive (PendingOffline) và mở app SMS với nội dung soạn sẵn (người dùng tự bấm Gửi).
  Future<void> send(String myName) async {
    state = _with(active: state.active, sending: true);
    final startedAt = DateTime.now().toUtc();
    final fix = await sosFix();
    final battery = await batteryLevel();
    if (fix == null) {
      state = _with(error: S.locationDenied);
      return;
    }
    try {
      final e = await _repo.startSos(lat: fix.lat, lng: fix.lng, battery: battery, recordedAt: fix.recordedAt, isLastKnown: fix.isLastKnown);
      state = _with(active: e);
      _schedule();
    } on ApiException catch (e) {
      if (e.statusCode != null) {
        state = _with(error: e.message);
        return;
      }
      // Không có mạng
      await LocalStore.box(LocalStore.safety).put('pendingSos', {
        'startedAt': startedAt.toIso8601String(), 'lat': fix.lat, 'lng': fix.lng, 'battery': battery,
        'recordedAt': fix.recordedAt.toIso8601String(), 'isLastKnown': fix.isLastKnown,
      });
      state = _with();
      _startOfflineLog();
      await openSms(myName, startedAt, fix.lat, fix.lng, battery);
    }
  }

  Future<void> openSms(String name, DateTime startedAt, double lat, double lng, int? battery) async {
    final phones = _repo.cachedContacts().map((c) => c.phoneNumber).whereType<String>().toList();
    await launchUrl(buildSosSmsUri(phones: phones, name: name, startedAt: startedAt, lat: lat, lng: lng, battery: battery));
  }

  Future<void> retryPending() async {
    if (!ref.mounted || !(ref.read(authControllerProvider).value?.isSignedIn ?? false)) return;
    final box = LocalStore.box(LocalStore.safety);
    final p = box.get('pendingSos') as Map?;
    if (p == null) return;
    try {
      final e = await _repo.startSos(
        lat: (p['lat'] as num).toDouble(), lng: (p['lng'] as num).toDouble(), battery: (p['battery'] as num?)?.toInt(),
        recordedAt: DateTime.parse(p['recordedAt'] as String), isLastKnown: p['isLastKnown'] as bool? ?? false,
        startedAt: DateTime.parse(p['startedAt'] as String),
      );
      if (!ref.mounted) return;
      await box.delete('pendingSos');
      if (!ref.mounted) return;
      state = _with(active: e);
      await _flush(e.id);
      if (ref.mounted) _schedule();
    } on ApiException catch (e) {
      if (!ref.mounted) return;
      // Giữ lại hàng chờ nếu mất mạng, chưa xác thực (401) hoặc lỗi máy chủ tạm thời (5xx).
      if (e.statusCode != null && e.statusCode != 401 && e.statusCode! < 500) {
        await box.delete('pendingSos');
        await _saveQueue(const []);
      }
    }
  }

  /// Chia sẻ vị trí 1–2 phút/lần (5 phút khi pin < 15%) khi app đang mở; tự dừng sau 60 phút, không theo dõi nền.
  void _schedule({int? delaySeconds}) {
    _timer?.cancel();
    final e = state.active;
    if (e == null || !e.isOpen) return;
    if (!DateTime.now().toUtc().isBefore(e.expiresAt.toUtc())) {
      unawaited(_saveQueue(const []));
      state = _with();
      return;
    }
    _timer = Timer(Duration(seconds: delaySeconds ?? e.nextUpdateSeconds), _sendLocation);
  }

  Future<void> _sendLocation() async {
    final e = state.active;
    if (e == null) return;
    if (!DateTime.now().toUtc().isBefore(e.expiresAt.toUtc())) {
      _timer?.cancel();
      await _saveQueue(const []);
      state = _with();
      return;
    }
    int? nextDelay;
    final fix = await sosFix();
    if (fix != null) {
      final battery = await batteryLevel();
      try {
        final updated = await _repo.sendLocation(e.id, lat: fix.lat, lng: fix.lng, battery: battery,
            recordedAt: fix.recordedAt, isLastKnown: fix.isLastKnown);
        state = _with(active: updated.isOpen ? updated : null);
        if (updated.isOpen && _queue.isNotEmpty) await _flush(updated.id);
      } on ApiException catch (err) {
        if (err.code == 'sos_closed') {
          await _saveQueue(const []);
          state = _with();
          return;
        }
        if (err.statusCode == null) {
          // Rớt mạng giữa chừng: lưu vị trí trên máy, gửi bù khi có mạng lại; pin < 15% thì chuyển nhịp 5 phút.
          await _saveQueue(appendPoint(_queue,
              SavedPoint(lat: fix.lat, lng: fix.lng, battery: battery, recordedAt: fix.recordedAt, isLastKnown: fix.isLastKnown)));
          nextDelay = sosIntervalSeconds(battery);
          state = _with(active: e);
        }
      }
    }
    _schedule(delaySeconds: nextDelay);
  }

  Future<void> resolve([String? eventId]) async {
    final id = eventId ?? state.active?.id;
    if (id == null) return;
    await _repo.resolve(id);
    _timer?.cancel();
    await _saveQueue(const []);
    state = _with();
  }

  Future<void> reload() async {
    final e = state.active;
    if (e == null) return;
    try {
      final fresh = await _repo.sos(e.id);
      state = _with(active: fresh.isOpen ? fresh : null);
    } on ApiException {
      // giữ trạng thái
    }
  }
}
