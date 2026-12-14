import 'package:flutter_test/flutter_test.dart';
import 'package:geolocator_platform_interface/geolocator_platform_interface.dart';
import 'package:tourv_mobile/core/location/location_service.dart';

/// GPS giả: ghi lại việc app có hỏi quyền hay không.
class _FakeGps extends GeolocatorPlatform {
  _FakeGps({this.permission = LocationPermission.whileInUse, this.serviceOn = true, this.fails = false, this.last});

  LocationPermission permission;
  final bool serviceOn;
  final bool fails;
  final Position? last;
  int asked = 0;

  @override
  Future<LocationPermission> checkPermission() async => permission;

  @override
  Future<LocationPermission> requestPermission() async {
    asked++;
    return permission;
  }

  @override
  Future<bool> isLocationServiceEnabled() async => serviceOn;

  @override
  Future<Position> getCurrentPosition({LocationSettings? locationSettings}) async {
    if (fails) throw const LocationServiceDisabledException();
    return _pos(10.8261, 106.7112);
  }

  @override
  Future<Position?> getLastKnownPosition({bool forceLocationManager = false}) async => last;
}

Position _pos(double lat, double lng) => Position(
      latitude: lat,
      longitude: lng,
      timestamp: DateTime.utc(2026, 12, 3),
      accuracy: 5,
      altitude: 0,
      altitudeAccuracy: 0,
      heading: 0,
      headingAccuracy: 0,
      speed: 0,
      speedAccuracy: 0,
    );

/// DD02: bản đồ mở tại chỗ người dùng đang đứng chỉ khi họ đã cho phép vị trí; không tự hỏi quyền.
void main() {
  final service = LocationService();

  test('with permission the map gets the current position', () async {
    GeolocatorPlatform.instance = _FakeGps();
    expect(await service.currentIfAllowed(), (lat: 10.8261, lng: 106.7112));
  });

  test('without permission it neither asks nor locates', () async {
    for (final p in [LocationPermission.denied, LocationPermission.deniedForever, LocationPermission.unableToDetermine]) {
      final gps = _FakeGps(permission: p);
      GeolocatorPlatform.instance = gps;
      expect(await service.currentIfAllowed(), isNull);
      expect(gps.asked, 0, reason: 'opening the map must not pop up a permission request');
    }
  });

  test('GPS off gives nothing; a slow GPS falls back to the last known position', () async {
    GeolocatorPlatform.instance = _FakeGps(serviceOn: false);
    expect(await service.currentIfAllowed(), isNull);
    GeolocatorPlatform.instance = _FakeGps(fails: true, last: _pos(11.94, 108.44));
    expect(await service.currentIfAllowed(), (lat: 11.94, lng: 108.44));
    GeolocatorPlatform.instance = _FakeGps(fails: true);
    expect(await service.currentIfAllowed(), isNull);
  });

  test('the my-location button asks for permission when it is not given yet', () async {
    final gps = _FakeGps(permission: LocationPermission.denied);
    GeolocatorPlatform.instance = gps;
    await expectLater(service.current(), throwsA(isA<LocationException>()));
    expect(gps.asked, 1);
  });
}
