import 'package:hive_flutter/hive_flutter.dart';

/// Hive: dữ liệu cần dùng khi mất mạng.
/// - "hotlines": danh bạ khẩn cấp theo tỉnh + version (AT03).
/// - "safety": liên hệ khẩn cấp gần nhất (để soạn SMS offline) và SOS đang chờ gửi (PendingOffline, AT02).
/// - "ai_drafts": lịch sử lịch trình AI theo tài khoản (AI02), chỉ lưu trên máy.
abstract final class LocalStore {
  static const hotlines = 'hotlines';
  static const safety = 'safety';
  static const aiDrafts = 'ai_drafts';

  static Future<void> init() async {
    await Hive.initFlutter();
    await Hive.openBox<dynamic>(hotlines);
    await Hive.openBox<dynamic>(safety);
    await Hive.openBox<dynamic>(aiDrafts);
  }

  static Box<dynamic> box(String name) => Hive.box<dynamic>(name);

  static const _safetyUserKeys = ['ownerId', 'contacts', 'pendingSos', 'sosQueue', 'lastFix'];

  /// Xóa dữ liệu SOS/danh bạ gắn với tài khoản trên máy (khi đăng xuất, đổi tài khoản hoặc xóa tài khoản TK06).
  static Future<void> clearSafetyUserData() async {
    if (!Hive.isBoxOpen(safety)) return;
    await box(safety).deleteAll(_safetyUserKeys);
  }

  /// Bảo đảm dữ liệu SOS/danh bạ trên máy thuộc đúng tài khoản [userId]; nếu đổi tài khoản thì xóa dữ liệu người trước.
  static Future<void> ensureSafetyOwner(String userId) async {
    if (!Hive.isBoxOpen(safety)) return;
    final b = box(safety);
    final prev = b.get('ownerId') as String?;
    if (prev != userId) {
      await b.deleteAll(_safetyUserKeys);
      await b.put('ownerId', userId);
    }
  }
}
