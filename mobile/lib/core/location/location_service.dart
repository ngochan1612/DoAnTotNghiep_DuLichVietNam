import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:geolocator/geolocator.dart';

import '../l10n/strings_vi.dart';

final locationServiceProvider = Provider<LocationService>((ref) => LocationService());

class LocationException implements Exception {
  LocationException(this.message, {this.canOpenSettings = false});
  final String message;
  final bool canOpenSettings;
  @override
  String toString() => message;
}

/// Lấy vị trí MỘT LẦN khi người dùng chủ động bấm (Gần tôi, Dùng vị trí hiện tại...).
/// Không theo dõi vị trí chạy nền (Luật Bảo vệ dữ liệu cá nhân).
class LocationService {
  Future<({double lat, double lng})> current() => _locate(allowLastKnown: true);

  Future<({double lat, double lng})> currentForDirectory() => _locate(allowLastKnown: false);

  Future<({double lat, double lng})> _locate({required bool allowLastKnown}) async {
    if (!await Geolocator.isLocationServiceEnabled()) {
      throw LocationException(S.locationOff, canOpenSettings: true);
    }
    var permission = await Geolocator.checkPermission();
    if (permission == LocationPermission.denied) {
      permission = await Geolocator.requestPermission();
    }
    if (permission == LocationPermission.denied) throw LocationException(S.locationDenied);
    if (permission == LocationPermission.deniedForever) {
      throw LocationException(S.locationDeniedForever, canOpenSettings: true);
    }

    try {
      final p = await Geolocator.getCurrentPosition(
        locationSettings: const LocationSettings(accuracy: LocationAccuracy.high, timeLimit: Duration(seconds: 15)),
      );
      return (lat: p.latitude, lng: p.longitude);
    } catch (_) {
      // GPS chậm: dùng vị trí đã biết gần nhất nếu có.
      if (!allowLastKnown) throw LocationException(S.locationTimeout);
      final last = await Geolocator.getLastKnownPosition();
      if (last != null) return (lat: last.latitude, lng: last.longitude);
      throw LocationException(S.locationTimeout);
    }
  }

  /// Vị trí hiện tại, chỉ khi người dùng ĐÃ cho phép từ trước: không hỏi quyền, không báo lỗi.
  /// Null nếu chưa được phép, GPS tắt hoặc không lấy được. Dùng để mở bản đồ ngay tại chỗ người dùng đang đứng;
  /// tọa độ chỉ dùng trên máy để đặt camera (máy chủ chỉ nhận khung bản đồ đang xem, như khi kéo bản đồ).
  Future<({double lat, double lng})?> currentIfAllowed() async {
    try {
      final permission = await Geolocator.checkPermission();
      if (permission != LocationPermission.whileInUse && permission != LocationPermission.always) return null;
      if (!await Geolocator.isLocationServiceEnabled()) return null;
      try {
        final p = await Geolocator.getCurrentPosition(
          locationSettings: const LocationSettings(accuracy: LocationAccuracy.high, timeLimit: Duration(seconds: 8)),
        );
        return (lat: p.latitude, lng: p.longitude);
      } catch (_) {
        final last = await Geolocator.getLastKnownPosition();
        return last == null ? null : (lat: last.latitude, lng: last.longitude);
      }
    } catch (_) {
      return null;
    }
  }

  Future<void> openSettings() => Geolocator.openAppSettings();
}
