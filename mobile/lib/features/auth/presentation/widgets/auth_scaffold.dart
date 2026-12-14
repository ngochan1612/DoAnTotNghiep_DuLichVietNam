import 'package:material_ui/material_ui.dart';

import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/theme/app_theme.dart';
import '../../../../core/utils/vietnam_phone.dart';

/// Khung chung cho các màn hình đăng nhập/đăng ký: logo TourV và form ở giữa.
class AuthScaffold extends StatelessWidget {
  const AuthScaffold({super.key, required this.child, this.showBack = false});

  final Widget child;
  final bool showBack;

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      backgroundColor: Colors.white,
      appBar: showBack ? AppBar(elevation: 0, backgroundColor: Colors.white) : null,
      body: SafeArea(
        child: Center(
          child: SingleChildScrollView(
            padding: const EdgeInsets.symmetric(horizontal: 28, vertical: 24),
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 440),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [const _Logo(), const SizedBox(height: 32), child],
              ),
            ),
          ),
        ),
      ),
    );
  }
}

class _Logo extends StatelessWidget {
  const _Logo();

  @override
  Widget build(BuildContext context) {
    return Column(
      children: [
        Container(
          width: 80,
          height: 80,
          decoration: BoxDecoration(
            gradient: const LinearGradient(
              colors: [TourVColors.primary, TourVColors.mint],
              begin: Alignment.topLeft,
              end: Alignment.bottomRight,
            ),
            borderRadius: BorderRadius.circular(24),
            boxShadow: [
              BoxShadow(
                color: TourVColors.primary.withValues(alpha: 0.3),
                blurRadius: 16,
                offset: const Offset(0, 8),
              ),
            ],
          ),
          alignment: Alignment.center,
          child: const Text('V', style: TextStyle(color: Colors.white, fontSize: 44, fontWeight: FontWeight.w900)),
        ),
        const SizedBox(height: 18),
        const Text(S.appName,
            style: TextStyle(fontSize: 28, fontWeight: FontWeight.w900, color: TourVColors.primary, letterSpacing: -0.5)),
        const SizedBox(height: 4),
        const Text(S.appTagline,
            textAlign: TextAlign.center,
            style: TextStyle(fontSize: 13, color: Colors.black54, fontWeight: FontWeight.w500)),
      ],
    );
  }
}

/// Hiện lỗi dạng SnackBar màu đỏ.
void showErrorSnack(BuildContext context, String message) {
  ScaffoldMessenger.of(context)
    ..hideCurrentSnackBar()
    ..showSnackBar(SnackBar(
      content: Text(message),
      backgroundColor: TourVColors.danger,
      behavior: SnackBarBehavior.floating,
    ));
}

void showInfoSnack(BuildContext context, String message) {
  ScaffoldMessenger.of(context)
    ..hideCurrentSnackBar()
    ..showSnackBar(SnackBar(
      content: Text(message),
      backgroundColor: TourVColors.primary,
      behavior: SnackBarBehavior.floating,
    ));
}

/// Quy tắc kiểm tra form, giống quy tắc phía backend.
abstract final class AuthValidators {
  static final _email = RegExp(r'^[^@\s]+@[^@\s]+\.[^@\s]+$');

  static String? fullName(String? v) => (v == null || v.trim().isEmpty) ? S.fullNameRequired : null;

  static String? email(String? v) {
    if (v == null || v.trim().isEmpty) return S.emailRequired;
    return _email.hasMatch(v.trim()) ? null : S.emailInvalid;
  }

  static String? requiredPassword(String? v) => (v == null || v.isEmpty) ? S.passwordRequired : null;

  /// Ít nhất 8 ký tự, có chữ và số.
  static String? newPassword(String? v) {
    if (v == null || v.isEmpty) return S.passwordRequired;
    final ok = v.length >= 8 && v.contains(RegExp(r'[A-Za-zÀ-ỹ]')) && v.contains(RegExp(r'\d'));
    return ok ? null : S.passwordRule;
  }

  static String? otp(String? v) => RegExp(r'^\d{6}$').hasMatch(v?.trim() ?? '') ? null : S.otpRule;

  /// Số điện thoại không bắt buộc: để trống được, đã nhập thì phải là số di động Việt Nam.
  static String? optionalPhone(String? v) =>
      (v == null || v.trim().isEmpty || normalizeVietnamMobile(v) != null) ? null : S.phoneInvalid;
}
