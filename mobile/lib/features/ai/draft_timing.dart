import 'dart:math' as math;

import '../../core/utils/geo.dart';

export '../../core/utils/geo.dart' show haversineKm;

/// Ước tính giờ đến khi người dùng tự đổi thứ tự trong bản nháp AI02. Cùng giả định với tối ưu lộ trình (ST05) ở backend:
/// quãng đường = Haversine × 1,3, tốc độ 25 km/h, không gọi API chỉ đường. Không tính giờ mở cửa (chỉ là ước tính).
const draftRoadFactor = 1.3;
const draftSpeedKmh = 25.0;

class DraftStop {
  const DraftStop({required this.latitude, required this.longitude, required this.stayMinutes});
  final double latitude;
  final double longitude;
  final int stayMinutes;
}

/// Giờ đến ("HH:mm") của từng điểm theo thứ tự [stops], bắt đầu lúc [start]; giờ muộn nhất là 23:59.
/// [km] là tổng quãng đường ước tính của ngày.
({List<String> times, double km}) estimateDay(List<DraftStop> stops, String start) {
  final parts = start.split(':');
  var minutes = (int.tryParse(parts.first) ?? 8) * 60 + (parts.length > 1 ? int.tryParse(parts[1]) ?? 0 : 0);
  var km = 0.0;
  final times = <String>[];
  for (var i = 0; i < stops.length; i++) {
    if (i > 0) {
      final a = stops[i - 1], b = stops[i];
      final leg = haversineKm(a.latitude, a.longitude, b.latitude, b.longitude) * draftRoadFactor;
      km += leg;
      minutes += a.stayMinutes + (leg / draftSpeedKmh * 60).round();
    }
    final m = math.min(minutes, 23 * 60 + 59);
    times.add('${(m ~/ 60).toString().padLeft(2, '0')}:${(m % 60).toString().padLeft(2, '0')}');
  }
  return (times: times, km: double.parse(km.toStringAsFixed(1)));
}
