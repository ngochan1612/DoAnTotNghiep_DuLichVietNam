import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/api/api_exception.dart';
import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/theme/app_theme.dart';
import '../../data/google_auth.dart';
import '../../data/saved_login.dart';
import '../providers/auth_controller.dart';
import '../widgets/auth_scaffold.dart';
import 'verify_email_screen.dart';

/// TK02: đăng nhập bằng email + mật khẩu. "Nhớ mật khẩu" (chốt 06/12/2026): lần đăng nhập thành công đầu tiên của một
/// email thì hỏi có lưu không; đã lưu thì lần sau điền sẵn, bỏ chọn ô "Nhớ mật khẩu" rồi đăng nhập là quên.
class LoginScreen extends ConsumerStatefulWidget {
  const LoginScreen({super.key});

  @override
  ConsumerState<LoginScreen> createState() => _LoginScreenState();
}

class _LoginScreenState extends ConsumerState<LoginScreen> {
  final _form = GlobalKey<FormState>();
  final _email = TextEditingController();
  final _password = TextEditingController();
  bool _obscure = true;
  bool _busy = false;
  bool _remember = false;

  @override
  void initState() {
    super.initState();
    _fillSaved();
  }

  Future<void> _fillSaved() async {
    final saved = await ref.read(savedLoginStoreProvider).read();
    if (saved == null || !mounted || _email.text.isNotEmpty) return;
    setState(() {
      _email.text = saved.email;
      _password.text = saved.password;
      _remember = true;
    });
  }

  /// Sau khi đăng nhập thành công, trước khi vào app.
  Future<void> _rememberLogin(String email, String password) async {
    final store = ref.read(savedLoginStoreProvider);
    if (_remember) {
      await store.save(SavedLogin(email: email, password: password));
      await store.markAsked(email);
      return;
    }
    final saved = await store.read();
    if (saved != null && sameEmail(saved.email, email)) {
      await store.clear(); // đã bỏ chọn "Nhớ mật khẩu"
      return;
    }
    if (await store.wasAsked(email)) return;
    await store.markAsked(email);
    if (!mounted) return;
    final yes = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        icon: const Icon(Icons.key_outlined, color: TourVColors.primary),
        title: const Text(S.savePasswordTitle),
        content: const Text(S.savePasswordBody),
        actions: [
          TextButton(key: const Key('save_password_no'), onPressed: () => Navigator.pop(context, false), child: const Text(S.savePasswordNo)),
          FilledButton(
            key: const Key('save_password_yes'),
            style: TourVTheme.compactFilled,
            onPressed: () => Navigator.pop(context, true),
            child: const Text(S.savePasswordYes),
          ),
        ],
      ),
    );
    if (yes == true) await store.save(SavedLogin(email: email, password: password));
  }

  @override
  void dispose() {
    _email.dispose();
    _password.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (!_form.currentState!.validate()) return;
    setState(() => _busy = true);
    final email = _email.text.trim();
    try {
      final password = _password.text;
      await ref.read(authControllerProvider.notifier)
          .login(email: email, password: password, beforeSignIn: () => _rememberLogin(email, password));
      // Router tự chuyển sang Bảng tin khi đã đăng nhập.
    } on ApiException catch (e) {
      if (!mounted) return;
      if (e.code == 'email_not_confirmed') {
        showErrorSnack(context, e.message);
        context.push('/verify-email', extra: VerifyEmailArgs(email, resendAfterSeconds: 0));
      } else {
        showErrorSnack(context, e.message);
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _google() async {
    setState(() => _busy = true);
    try {
      await ref.read(authControllerProvider.notifier).loginWithGoogle();
      // Router tự chuyển sang Bảng tin khi đã đăng nhập.
    } on ApiException catch (e) {
      if (mounted) showErrorSnack(context, e.message);
    } catch (_) {
      if (mounted) showErrorSnack(context, S.googleSignInFailed);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return AuthScaffold(
      child: AutofillGroup(
        child: Form(
          key: _form,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              TextFormField(
                key: const Key('login_email'),
                controller: _email,
                keyboardType: TextInputType.emailAddress,
                autofillHints: const [AutofillHints.email],
                textInputAction: TextInputAction.next,
                decoration: const InputDecoration(labelText: S.email, prefixIcon: Icon(Icons.email_outlined)),
                validator: AuthValidators.email,
              ),
              const SizedBox(height: 16),
              TextFormField(
                key: const Key('login_password'),
                controller: _password,
                obscureText: _obscure,
                autofillHints: const [AutofillHints.password],
                onFieldSubmitted: (_) => _submit(),
                decoration: InputDecoration(
                  labelText: S.password,
                  prefixIcon: const Icon(Icons.lock_outline),
                  suffixIcon: IconButton(
                    icon: Icon(_obscure ? Icons.visibility_off_outlined : Icons.visibility_outlined),
                    onPressed: () => setState(() => _obscure = !_obscure),
                  ),
                ),
                validator: AuthValidators.requiredPassword,
              ),
              Row(
                children: [
                  Expanded(
                    child: InkWell(
                      key: const Key('login_remember'),
                      borderRadius: BorderRadius.circular(8),
                      onTap: () => setState(() => _remember = !_remember),
                      child: Row(
                        children: [
                          Checkbox(value: _remember, onChanged: (v) => setState(() => _remember = v ?? false)),
                          const Flexible(child: Text(S.rememberPassword)),
                        ],
                      ),
                    ),
                  ),
                  TextButton(onPressed: () => context.push('/forgot-password'), child: const Text(S.forgotPassword)),
                ],
              ),
              const SizedBox(height: 8),
              FilledButton(
                key: const Key('login_submit'),
                onPressed: _busy ? null : _submit,
                child: _busy
                    ? const SizedBox(width: 22, height: 22, child: CircularProgressIndicator(strokeWidth: 2.5, color: Colors.white))
                    : const Text(S.login),
              ),
              if (GoogleAuthService.isConfigured) ...[
                const SizedBox(height: 12),
                OutlinedButton.icon(
                  key: const Key('login_google'),
                  onPressed: _busy ? null : _google,
                  icon: const CircleAvatar(
                    radius: 11,
                    backgroundColor: TourVColors.primary,
                    child: Text('G', style: TextStyle(color: Colors.white, fontSize: 13, fontWeight: FontWeight.w700)),
                  ),
                  label: const Text(S.loginWithGoogle),
                  style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(48)),
                ),
              ],
              const SizedBox(height: 12),
              Wrap(
                alignment: WrapAlignment.center,
                crossAxisAlignment: WrapCrossAlignment.center,
                children: [
                  const Text(S.noAccount),
                  TextButton(onPressed: () => context.push('/register'), child: const Text(S.createAccount)),
                ],
              ),
              const Divider(height: 32),
              OutlinedButton.icon(
                onPressed: _busy ? null : () => ref.read(authControllerProvider.notifier).continueAsGuest(),
                icon: const Icon(Icons.explore_outlined, color: TourVColors.primary),
                label: const Text(S.continueAsGuest, style: TextStyle(color: TourVColors.primary)),
                style: OutlinedButton.styleFrom(
                  minimumSize: const Size.fromHeight(48),
                  shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(24)),
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
