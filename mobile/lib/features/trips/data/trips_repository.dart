import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';
import '../../../core/api/api_exception.dart';
import '../../places/domain/place_models.dart' show CoverKind;
import '../../social/domain/social_models.dart' show UserSummary;
import '../../group_collab/data/group_collab_repository.dart' show GroupMeetup;

final tripsRepositoryProvider = Provider<TripsRepository>((ref) => TripsRepository(ref.watch(dioProvider)));

int _i(Object? v) => (v as num?)?.toInt() ?? 0;
double _d(Object? v) => (v as num?)?.toDouble() ?? 0;
List<Map<String, dynamic>> _list(Object? v) => (v as List? ?? const []).map((e) => Map<String, dynamic>.from(e as Map)).toList();
String _date(DateTime d) => '${d.year.toString().padLeft(4, '0')}-${d.month.toString().padLeft(2, '0')}-${d.day.toString().padLeft(2, '0')}';
String? hhmm(Object? v) => v == null ? null : (v as String).substring(0, 5);

class ItineraryPlace {
  const ItineraryPlace({required this.id, required this.name, required this.categoryName, this.provinceName, this.thumbnailUrl,
      required this.latitude, required this.longitude, this.openingHoursText});
  final String id;
  final String name;
  final String categoryName;
  final String? provinceName;
  final String? thumbnailUrl;
  final double latitude;
  final double longitude;
  final String? openingHoursText;
  factory ItineraryPlace.fromJson(Map<String, dynamic> j) => ItineraryPlace(
      id: j['id'] as String, name: j['name'] as String, categoryName: j['categoryName'] as String? ?? '',
      provinceName: j['provinceName'] as String?, thumbnailUrl: j['thumbnailUrl'] as String?,
      latitude: _d(j['latitude']), longitude: _d(j['longitude']), openingHoursText: j['openingHoursText'] as String?);
}

class ItineraryItem {
  const ItineraryItem({required this.id, required this.place, this.plannedTime, required this.stayMinutes, this.note});
  final String id;
  final ItineraryPlace place;
  final String? plannedTime;
  final int stayMinutes;
  final String? note;
  factory ItineraryItem.fromJson(Map<String, dynamic> j) => ItineraryItem(
      id: j['id'] as String, place: ItineraryPlace.fromJson(Map<String, dynamic>.from(j['place'] as Map)),
      plannedTime: hhmm(j['plannedTime']), stayMinutes: _i(j['stayMinutes']), note: j['note'] as String?);
}

class ItineraryDay {
  const ItineraryDay({required this.id, required this.dayNumber, required this.date, required this.items});
  final String id;
  final int dayNumber;
  final DateTime date;
  final List<ItineraryItem> items;
  factory ItineraryDay.fromJson(Map<String, dynamic> j) => ItineraryDay(
      id: j['id'] as String, dayNumber: _i(j['dayNumber']), date: DateTime.parse(j['date'] as String),
      items: _list(j['items']).map(ItineraryItem.fromJson).toList());
}

class Itinerary {
  const Itinerary({required this.id, required this.title, required this.startDate, required this.isPublic, required this.source,
      this.groupId, this.groupName, required this.canEdit, required this.days});
  final String id;
  final String title;
  final DateTime startDate;
  final bool isPublic;
  final String source;
  final String? groupId;
  final String? groupName;
  final bool canEdit;
  final List<ItineraryDay> days;
  factory Itinerary.fromJson(Map<String, dynamic> j) => Itinerary(
      id: j['id'] as String, title: j['title'] as String, startDate: DateTime.parse(j['startDate'] as String),
      isPublic: j['isPublic'] as bool? ?? false, source: '${j['source']}', groupId: j['groupId'] as String?,
      groupName: j['groupName'] as String?, canEdit: j['canEdit'] as bool? ?? false,
      days: _list(j['days']).map(ItineraryDay.fromJson).toList());
}

class ItinerarySummary {
  const ItinerarySummary({required this.id, required this.title, required this.startDate, required this.dayCount,
      required this.placeCount, this.groupName, required this.source, this.isPublic = false});
  final String id;
  final String title;
  final DateTime startDate;
  final int dayCount;
  final int placeCount;
  final String? groupName;
  final String source;
  final bool isPublic;
  factory ItinerarySummary.fromJson(Map<String, dynamic> j) => ItinerarySummary(
      id: j['id'] as String, title: j['title'] as String, startDate: DateTime.parse(j['startDate'] as String),
      dayCount: _i(j['dayCount']), placeCount: _i(j['placeCount']), groupName: j['groupName'] as String?, source: '${j['source']}',
      isPublic: j['isPublic'] as bool? ?? false);
}

class OptimizedStop {
  const OptimizedStop({required this.itemId, required this.placeName, required this.arrival, required this.departure,
      required this.travelKm, required this.waitMinutes, required this.openingHoursOk});
  final String itemId;
  final String placeName;
  final String arrival;
  final String departure;
  final double travelKm;
  final int waitMinutes;
  final bool openingHoursOk;
  factory OptimizedStop.fromJson(Map<String, dynamic> j) => OptimizedStop(
      itemId: j['itemId'] as String, placeName: j['placeName'] as String, arrival: hhmm(j['arrival'])!, departure: hhmm(j['departure'])!,
      travelKm: _d(j['travelKm']), waitMinutes: _i(j['waitMinutes']), openingHoursOk: j['openingHoursOk'] as bool? ?? true);
}

class OptimizeResult {
  const OptimizeResult({required this.schedule, required this.kmBefore, required this.kmAfter, required this.kmSaved,
      required this.savedPercent, required this.warnings, required this.method});
  final List<OptimizedStop> schedule;
  final double kmBefore;
  final double kmAfter;
  final double kmSaved;
  final double savedPercent;
  final List<String> warnings;
  final String method;
  factory OptimizeResult.fromJson(Map<String, dynamic> j) => OptimizeResult(
      schedule: _list(j['schedule']).map(OptimizedStop.fromJson).toList(), kmBefore: _d(j['kmBefore']), kmAfter: _d(j['kmAfter']),
      kmSaved: _d(j['kmSaved']), savedPercent: _d(j['savedPercent']),
      warnings: (j['warnings'] as List? ?? const []).map((e) => '$e').toList(), method: j['method'] as String? ?? '');
}

/// Thời điểm UTC từ API -> giờ Việt Nam (UTC+7), khớp với giờ dự kiến trong lịch trình.
DateTime _vn(Object? v) {
  final s = v as String;
  final utc = DateTime.parse(RegExp(r'(Z|[+-]\d\d:\d\d)$').hasMatch(s) ? s : '${s}Z');
  return utc.toUtc().add(const Duration(hours: 7));
}

/// Cảnh báo thời tiết cho một điểm (P2). kind: rain | heavyRain | thunderstorm | heat.
/// value: khả năng mưa 0-1 (rain), lượng mưa mm (heavyRain), nhiệt độ °C (heat).
class WeatherAlert {
  const WeatherAlert({required this.kind, required this.danger, required this.time, required this.value});
  final String kind;
  final bool danger;

  /// Giờ bắt đầu khung dự báo 3 giờ (giờ Việt Nam).
  final DateTime time;
  final double value;
  factory WeatherAlert.fromJson(Map<String, dynamic> j) =>
      WeatherAlert(kind: '${j['kind']}', danger: j['level'] == 'danger', time: _vn(j['time']), value: _d(j['value']));
}

/// Thời tiết khi ghé một điểm trong 5 ngày tới (có cả khi không có cảnh báo): nhiệt độ °C, mô tả, biểu tượng OpenWeather,
/// độ ẩm %, lượng mưa mm của khung giờ ghé thăm; kèm các cảnh báo mưa lớn, dông, nắng nóng.
class ItemWeather {
  const ItemWeather({required this.itemId, required this.alerts, this.drierTime, this.temperature, this.description = '', this.weatherIcon,
      this.humidity, this.rainMm});
  final String itemId;
  final List<WeatherAlert> alerts;
  final double? temperature;
  final String description;
  final String? weatherIcon;
  final double? humidity;
  final double? rainMm;

  /// Giờ khô ráo gần nhất trong ngày (điểm ngoài trời bị mưa), dạng HH:mm.
  final String? drierTime;
  factory ItemWeather.fromJson(Map<String, dynamic> j) => ItemWeather(
      itemId: j['itemId'] as String,
      alerts: _list(j['alerts']).map(WeatherAlert.fromJson).toList(),
      drierTime: hhmm(j['drierTime']),
      temperature: (j['temperature'] as num?)?.toDouble(),
      description: j['description'] as String? ?? '',
      weatherIcon: j['weatherIcon'] as String?,
      humidity: (j['humidity'] as num?)?.toDouble(),
      rainMm: (j['rainMm'] as num?)?.toDouble());
}

class DayWeather {
  const DayWeather({required this.dayId, required this.date, required this.hasForecast, this.min, this.max, this.icon, this.rainChance,
      required this.items});
  final String dayId;
  final DateTime date;

  /// false: ngày đã qua hoặc ngoài 5 ngày có dự báo.
  final bool hasForecast;
  final double? min;
  final double? max;
  final String? icon;
  final double? rainChance;
  final Map<String, ItemWeather> items;
  bool get hasAlerts => items.values.any((i) => i.alerts.isNotEmpty);
  factory DayWeather.fromJson(Map<String, dynamic> j) {
    final s = j['summary'] == null ? null : Map<String, dynamic>.from(j['summary'] as Map);
    return DayWeather(
      dayId: j['dayId'] as String,
      date: DateTime.parse(j['date'] as String),
      hasForecast: j['hasForecast'] as bool? ?? false,
      min: s == null ? null : _d(s['minTemperature']),
      max: s == null ? null : _d(s['maxTemperature']),
      icon: s?['icon'] as String?,
      rainChance: s == null ? null : _d(s['rainChance']),
      items: {for (final i in _list(j['items']).map(ItemWeather.fromJson)) i.itemId: i},
    );
  }
}

/// P2 cảnh báo thời tiết cho lịch trình: theo ngày (khóa là id ngày), dùng dự báo 5 ngày.
class ItineraryWeather {
  const ItineraryWeather({required this.alertCount, required this.days});
  final int alertCount;
  final Map<String, DayWeather> days;
  factory ItineraryWeather.fromJson(Map<String, dynamic> j) => ItineraryWeather(
      alertCount: _i(j['alertCount']), days: {for (final d in _list(j['days']).map(DayWeather.fromJson)) d.dayId: d});

  /// Bản nháp AI02 (chưa lưu, chưa có id ngày): ngày theo [weatherDayKey], điểm theo placeId.
  factory ItineraryWeather.fromPreview(Map<String, dynamic> j) => ItineraryWeather(
      alertCount: _i(j['alertCount']), days: {for (final d in _list(j['days']).map(DayWeather.fromJson)) weatherDayKey(d.date): d});
}

/// Khóa ngày 'yyyy-MM-dd' của thời tiết bản nháp.
String weatherDayKey(DateTime d) => '${d.year}-${d.month.toString().padLeft(2, '0')}-${d.day.toString().padLeft(2, '0')}';

/// Có dự báo cho ngày này không: từ hôm nay tới 5 ngày sau (gói miễn phí OpenWeather, như backend).
bool hasForecastDay(DateTime date, DateTime today) {
  final d = DateTime(date.year, date.month, date.day);
  final t = DateTime(today.year, today.month, today.day);
  return !d.isBefore(t) && !d.isAfter(DateTime(t.year, t.month, t.day + 5));
}

class GroupSummary {
  const GroupSummary({required this.id, required this.name, this.provinceName, this.startDate, required this.memberCount, required this.isLeader});
  final String id;
  final String name;
  final String? provinceName;
  final DateTime? startDate;
  final int memberCount;
  final bool isLeader;
  factory GroupSummary.fromJson(Map<String, dynamic> j) => GroupSummary(
      id: j['id'] as String, name: j['name'] as String, provinceName: j['provinceName'] as String?,
      startDate: j['startDate'] == null ? null : DateTime.parse(j['startDate'] as String),
      memberCount: _i(j['memberCount']), isLeader: j['myRole'] == 'leader');
}

class GroupMember {
  const GroupMember({required this.user, required this.isLeader});
  final UserSummary user;
  final bool isLeader;
}

class GroupDetail {
  const GroupDetail({required this.id, required this.name, this.description, this.provinceId, this.provinceName, this.startDate,
      this.endDate, required this.isLeader, required this.members, required this.itineraries, this.meetup});
  final String id;
  final String name;
  final String? description;
  final int? provinceId;
  final String? provinceName;
  final DateTime? startDate;
  final DateTime? endDate;
  final bool isLeader;
  final List<GroupMember> members;
  final List<ItinerarySummary> itineraries;
  /// Điểm hẹn do trưởng nhóm ghim (chốt 13/12/2026), null = chưa ghim.
  final GroupMeetup? meetup;
  factory GroupDetail.fromJson(Map<String, dynamic> j) => GroupDetail(
      id: j['id'] as String, name: j['name'] as String, description: j['description'] as String?,
      provinceId: (j['provinceId'] as num?)?.toInt(), provinceName: j['provinceName'] as String?,
      startDate: j['startDate'] == null ? null : DateTime.parse(j['startDate'] as String),
      endDate: j['endDate'] == null ? null : DateTime.parse(j['endDate'] as String),
      isLeader: j['myRole'] == 'leader',
      members: [
        for (final m in _list(j['members']))
          GroupMember(user: UserSummary.fromJson(Map<String, dynamic>.from(m['user'] as Map)), isLeader: m['role'] == 'leader'),
      ],
      itineraries: _list(j['itineraries']).map(ItinerarySummary.fromJson).toList(),
      meetup: GroupMeetup.fromJson(j['meetup']));
}

/// Chốt 06/12/2026: một người bạn trưởng nhóm có thể mời vào nhóm; [invited] = đã có lời mời đang chờ trả lời.
class InvitableFriend {
  const InvitableFriend({required this.user, required this.invited});
  final UserSummary user;
  final bool invited;
  factory InvitableFriend.fromJson(Map<String, dynamic> j) =>
      InvitableFriend(user: UserSummary.fromJson(Map<String, dynamic>.from(j['user'] as Map)), invited: j['invited'] == true);
}

/// Lời mời vào nhóm từ một người bạn, chờ Chấp nhận / Từ chối (hết hạn sau 72 giờ).
class GroupInviteOffer {
  const GroupInviteOffer({required this.id, required this.groupId, required this.groupName, this.provinceName, this.startDate,
      required this.memberCount, this.inviter, required this.expiresAt});
  final String id;
  final String groupId;
  final String groupName;
  final String? provinceName;
  final DateTime? startDate;
  final int memberCount;
  final UserSummary? inviter;
  final DateTime expiresAt;
  factory GroupInviteOffer.fromJson(Map<String, dynamic> j) => GroupInviteOffer(
      id: j['id'] as String, groupId: j['groupId'] as String, groupName: j['groupName'] as String? ?? '',
      provinceName: j['provinceName'] as String?,
      startDate: j['startDate'] == null ? null : DateTime.parse(j['startDate'] as String),
      memberCount: _i(j['memberCount']),
      inviter: j['inviter'] == null ? null : UserSummary.fromJson(Map<String, dynamic>.from(j['inviter'] as Map)),
      expiresAt: DateTime.parse(j['expiresAt'] as String));
}

/// LT01: một nơi lưu trú gợi ý gần các điểm của một ngày. [rating] null khi chưa có đánh giá; [roomPrice] là trung vị
/// giá phòng của bảng giá cộng đồng (null khi chưa đủ 5 báo giá trong 6 tháng).
class LodgingSuggestion {
  const LodgingSuggestion({required this.placeId, required this.name, this.address, this.thumbnailUrl, required this.distanceKm,
      this.rating, required this.ratingCount, this.roomPrice, required this.postCount, this.thumbnailKind = CoverKind.none,
      this.roomPriceEstimate, this.roomPriceEstimateNearby = true, this.defaultPriceMin, this.defaultPriceMax, this.defaultPriceSource});
  final String placeId;
  final String name;
  final String? address;
  final String? thumbnailUrl;
  final double distanceKm;
  final double? rating;
  final int ratingCount;
  final int? roomPrice;
  final int postCount;
  final CoverKind thumbnailKind;
  /// Chốt 06/12/2026: khi chưa đủ báo giá phòng, trung vị giá phòng của các nơi lưu trú trong 2 km (hoặc trong tỉnh).
  /// Chỉ để tham khảo, không dùng cho bộ lọc giá tối đa.
  final int? roomPriceEstimate;
  final bool roomPriceEstimateNearby;
  /// Chốt 09/12/2026: khi không có giá cộng đồng lẫn ước tính khu vực, khoảng giá tham khảo mặc định mỗi đêm do chủ đồ án
  /// nhập (data/seed/default-reference-prices.json), luôn ghi "Giá tham khảo". Không dùng cho bộ lọc giá tối đa.
  final int? defaultPriceMin;
  final int? defaultPriceMax;
  final String? defaultPriceSource;
  factory LodgingSuggestion.fromJson(Map<String, dynamic> j) => LodgingSuggestion(
      placeId: j['placeId'] as String, name: j['name'] as String, address: j['address'] as String?,
      thumbnailUrl: j['thumbnailUrl'] as String?, distanceKm: _d(j['distanceKm']), rating: (j['rating'] as num?)?.toDouble(),
      ratingCount: _i(j['ratingCount']), roomPrice: (j['roomPrice'] as num?)?.toInt(), postCount: _i(j['postCount']),
      thumbnailKind: CoverKind.parse(j['thumbnailKind']),
      roomPriceEstimate: (j['roomPriceEstimate'] as num?)?.toInt(),
      roomPriceEstimateNearby: j['roomPriceEstimateScope'] != 'province',
      defaultPriceMin: (j['defaultRoomPriceMin'] as num?)?.toInt(), defaultPriceMax: (j['defaultRoomPriceMax'] as num?)?.toInt(),
      defaultPriceSource: j['defaultPriceSource'] as String?);
}

class DayLodging {
  const DayLodging({required this.dayNumber, required this.date, required this.hasStops, required this.places});
  final int dayNumber;
  final DateTime date;
  final bool hasStops;
  final List<LodgingSuggestion> places;
  factory DayLodging.fromJson(Map<String, dynamic> j) => DayLodging(
      dayNumber: _i(j['dayNumber']), date: DateTime.parse(j['date'] as String), hasStops: j['hasStops'] as bool? ?? false,
      places: _list(j['places']).map(LodgingSuggestion.fromJson).toList());
}

class ItineraryLodging {
  const ItineraryLodging({this.maxPrice, required this.days});
  final int? maxPrice;
  final List<DayLodging> days;
  factory ItineraryLodging.fromJson(Map<String, dynamic> j) =>
      ItineraryLodging(maxPrice: (j['maxPrice'] as num?)?.toInt(), days: _list(j['days']).map(DayLodging.fromJson).toList());
}

/// API lịch trình (ST05) và nhóm (NH01, NH02).
class TripsRepository {
  TripsRepository(this._dio);
  final Dio _dio;

  Future<List<ItinerarySummary>> itineraries() async => (await _list2('/api/v1/itineraries')).map(ItinerarySummary.fromJson).toList();
  Future<Itinerary> itinerary(String id) async => Itinerary.fromJson(await _send(() => _dio.get('/api/v1/itineraries/$id')));
  Future<Itinerary> create({required String title, required DateTime startDate, required int days, String? groupId}) async =>
      Itinerary.fromJson(await _send(() => _dio.post('/api/v1/itineraries',
          data: {'title': title, 'startDate': _date(startDate), 'dayCount': days, 'groupId': groupId, 'isPublic': false})));
  Future<void> delete(String id) => _send(() => _dio.delete('/api/v1/itineraries/$id'));

  /// ST06: đổi tiêu đề, ngày bắt đầu, công khai hay không.
  Future<Itinerary> update(String id, {required String title, required DateTime startDate, required bool isPublic}) async =>
      Itinerary.fromJson(await _send(() => _dio.put('/api/v1/itineraries/$id',
          data: {'title': title, 'startDate': _date(startDate), 'isPublic': isPublic})));

  /// Sao chép một lịch trình xem được (công khai, của mình, của nhóm) thành lịch trình riêng của mình.
  Future<Itinerary> copy(String id, {required DateTime startDate}) async =>
      Itinerary.fromJson(await _send(() => _dio.post('/api/v1/itineraries/$id/copy', data: {'startDate': _date(startDate)})));

  /// ST06: lịch trình hiện trên trang cá nhân (công khai; của mình thì xem được hết).
  Future<List<ItinerarySummary>> ofUser(String userId) async =>
      (await _list2('/api/v1/users/$userId/itineraries')).map(ItinerarySummary.fromJson).toList();
  Future<Itinerary> addDay(String id) async => Itinerary.fromJson(await _send(() => _dio.post('/api/v1/itineraries/$id/days')));
  Future<Itinerary> deleteDay(String id, String dayId) async =>
      Itinerary.fromJson(await _send(() => _dio.delete('/api/v1/itineraries/$id/days/$dayId')));
  Future<Itinerary> addItem(String id, String dayId, String placeId) async => Itinerary.fromJson(
      await _send(() => _dio.post('/api/v1/itineraries/$id/days/$dayId/items', data: {'placeId': placeId})));
  Future<Itinerary> updateItem(String id, String itemId, {String? time, required int stay, String? note, String? dayId}) async =>
      Itinerary.fromJson(await _send(() => _dio.put('/api/v1/itineraries/$id/items/$itemId',
          data: {'plannedTime': time == null ? null : '$time:00', 'stayMinutes': stay, 'note': note, 'dayId': dayId})));
  Future<Itinerary> deleteItem(String id, String itemId) async =>
      Itinerary.fromJson(await _send(() => _dio.delete('/api/v1/itineraries/$id/items/$itemId')));
  Future<Itinerary> reorder(String id, String dayId, List<String> itemIds) async => Itinerary.fromJson(
      await _send(() => _dio.put('/api/v1/itineraries/$id/days/$dayId/order', data: {'itemIds': itemIds})));
  Future<OptimizeResult> optimize(String id, String dayId, {required bool apply, String startTime = '08:00'}) async =>
      OptimizeResult.fromJson(await _send(() => _dio.post('/api/v1/itineraries/$id/optimize',
          data: {'dayId': dayId, 'startTime': '$startTime:00', 'apply': apply})));

  /// P2: cảnh báo thời tiết cho các ngày trong 5 ngày tới. Null khi chưa có dịch vụ thời tiết (503).
  Future<ItineraryWeather?> itineraryWeather(String id) async {
    try {
      return ItineraryWeather.fromJson(await _send(() => _dio.get('/api/v1/itineraries/$id/weather')));
    } on ApiException catch (e) {
      if (e.statusCode == 503) return null;
      rethrow;
    }
  }

  /// LT01: gợi ý chỗ ở gần các điểm của từng ngày, có thể giới hạn giá phòng.
  Future<ItineraryLodging> lodging(String id, {int? maxPrice}) async => ItineraryLodging.fromJson(await _send(() =>
      _dio.get('/api/v1/itineraries/$id/lodging', queryParameters: {if (maxPrice != null) 'maxPrice': maxPrice})));

  Future<List<GroupSummary>> groups() async => (await _list2('/api/v1/groups')).map(GroupSummary.fromJson).toList();
  Future<GroupDetail> group(String id) async => GroupDetail.fromJson(await _send(() => _dio.get('/api/v1/groups/$id')));
  Future<GroupDetail> createGroup({required String name, int? provinceId, DateTime? start, DateTime? end}) async => GroupDetail.fromJson(
      await _send(() => _dio.post('/api/v1/groups', data: {
            'name': name,
            'provinceId': provinceId,
            'startDate': start == null ? null : _date(start),
            'endDate': end == null ? null : _date(end),
          })));
  Future<({String code, DateTime expiresAt})> invite(String id) async {
    final j = await _send(() => _dio.post('/api/v1/groups/$id/invites', data: {'expiresInHours': 72}));
    return (code: j['code'] as String, expiresAt: DateTime.parse(j['expiresAt'] as String));
  }
  Future<GroupDetail> join(String code) async =>
      GroupDetail.fromJson(await _send(() => _dio.post('/api/v1/groups/join', data: {'code': code})));
  Future<void> leave(String id) => _send(() => _dio.post('/api/v1/groups/$id/leave'));
  Future<GroupDetail> removeMember(String id, String userId) async =>
      GroupDetail.fromJson(await _send(() => _dio.delete('/api/v1/groups/$id/members/$userId')));
  /// Chốt 06/12/2026: trưởng nhóm mời bạn bè; người được mời tự Chấp nhận mới vào nhóm.
  Future<List<InvitableFriend>> invitableFriends(String groupId) async =>
      (await _list2('/api/v1/groups/$groupId/friends')).map(InvitableFriend.fromJson).toList();
  Future<void> inviteFriend(String groupId, String userId) =>
      _send(() => _dio.post('/api/v1/groups/$groupId/friend-invites', data: {'userId': userId}));
  Future<List<GroupInviteOffer>> groupInvites() async =>
      (await _list2('/api/v1/groups/invites')).map(GroupInviteOffer.fromJson).toList();
  Future<GroupDetail> acceptGroupInvite(String inviteId) async =>
      GroupDetail.fromJson(await _send(() => _dio.post('/api/v1/groups/invites/$inviteId/accept')));
  Future<void> declineGroupInvite(String inviteId) => _send(() => _dio.post('/api/v1/groups/invites/$inviteId/decline'));
  Future<GroupDetail> makeLeader(String id, String userId) async =>
      GroupDetail.fromJson(await _send(() => _dio.put('/api/v1/groups/$id/members/$userId/leader')));

  Future<List<Map<String, dynamic>>> _list2(String path) async {
    try {
      final r = await _dio.get(path);
      return (r.data as List).map((e) => Map<String, dynamic>.from(e as Map)).toList();
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }

  Future<Map<String, dynamic>> _send(Future<Response<dynamic>> Function() request) async {
    try {
      final r = await request();
      return r.data is Map ? Map<String, dynamic>.from(r.data as Map) : <String, dynamic>{};
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }
}
