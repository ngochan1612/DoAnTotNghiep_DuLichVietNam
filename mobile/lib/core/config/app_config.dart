/// Cấu hình build. Đổi địa chỉ backend bằng:
///   flutter run --dart-define=API_BASE_URL=http://192.168.1.10:5000
/// Mặc định 10.0.2.2 là địa chỉ của máy tính khi chạy trên Android emulator.
abstract final class AppConfig {
  static const apiBaseUrl = String.fromEnvironment('API_BASE_URL', defaultValue: 'http://10.0.2.2:5000');
  /// TK02 bằng Google: OAuth client ID loại "Web" (cũng là Google:ClientId của backend). Trống thì ẩn nút Google.
  ///   flutter run --dart-define=GOOGLE_SERVER_CLIENT_ID=xxxx.apps.googleusercontent.com
  static const googleServerClientId = String.fromEnvironment('GOOGLE_SERVER_CLIENT_ID');
  static const connectTimeout = Duration(seconds: 10);
  static const receiveTimeout = Duration(seconds: 30);
}
