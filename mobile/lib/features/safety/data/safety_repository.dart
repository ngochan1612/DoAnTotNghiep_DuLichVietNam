import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';
import '../../../core/api/api_exception.dart';
import '../../../core/storage/local_store.dart';
import '../../social/domain/social_models.dart' show UserSummary;

final safetyRepositoryProvider = Provider<SafetyRepository>((ref) => SafetyRepository(ref.watch(dioProvider)));

double _d(Object? v) => (v as num?)?.toDouble() ?? 0;
List<Map<String, dynamic>> _list(Object? v) => (v as List? ?? const []).map((e) => Map<String, dynamic>.from(e as Map)).toList();

class EmergencyContact {
  const EmergencyContact({required this.id, required this.name, this.relation, this.phoneNumber, this.user});
  final String id;
  final String name;
  final String? relation;
  final String? phoneNumber;
  final UserSummary? user;
  factory EmergencyContact.fromJson(Map<String, dynamic> j) => EmergencyContact(
      id: j['id'] as String, name: j['name'] as String, relation: j['relation'] as String?, phoneNumber: j['phoneNumber'] as String?,
      user: j['user'] == null ? null : UserSummary.fromJson(Map<String, dynamic>.from(j['user'] as Map)));
  Map<String, dynamic> toJson() => {'id': id, 'name': name, 'relation': relation, 'phoneNumber': phoneNumber};
}

class Hotline {
  const Hotline({required this.id, required this.name, required this.number, required this.type, this.provinceName});
  final int id;
  final String name;
  final String number;
  /// national | provinceTourism | other
  final String type;
  final String? provinceName;
  factory Hotline.fromJson(Map<String, dynamic> j) => Hotline(
      id: (j['id'] as num).toInt(), name: j['name'] as String, number: j['number'] as String, type: '${j['type']}',
      provinceName: j['provinceName'] as String?);
  Map<String, dynamic> toJson() => {'id': id, 'name': name, 'number': number, 'type': type, 'provinceName': provinceName};
}

class Facility {
  const Facility({required this.name, required this.category, this.phone, this.address, required this.latitude, required this.longitude, required this.distanceKm});
  final String name;
  final String category;
  final String? phone;
  final String? address;
  final double latitude;
  final double longitude;
  final double distanceKm;
  factory Facility.fromJson(Map<String, dynamic> j) => Facility(
      name: j['name'] as String, category: j['category'] as String? ?? '', phone: j['phone'] as String?, address: j['address'] as String?,
      latitude: _d(j['latitude']), longitude: _d(j['longitude']), distanceKm: _d(j['distanceKm']));
  Map<String, dynamic> toJson() => {
        'name': name, 'category': category, 'phone': phone, 'address': address,
        'latitude': latitude, 'longitude': longitude, 'distanceKm': distanceKm,
      };
}

class SosLocation {
  const SosLocation({required this.latitude, required this.longitude, this.batteryPercent, required this.recordedAt, required this.isLastKnown});
  final double latitude;
  final double longitude;
  final int? batteryPercent;
  final DateTime recordedAt;
  final bool isLastKnown;
  factory SosLocation.fromJson(Map<String, dynamic> j) => SosLocation(
      latitude: _d(j['latitude']), longitude: _d(j['longitude']), batteryPercent: (j['batteryPercent'] as num?)?.toInt(),
      recordedAt: DateTime.parse(j['recordedAt'] as String), isLastKnown: j['isLastKnown'] as bool? ?? false);
}

class SosEvent {
  const SosEvent({required this.id, required this.user, required this.status, required this.startedAt, required this.expiresAt,
      required this.message, this.lastLocation, required this.acknowledgedBy, required this.nextUpdateSeconds, this.senderPhone});
  final String id;
  final UserSummary user;
  /// active | acknowledged | resolved | expired | cancelled
  final String status;
  final DateTime startedAt;
  final DateTime expiresAt;
  final String message;
  final SosLocation? lastLocation;
  final List<UserSummary> acknowledgedBy;
  final int nextUpdateSeconds;

  /// Số của người gửi, chỉ có với người nhận khi SOS còn mở (nút "Gọi lại").
  final String? senderPhone;
  bool get isOpen => status == 'active' || status == 'acknowledged';
  factory SosEvent.fromJson(Map<String, dynamic> j) => SosEvent(
      id: j['id'] as String, user: UserSummary.fromJson(Map<String, dynamic>.from(j['user'] as Map)), status: '${j['status']}',
      startedAt: DateTime.parse(j['startedAt'] as String), expiresAt: DateTime.parse(j['expiresAt'] as String),
      message: j['message'] as String? ?? '',
      lastLocation: j['lastLocation'] == null ? null : SosLocation.fromJson(Map<String, dynamic>.from(j['lastLocation'] as Map)),
      acknowledgedBy: _list(j['acknowledgedBy']).map(UserSummary.fromJson).toList(),
      nextUpdateSeconds: (j['nextUpdateSeconds'] as num?)?.toInt() ?? 90,
      senderPhone: j['senderPhone'] as String?);
}

/// API An toàn (AT01-AT03) + bản lưu cục bộ (Hive) để dùng khi mất mạng.
/// AT04: hẹn giờ an toàn đang chạy.
class SafetyTimer {
  const SafetyTimer({required this.id, required this.note, required this.dueAt, required this.status, this.reminded = false, this.alerted = false});
  final String id;
  final String note;
  final DateTime dueAt;

  /// active | checkedIn | overdue | cancelled
  final String status;
  final bool reminded;
  final bool alerted;
  factory SafetyTimer.fromJson(Map<String, dynamic> j) => SafetyTimer(
        id: j['id'] as String,
        note: j['note'] as String? ?? '',
        dueAt: DateTime.parse(j['dueAt'] as String),
        status: '${j['status']}',
        reminded: j['remindedAt'] != null,
        alerted: j['alertedAt'] != null,
      );
}

class SafetyRepository {
  SafetyRepository(this._dio);
  final Dio _dio;

  // ---- AT01
  Future<List<EmergencyContact>> contacts() async {
    final list = (await _getList('/api/v1/me/emergency-contacts')).map(EmergencyContact.fromJson).toList();
    await LocalStore.box(LocalStore.safety).put('contacts', [for (final c in list) c.toJson()]);
    return list;
  }

  /// Liên hệ đã lưu lần gần nhất (để soạn SMS khi mất mạng).
  List<EmergencyContact> cachedContacts() => [
        for (final c in (LocalStore.box(LocalStore.safety).get('contacts') as List? ?? const []))
          EmergencyContact.fromJson(Map<String, dynamic>.from(c as Map)),
      ];

  Future<void> addContact({String? userId, String? phone, required String name, String? relation}) => _send(() => _dio.post(
      '/api/v1/me/emergency-contacts', data: {'contactUserId': userId, 'phoneNumber': phone, 'name': name, 'relation': relation}));
  Future<void> deleteContact(String id) => _send(() => _dio.delete('/api/v1/me/emergency-contacts/$id'));

  // ---- AT03: đồng bộ theo version, lưu Hive theo tỉnh
  String _key(int? provinceId) => 'verified_dir_v1_${provinceId ?? 0}';

  List<Hotline> cachedHotlines(int? provinceId) => [
        for (final h in ((LocalStore.box(LocalStore.hotlines).get(_key(provinceId)) as Map?)?['items'] as List? ?? const []))
          if (h is Map && h['sourceCheckedOn'] is String && h['sourceUrl'] is String)
            Hotline.fromJson(Map<String, dynamic>.from(h)),
      ];

  /// Tải danh bạ nếu version trên máy cũ hơn (304 = giữ bản cũ). Trả danh bạ (cục bộ nếu mất mạng).
  Future<List<Hotline>> syncHotlines(int? provinceId) async {
    final box = LocalStore.box(LocalStore.hotlines);
    final cached = box.get(_key(provinceId)) as Map?;
    try {
      final r = await _dio.get('/api/v1/hotlines',
          queryParameters: {'provinceId': ?provinceId, 'version': ?cached?['version']},
          options: Options(validateStatus: (s) => s != null && (s == 304 || s < 400)));
      if (r.statusCode == 304) return cachedHotlines(provinceId);
      final data = Map<String, dynamic>.from(r.data as Map);
      await box.put(_key(provinceId), {'version': data['version'], 'items': data['items']});
      return cachedHotlines(provinceId);
    } on DioException {
      return cachedHotlines(provinceId); // offline: bản đã lưu
    }
  }

  List<Facility> cachedFacilities() => [
        for (final f in (LocalStore.box(LocalStore.hotlines).get('facilities') as List? ?? const []))
          Facility.fromJson(Map<String, dynamic>.from(f as Map)),
      ];

  Future<List<Facility>> facilities(double lat, double lng) async {
    final list = (await _getList('/api/v1/hotlines/facilities', {'lat': lat, 'lng': lng, 'limit': 5})).map(Facility.fromJson).toList();
    await LocalStore.box(LocalStore.hotlines).put('facilities', [for (final f in list) f.toJson()]);
    return list;
  }

  // ---- SOS Offline (chốt 05/12/2026): toàn bộ cơ sở hỗ trợ của tỉnh, tải sẵn để tìm nơi gần nhất khi mất mạng
  String _packKey(int provinceId) => 'fac_$provinceId';

  /// Tải gói cơ sở hỗ trợ của tỉnh nếu bản trên máy đã cũ (304 = giữ bản cũ). Trả số cơ sở đang có trên máy cho tỉnh đó.
  Future<int> syncFacilityPack(int provinceId) async {
    final box = LocalStore.box(LocalStore.hotlines);
    final cached = box.get(_packKey(provinceId)) as Map?;
    try {
      final r = await _dio.get('/api/v1/hotlines/facilities/pack',
          queryParameters: {'provinceId': provinceId, 'version': ?cached?['version']},
          options: Options(validateStatus: (s) => s != null && (s == 304 || s < 400)));
      if (r.statusCode != 304) {
        final data = Map<String, dynamic>.from(r.data as Map);
        await box.put(_packKey(provinceId), {'version': data['version'], 'items': data['items']});
      }
    } on DioException {
      // mất mạng: giữ bản đã tải
    }
    return ((box.get(_packKey(provinceId)) as Map?)?['items'] as List? ?? const []).length;
  }

  /// Mọi cơ sở hỗ trợ đã tải sẵn (các tỉnh đã chọn trong danh bạ hoặc tỉnh của nhóm chuyến đi).
  List<Facility> cachedFacilityPacks() {
    final box = LocalStore.box(LocalStore.hotlines);
    return [
      for (final key in box.keys.whereType<String>().where((k) => k.startsWith('fac_')))
        for (final f in ((box.get(key) as Map?)?['items'] as List? ?? const [])) Facility.fromJson(Map<String, dynamic>.from(f as Map)),
    ];
  }

  /// Có kết nối tới máy chủ không (SOS Online/Offline). Mọi phản hồi HTTP đều coi là có mạng.
  Future<bool> ping() async {
    try {
      await _dio.get('/api/v1/ping',
          options: Options(receiveTimeout: const Duration(seconds: 5), sendTimeout: const Duration(seconds: 5), validateStatus: (_) => true));
      return true;
    } on DioException {
      return false;
    }
  }

  Future<void> reportHotline(int id, String? note) => _send(() => _dio.post('/api/v1/hotlines/$id/reports', data: {'note': note}));

  // ---- AT02
  Future<SosEvent> startSos({required double lat, required double lng, int? battery, required DateTime recordedAt,
      required bool isLastKnown, DateTime? startedAt}) async => SosEvent.fromJson(await _send(() => _dio.post('/api/v1/sos', data: {
            'latitude': lat, 'longitude': lng, 'batteryPercent': battery, 'recordedAt': recordedAt.toUtc().toIso8601String(),
            'isLastKnown': isLastKnown, 'startedAt': startedAt?.toUtc().toIso8601String(),
          })));
  Future<SosEvent?> activeSos() async {
    try {
      final r = await _dio.get('/api/v1/sos/active');
      return r.statusCode == 204 || r.data is! Map ? null : SosEvent.fromJson(Map<String, dynamic>.from(r.data as Map));
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }
  Future<List<SosEvent>> incomingSos() async => (await _getList('/api/v1/sos/incoming')).map(SosEvent.fromJson).toList();
  Future<SosEvent> sos(String id) async => SosEvent.fromJson(await _send(() => _dio.get('/api/v1/sos/$id')));
  Future<SosEvent> sendLocation(String id, {required double lat, required double lng, int? battery, required DateTime recordedAt,
      required bool isLastKnown}) async => SosEvent.fromJson(await _send(() => _dio.post('/api/v1/sos/$id/locations', data: {
            'latitude': lat, 'longitude': lng, 'batteryPercent': battery, 'recordedAt': recordedAt.toUtc().toIso8601String(), 'isLastKnown': isLastKnown,
          })));
  /// Gửi bù các vị trí lưu trên máy lúc mất mạng (kèm thời điểm đo).
  Future<SosEvent> syncLocations(String id, List<Map<String, dynamic>> points) async =>
      SosEvent.fromJson(await _send(() => _dio.post('/api/v1/sos/$id/locations/sync', data: {'locations': points})));
  Future<SosEvent> acknowledge(String id) async => SosEvent.fromJson(await _send(() => _dio.post('/api/v1/sos/$id/ack')));
  Future<SosEvent> resolve(String id) async => SosEvent.fromJson(await _send(() => _dio.post('/api/v1/sos/$id/resolve')));

  Future<List<Map<String, dynamic>>> _getList(String path, [Map<String, dynamic>? query]) async {
    try {
      final r = await _dio.get(path, queryParameters: query);
      return (r.data as List).map((e) => Map<String, dynamic>.from(e as Map)).toList();
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }

  // ---- AT04: hẹn giờ an toàn
  Future<SafetyTimer?> activeTimer() async {
    try {
      final r = await _dio.get('/api/v1/safety-timers/active');
      return r.statusCode == 204 || r.data is! Map ? null : SafetyTimer.fromJson(Map<String, dynamic>.from(r.data as Map));
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }

  /// Vị trí chỉ gửi khi người dùng chọn chia sẻ lúc bắt đầu.
  Future<SafetyTimer> startTimer({required String note, required int minutes, double? lat, double? lng}) async => SafetyTimer.fromJson(
      await _send(() => _dio.post('/api/v1/safety-timers', data: {'note': note, 'durationMinutes': minutes, 'latitude': lat, 'longitude': lng})));
  Future<SafetyTimer> extendTimer(String id, int minutes) async =>
      SafetyTimer.fromJson(await _send(() => _dio.post('/api/v1/safety-timers/$id/extend', data: {'minutes': minutes})));
  Future<SafetyTimer> checkInTimer(String id) async => SafetyTimer.fromJson(await _send(() => _dio.post('/api/v1/safety-timers/$id/checkin')));
  Future<SafetyTimer> cancelTimer(String id) async => SafetyTimer.fromJson(await _send(() => _dio.post('/api/v1/safety-timers/$id/cancel')));

  Future<Map<String, dynamic>> _send(Future<Response<dynamic>> Function() request) async {
    try {
      final r = await request();
      return r.data is Map ? Map<String, dynamic>.from(r.data as Map) : <String, dynamic>{};
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }
}
