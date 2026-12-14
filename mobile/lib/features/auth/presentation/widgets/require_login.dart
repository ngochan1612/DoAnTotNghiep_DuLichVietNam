import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/l10n/strings_vi.dart';
import '../providers/auth_controller.dart';

/// Khách chỉ xem được địa điểm và bài viết công khai. Trước các thao tác cần tài khoản,
/// gọi hàm này: trả true nếu đã đăng nhập; nếu là khách thì mời đăng nhập.
Future<bool> ensureSignedIn(BuildContext context, WidgetRef ref) async {
  if (ref.read(authControllerProvider).value?.isSignedIn ?? false) return true;
  final goLogin = await showDialog<bool>(
    context: context,
    builder: (context) => AlertDialog(
      title: const Text(S.loginRequiredTitle),
      content: const Text(S.loginRequiredBody),
      actions: [
        TextButton(onPressed: () => Navigator.pop(context, false), child: const Text(S.cancel)),
        FilledButton(onPressed: () => Navigator.pop(context, true), child: const Text(S.goToLogin)),
      ],
    ),
  );
  // Thoát chế độ khách: router tự chuyển tới màn hình đăng nhập.
  if (goLogin == true) await ref.read(authControllerProvider.notifier).logout();
  return false;
}
