import 'dart:math' as math;

import '../../../core/utils/geo.dart';
import '../data/safety_repository.dart';

/// SOS hai chế độ (chốt 05/12/2026). Online: gửi cầu cứu, chia sẻ GPS, báo người thân và nhóm, tìm hỗ trợ, gửi bù vị trí
/// đã lưu. Offline: lấy GPS, lưu tọa độ trên máy, xem sơ đồ, cơ sở hỗ trợ đã tải sẵn và hướng dẫn. Các hàm ở đây thuần
/// Dart (không gọi mạng) để kiểm thử.

/// Cùng nhịp với backend (SosPolicy): 90 giây/lần, pin < 15% thì 5 phút/lần; SOS kéo dài tối đa 60 phút.
const sosLowBatteryPercent = 15;
const sosNormalIntervalSeconds = 90;
const sosLowBatteryIntervalSeconds = 300;
const sosLifetime = Duration(minutes: 60);

/// Số vị trí tối đa giữ trên máy chờ gửi bù (backend nhận tối đa 120 điểm mỗi lần).
const sosMaxSavedPoints = 120;

int sosIntervalSeconds(int? battery) =>
    battery != null && battery < sosLowBatteryPercent ? sosLowBatteryIntervalSeconds : sosNormalIntervalSeconds;

/// Có nên lưu thêm một vị trí lúc [now] khi SOS đang chờ mạng: còn trong 60 phút kể từ lúc bấm và đã đủ nhịp.
bool shouldSavePoint({required DateTime startedAt, required DateTime? lastSavedAt, required DateTime now, int? battery}) {
  if (now.difference(startedAt) >= sosLifetime) return false;
  return lastSavedAt == null || now.difference(lastSavedAt).inSeconds >= sosIntervalSeconds(battery);
}

/// Một vị trí lưu trên máy (Hive) để gửi bù khi có mạng.
class SavedPoint {
  const SavedPoint({required this.lat, required this.lng, this.battery, required this.recordedAt, required this.isLastKnown});
  final double lat;
  final double lng;
  final int? battery;
  final DateTime recordedAt;
  final bool isLastKnown;

  factory SavedPoint.fromJson(Map<String, dynamic> j) => SavedPoint(
        lat: (j['lat'] as num).toDouble(),
        lng: (j['lng'] as num).toDouble(),
        battery: (j['battery'] as num?)?.toInt(),
        recordedAt: DateTime.parse(j['recordedAt'] as String),
        isLastKnown: j['isLastKnown'] as bool? ?? false,
      );
  Map<String, dynamic> toJson() =>
      {'lat': lat, 'lng': lng, 'battery': battery, 'recordedAt': recordedAt.toUtc().toIso8601String(), 'isLastKnown': isLastKnown};

  /// Dạng gửi lên POST /sos/{id}/locations/sync.
  Map<String, dynamic> toApi() => {
        'latitude': lat, 'longitude': lng, 'batteryPercent': battery, 'recordedAt': recordedAt.toUtc().toIso8601String(),
        'isLastKnown': isLastKnown,
      };
}

/// Thêm [point] vào hàng chờ, giữ tối đa [sosMaxSavedPoints] điểm mới nhất.
List<SavedPoint> appendPoint(List<SavedPoint> queue, SavedPoint point) {
  final list = [...queue, point];
  return list.length <= sosMaxSavedPoints ? list : list.sublist(list.length - sosMaxSavedPoints);
}

/// Cơ sở hỗ trợ kèm khoảng cách và hướng tính trên máy.
typedef NearFacility = ({Facility facility, double km, double bearing});

/// Cơ sở hỗ trợ gần nhất từ dữ liệu đã tải sẵn (không cần mạng): Haversine, tối đa [maxKm], lấy [limit] nơi.
List<NearFacility> nearestFacilities(Iterable<Facility> all, double lat, double lng, {int limit = 5, double maxKm = 50}) {
  final list = <NearFacility>[
    for (final f in all)
      (facility: f, km: haversineKm(lat, lng, f.latitude, f.longitude), bearing: bearingDeg(lat, lng, f.latitude, f.longitude)),
  ]..removeWhere((n) => n.km > maxKm);
  list.sort((a, b) => a.km.compareTo(b.km));
  return list.take(limit).toList();
}

/// Hướng theo 8 phương bằng tiếng Việt.
String compassVi(double bearing) {
  const names = ['Bắc', 'Đông Bắc', 'Đông', 'Đông Nam', 'Nam', 'Tây Nam', 'Tây', 'Tây Bắc'];
  return names[((bearing % 360) / 45).round() % 8];
}

/// Tọa độ để đọc cho tổng đài hoặc gửi SMS: vĩ độ trước, kinh độ sau, 6 chữ số thập phân (~0,1 m).
String coordinatesText(double lat, double lng) => '${lat.toStringAsFixed(6)}, ${lng.toStringAsFixed(6)}';

/// Bán kính vòng ngoài cùng của sơ đồ (km): mốc tròn nhỏ nhất chứa nơi xa nhất.
double sketchRadiusKm(double farthestKm) {
  for (final r in const [1.0, 2.0, 5.0, 10.0, 20.0, 50.0]) {
    if (farthestKm <= r) return r;
  }
  return 50;
}

/// Vị trí tương đối trên sơ đồ (km về phía Đông, km về phía Bắc) — phép chiếu phẳng, đủ chính xác trong vài chục km.
({double eastKm, double northKm}) sketchOffsetKm(double fromLat, double fromLng, double toLat, double toLng) => (
      eastKm: (toLng - fromLng) * 111.32 * math.cos(fromLat * math.pi / 180),
      northKm: (toLat - fromLat) * 110.57,
    );
