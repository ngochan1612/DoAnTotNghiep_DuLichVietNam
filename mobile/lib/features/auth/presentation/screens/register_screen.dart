import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/api/api_exception.dart';
import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/utils/vietnam_phone.dart';
import '../providers/auth_controller.dart';
import '../widgets/auth_scaffold.dart';
import 'verify_email_screen.dart';

/// TK01: đăng ký, sau đó chuyển sang nhập mã OTP gửi qua email.
class RegisterScreen extends ConsumerStatefulWidget {
  const RegisterScreen({super.key});

  @override
  ConsumerState<RegisterScreen> createState() => _RegisterScreenState();
}

class _RegisterScreenState extends ConsumerState<RegisterScreen> {
  final _form = GlobalKey<FormState>();
  final _name = TextEditingController();
  final _email = TextEditingController();
  final _phone = TextEditingController();
  final _password = TextEditingController();
  final _confirm = TextEditingController();
  bool _obscure = true;
  bool _busy = false;
  Map<String, List<String>> _serverErrors = const {};

  @override
  void dispose() {
    for (final c in [_name, _email, _phone, _password, _confirm]) {
      c.dispose();
    }
    super.dispose();
  }

  Future<void> _submit() async {
    setState(() => _serverErrors = const {});
    if (!_form.currentState!.validate()) return;
    setState(() => _busy = true);
    try {
      final sent = await ref.read(authControllerProvider.notifier).register(
            fullName: _name.text.trim(),
            email: _email.text.trim(),
            password: _password.text,
            phoneNumber: normalizeVietnamMobile(_phone.text),
          );
      if (mounted) {
        context.pushReplacement('/verify-email',
            extra: VerifyEmailArgs(sent.email, resendAfterSeconds: sent.resendAfterSeconds));
      }
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() => _serverErrors = e.fieldErrors);
      _form.currentState!.validate();
      showErrorSnack(context, e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  String? Function(String?) _withServer(String field, String? Function(String?) local) =>
      (v) => local(v) ?? _serverErrors[field]?.first;

  @override
  Widget build(BuildContext context) {
    return AuthScaffold(
      showBack: true,
      child: AutofillGroup(
        child: Form(
          key: _form,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              TextFormField(
                key: const Key('register_name'),
                controller: _name,
                textCapitalization: TextCapitalization.words,
                autofillHints: const [AutofillHints.name],
                textInputAction: TextInputAction.next,
                decoration: const InputDecoration(labelText: S.fullName, prefixIcon: Icon(Icons.badge_outlined)),
                validator: _withServer('fullName', AuthValidators.fullName),
              ),
              const SizedBox(height: 16),
              TextFormField(
                key: const Key('register_email'),
                controller: _email,
                keyboardType: TextInputType.emailAddress,
                autofillHints: const [AutofillHints.email],
                textInputAction: TextInputAction.next,
                decoration: const InputDecoration(labelText: S.email, prefixIcon: Icon(Icons.email_outlined)),
                validator: _withServer('email', AuthValidators.email),
              ),
              const SizedBox(height: 16),
              TextFormField(
                key: const Key('register_phone'),
                controller: _phone,
                keyboardType: TextInputType.phone,
                autofillHints: const [AutofillHints.telephoneNumber],
                textInputAction: TextInputAction.next,
                decoration: const InputDecoration(
                  labelText: S.phoneOptional,
                  hintText: S.phoneHint,
                  helperText: S.phonePrivate,
                  helperMaxLines: 3,
                  prefixIcon: Icon(Icons.phone_outlined),
                ),
                validator: _withServer('phoneNumber', AuthValidators.optionalPhone),
              ),
              const SizedBox(height: 16),
              TextFormField(
                key: const Key('register_password'),
                controller: _password,
                obscureText: _obscure,
                autofillHints: const [AutofillHints.newPassword],
                textInputAction: TextInputAction.next,
                decoration: InputDecoration(
                  labelText: S.password,
                  helperText: S.passwordRule,
                  prefixIcon: const Icon(Icons.lock_outline),
                  suffixIcon: IconButton(
                    icon: Icon(_obscure ? Icons.visibility_off_outlined : Icons.visibility_outlined),
                    onPressed: () => setState(() => _obscure = !_obscure),
                  ),
                ),
                validator: _withServer('password', AuthValidators.newPassword),
              ),
              const SizedBox(height: 16),
              TextFormField(
                key: const Key('register_confirm'),
                controller: _confirm,
                obscureText: _obscure,
                onFieldSubmitted: (_) => _submit(),
                decoration: const InputDecoration(labelText: S.confirmPassword, prefixIcon: Icon(Icons.lock_reset)),
                validator: (v) => v != _password.text ? S.passwordMismatch : null,
              ),
              const SizedBox(height: 24),
              FilledButton(
                key: const Key('register_submit'),
                onPressed: _busy ? null : _submit,
                child: _busy
                    ? const SizedBox(width: 22, height: 22, child: CircularProgressIndicator(strokeWidth: 2.5, color: Colors.white))
                    : const Text(S.register),
              ),
              const SizedBox(height: 12),
              Wrap(
                alignment: WrapAlignment.center,
                crossAxisAlignment: WrapCrossAlignment.center,
                children: [
                  const Text(S.haveAccount),
                  TextButton(onPressed: () => context.pop(), child: const Text(S.login)),
                ],
              ),
            ],
          ),
        ),
      ),
    );
  }
}
