import 'dart:async';

import 'package:material_ui/material_ui.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/api/api_exception.dart';
import '../../../../core/l10n/strings_vi.dart';
import '../providers/auth_controller.dart';
import '../widgets/auth_scaffold.dart';

/// Tham số khi mở màn hình xác thực. Từ màn đăng nhập thì cho gửi lại mã ngay (resendAfterSeconds = 0).
class VerifyEmailArgs {
  const VerifyEmailArgs(this.email, {this.resendAfterSeconds = 60});

  final String email;
  final int resendAfterSeconds;
}

/// TK01: nhập mã OTP 6 số. Xác thực xong là đăng nhập luôn.
class VerifyEmailScreen extends ConsumerStatefulWidget {
  const VerifyEmailScreen({super.key, required this.email, this.resendAfterSeconds = 60});

  final String email;
  final int resendAfterSeconds;

  @override
  ConsumerState<VerifyEmailScreen> createState() => _VerifyEmailScreenState();
}

class _VerifyEmailScreenState extends ConsumerState<VerifyEmailScreen> {
  final _form = GlobalKey<FormState>();
  final _code = TextEditingController();
  bool _busy = false;
  int _wait = 0;
  Timer? _timer;

  @override
  void initState() {
    super.initState();
    _startCountdown(widget.resendAfterSeconds);
  }

  @override
  void dispose() {
    _timer?.cancel();
    _code.dispose();
    super.dispose();
  }

  void _startCountdown(int seconds) {
    _timer?.cancel();
    setState(() => _wait = seconds);
    _timer = Timer.periodic(const Duration(seconds: 1), (t) {
      if (!mounted) return t.cancel();
      setState(() => _wait--);
      if (_wait <= 0) t.cancel();
    });
  }

  Future<void> _verify() async {
    if (!_form.currentState!.validate()) return;
    setState(() => _busy = true);
    try {
      await ref.read(authControllerProvider.notifier).verifyEmail(email: widget.email, code: _code.text.trim());
      // Đăng nhập thành công: router chuyển sang Bảng tin.
    } on ApiException catch (e) {
      if (mounted) showErrorSnack(context, e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _resend() async {
    try {
      final sent = await ref.read(authControllerProvider.notifier).resendOtp(widget.email);
      if (!mounted) return;
      showInfoSnack(context, S.codeSent);
      _startCountdown(sent.resendAfterSeconds);
    } on ApiException catch (e) {
      if (mounted) showErrorSnack(context, e.message);
    }
  }

  @override
  Widget build(BuildContext context) {
    return AuthScaffold(
      showBack: true,
      child: Form(
        key: _form,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(S.verifyEmailTitle, textAlign: TextAlign.center, style: Theme.of(context).textTheme.titleLarge),
            const SizedBox(height: 8),
            Text(S.verifyEmailHint(widget.email), textAlign: TextAlign.center),
            const SizedBox(height: 24),
            TextFormField(
              key: const Key('otp_code'),
              controller: _code,
              keyboardType: TextInputType.number,
              textAlign: TextAlign.center,
              maxLength: 6,
              autofillHints: const [AutofillHints.oneTimeCode],
              inputFormatters: [FilteringTextInputFormatter.digitsOnly],
              style: const TextStyle(fontSize: 28, letterSpacing: 12, fontWeight: FontWeight.bold),
              decoration: const InputDecoration(labelText: S.otpCode, counterText: ''),
              validator: AuthValidators.otp,
              onFieldSubmitted: (_) => _verify(),
            ),
            const SizedBox(height: 24),
            FilledButton(
              onPressed: _busy ? null : _verify,
              child: _busy
                  ? const SizedBox(width: 22, height: 22, child: CircularProgressIndicator(strokeWidth: 2.5, color: Colors.white))
                  : const Text(S.verify),
            ),
            const SizedBox(height: 8),
            TextButton(
              onPressed: _wait > 0 ? null : _resend,
              child: Text(_wait > 0 ? S.resendIn(_wait) : S.resendCode),
            ),
          ],
        ),
      ),
    );
  }
}
