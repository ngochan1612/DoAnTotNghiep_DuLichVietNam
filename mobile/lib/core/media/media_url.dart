import '../config/app_config.dart';

/// Ảnh tải lên khi dev (chưa có Cloudinary) có đường dẫn tương đối "/media/...": ghép với địa chỉ backend.
String mediaUrl(String url) => url.startsWith('/') ? '${AppConfig.apiBaseUrl}$url' : url;

String? mediaUrlOrNull(String? url) => url == null ? null : mediaUrl(url);
