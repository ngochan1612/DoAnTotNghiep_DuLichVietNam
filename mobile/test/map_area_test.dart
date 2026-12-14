import 'package:flutter_test/flutter_test.dart';
import 'package:tourv_mobile/features/places/presentation/providers/places_providers.dart';

/// AI01 "Vùng bản đồ": gợi ý quanh vùng bản đồ Khám phá đang xem.
void main() {
  test('a city view gives its centre and half its diagonal as the radius', () {
    // Khung nhìn quanh trung tâm Đà Lạt, khoảng 8 x 8 km.
    final a = MapArea.fromBounds(south: 11.90, west: 108.40, north: 11.97, east: 108.47)!;
    expect(a.lat, closeTo(11.935, 1e-9));
    expect(a.lng, closeTo(108.435, 1e-9));
    expect(a.radiusKm, closeTo(5.4, 0.3));
  });

  test('a street view still searches at least 1 km around', () {
    final a = MapArea.fromBounds(south: 10.7760, west: 106.7000, north: 10.7770, east: 106.7010)!;
    expect(a.radiusKm, 1);
  });

  test('a province view is capped at 50 km', () {
    final a = MapArea.fromBounds(south: 11.3, west: 107.8, north: 12.3, east: 108.8)!;
    expect(a.radiusKm, 50);
  });

  test('the whole country is not an area to suggest around', () {
    expect(MapArea.fromBounds(south: 8.0, west: 102.0, north: 23.5, east: 110.0), isNull);
  });
}
