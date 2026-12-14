import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:image_picker/image_picker.dart';

import '../../../../core/api/api_exception.dart';
import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/storage/local_store.dart';
import '../../../../core/theme/app_theme.dart';
import '../../../../core/utils/vietnam_phone.dart';
import '../../../ai/chatbot_screen.dart';
import '../../../ai/draft_history.dart';
import '../../../auth/data/saved_login.dart';
import '../../../auth/presentation/providers/auth_controller.dart';
import '../../../auth/presentation/widgets/auth_scaffold.dart';
import '../../../places/presentation/providers/places_providers.dart';
import '../../../social/data/social_repository.dart';
import '../../../social/domain/social_models.dart';
import '../../../social/presentation/providers/social_providers.dart';
import '../../../social/presentation/screens/people_screens.dart';
import '../../../social/presentation/widgets/social_widgets.dart';
import '../../../../core/widgets/state_views.dart';

void _snack(BuildContext context, String text, {bool error = false}) => ScaffoldMessenger.of(context)
  ..hideCurrentSnackBar()
  ..showSnackBar(SnackBar(content: Text(text), backgroundColor: error ? TourVColors.danger : null));

/// Tab Cá nhân: hồ sơ của tôi (XH04) + bài viết, nút Cài đặt. Khách thấy lời mời đăng nhập.
class MyProfileScreen extends ConsumerWidget {
  const MyProfileScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final auth = ref.watch(authControllerProvider).value;
    final user = auth?.user;
    if (user == null) {
      return Scaffold(
        appBar: AppBar(title: const Text(S.tabProfile)),
        body: ListView(padding: const EdgeInsets.all(24), children: [
          const CircleAvatar(radius: 40, backgroundColor: TourVColors.mint, child: Icon(Icons.person, size: 40, color: Colors.white)),
          const SizedBox(height: 16),
          Text(S.guest, textAlign: TextAlign.center, style: Theme.of(context).textTheme.headlineSmall),
          const SizedBox(height: 8),
          const Text(S.guestHint, textAlign: TextAlign.center),
          const SizedBox(height: 24),
          FilledButton(onPressed: () => ref.read(authControllerProvider.notifier).logout(), child: const Text(S.login)),
          TextButton(onPressed: () => _showAbout(context), child: const Text(S.aboutApp)),
        ]),
      );
    }

    final profile = ref.watch(userProfileProvider(user.id));
    return Scaffold(
      appBar: AppBar(
        title: const Text(S.tabProfile),
        actions: [IconButton(tooltip: S.settings, onPressed: () => context.push('/settings'), icon: const Icon(Icons.settings_outlined))],
      ),
      body: profile.when(
        loading: () => const SkeletonList(),
        error: (e, _) => ErrorState(error: e, onRetry: () => ref.invalidate(userProfileProvider(user.id))),
        data: (p) => ProfileTabsView(
          profile: p,
          header: ProfileHeader(
            profile: p,
            actions: Row(children: [
              Expanded(
                child: OutlinedButton.icon(
                  onPressed: () => context.push('/settings/profile'),
                  icon: const Icon(Icons.edit_outlined),
                  label: const Text(S.editProfile),
                ),
              ),
              const SizedBox(width: 8),
              Expanded(
                child: OutlinedButton.icon(
                  key: const Key('open_friend_requests'),
                  onPressed: () => context.push('/friend-requests'),
                  icon: const Icon(Icons.person_add_alt),
                  label: const Text(S.friendRequests),
                ),
              ),
            ]),
          ),
        ),
      ),
    );
  }
}

void _showAbout(BuildContext context) => showAboutDialog(
      context: context,
      applicationName: 'TourV',
      applicationLegalese: S.aboutText,
      children: const [SizedBox(height: 12), Text(S.dataCredits)],
    );

class SettingsScreen extends ConsumerWidget {
  const SettingsScreen({super.key});

  Future<void> _delete(BuildContext context, WidgetRef ref, bool hasPassword) async {
    final password = TextEditingController();
    final ok = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text(S.deleteAccount),
        content: Column(mainAxisSize: MainAxisSize.min, children: [
          const Text(S.deleteAccountWarning),
          if (hasPassword) TextField(controller: password, obscureText: true, decoration: const InputDecoration(labelText: S.password)),
        ]),
        actions: [
          TextButton(onPressed: () => Navigator.pop(context, false), child: const Text(S.cancel)),
          TextButton(
            style: TextButton.styleFrom(foregroundColor: TourVColors.danger),
            onPressed: () => Navigator.pop(context, true),
            child: const Text(S.confirmDelete),
          ),
        ],
      ),
    );
    if (ok != true || !context.mounted) return;
    try {
      await ref.read(socialRepositoryProvider).deleteAccount(password: hasPassword ? password.text : null);
      // TK06: xóa luôn lịch sử lịch trình AI, lịch sử trợ lý, dữ liệu SOS/danh bạ và mật khẩu đã nhớ trên máy này.
      await ref.read(draftHistoryProvider.notifier).clear();
      ref.read(chatControllerProvider.notifier).clear();
      await LocalStore.clearSafetyUserData();
      final email = ref.read(authControllerProvider).value?.user?.email;
      if (email != null) await ref.read(savedLoginStoreProvider).forget(email);
      if (!context.mounted) return;
      _snack(context, S.accountDeleted);
      await ref.read(authControllerProvider.notifier).logout();
    } on ApiException catch (e) {
      if (context.mounted) _snack(context, e.fieldError('password') ?? e.message, error: true);
    }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final me = ref.watch(myProfileProvider);
    final hasPassword = me.value?.hasPassword ?? true;
    return Scaffold(
      appBar: AppBar(title: const Text(S.settings)),
      body: ListView(children: [
        ListTile(leading: const Icon(Icons.person_outline), title: const Text(S.editProfile), onTap: () => context.push('/settings/profile')),
        ListTile(leading: const Icon(Icons.interests_outlined), title: const Text(S.interestsTitle), onTap: () => context.push('/interests')),
        ListTile(leading: const Icon(Icons.lock_outline), title: const Text(S.privacyTitle), onTap: () => context.push('/settings/privacy')),
        ListTile(leading: const Icon(Icons.password), title: const Text(S.changePassword), onTap: () => context.push('/settings/password')),
        ListTile(leading: const Icon(Icons.block), title: const Text(S.blockedUsers), onTap: () => context.push('/settings/blocked')),
        ListTile(leading: const Icon(Icons.inventory_2_outlined), title: const Text(S.myProposals), onTap: () => context.push('/my-proposals')),
        ListTile(leading: const Icon(Icons.info_outline), title: const Text(S.aboutApp), onTap: () => _showAbout(context)),
        const Divider(),
        ListTile(
          leading: const Icon(Icons.logout),
          title: const Text(S.logout),
          onTap: () async {
            await ref.read(authControllerProvider.notifier).logout();
          },
        ),
        ListTile(
          leading: const Icon(Icons.delete_forever_outlined, color: TourVColors.danger),
          title: const Text(S.deleteAccount, style: TextStyle(color: TourVColors.danger)),
          onTap: () => _delete(context, ref, hasPassword),
        ),
      ]),
    );
  }
}

/// TK04: họ tên, giới thiệu, ảnh đại diện.
class EditProfileScreen extends ConsumerStatefulWidget {
  const EditProfileScreen({super.key});
  @override
  ConsumerState<EditProfileScreen> createState() => _EditProfileScreenState();
}

class _EditProfileScreenState extends ConsumerState<EditProfileScreen> {
  final _form = GlobalKey<FormState>();
  final _name = TextEditingController();
  final _bio = TextEditingController();
  final _phone = TextEditingController();
  String? _avatar;
  bool _loaded = false;
  bool _busy = false;

  @override
  void dispose() {
    _name.dispose();
    _bio.dispose();
    _phone.dispose();
    super.dispose();
  }

  Future<void> _pickAvatar() async {
    final file = await ImagePicker().pickImage(source: ImageSource.gallery, maxWidth: 1024, imageQuality: 90);
    if (file == null || !mounted) return;
    setState(() => _busy = true);
    try {
      final img = await ref.read(socialRepositoryProvider).uploadImage(file.path, folder: 'avatars');
      if (mounted) setState(() => _avatar = img.url);
    } on ApiException catch (e) {
      if (mounted) _snack(context, e.message, error: true);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _save() async {
    if (!_form.currentState!.validate()) return;
    setState(() => _busy = true);
    try {
      final me = await ref.read(socialRepositoryProvider).updateProfile(
          fullName: _name.text.trim(), bio: _bio.text.trim(), avatarUrl: _avatar, phoneNumber: normalizeVietnamMobile(_phone.text));
      ref.read(authControllerProvider.notifier).updateUserProfile(fullName: me.fullName, avatarUrl: me.avatarUrl);
      ref.invalidate(myProfileProvider);
      ref.invalidate(userProfileProvider(me.id));
      if (!mounted) return;
      _snack(context, S.profileSaved);
      context.pop();
    } on ApiException catch (e) {
      if (mounted) {
        _snack(context, e.fieldError('fullName') ?? e.fieldError('bio') ?? e.fieldError('phoneNumber') ?? e.message, error: true);
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final me = ref.watch(myProfileProvider);
    if (!_loaded && me.hasValue) {
      _loaded = true;
      _name.text = me.value!.fullName;
      _bio.text = me.value!.bio ?? '';
      _phone.text = me.value!.phoneNumber == null ? '' : formatVietnamMobile(me.value!.phoneNumber!);
      _avatar = me.value!.avatarUrl;
    }
    return Scaffold(
      appBar: AppBar(title: const Text(S.editProfile)),
      body: !_loaded && me.hasError
          ? Center(
              child: Padding(
                padding: const EdgeInsets.all(24),
                child: Column(mainAxisSize: MainAxisSize.min, children: [
                  Text(me.error is ApiException ? (me.error! as ApiException).message : S.unknownError, textAlign: TextAlign.center),
                  const SizedBox(height: 12),
                  FilledButton(onPressed: () => ref.invalidate(myProfileProvider), child: const Text(S.retry)),
                ]),
              ),
            )
          : me.isLoading && !_loaded
              ? const Center(child: CircularProgressIndicator())
              : Form(
              key: _form,
              child: ListView(padding: const EdgeInsets.all(16), children: [
                Center(child: UserAvatar(name: _name.text, url: _avatar, radius: 48)),
                TextButton.icon(onPressed: _busy ? null : _pickAvatar, icon: const Icon(Icons.photo_camera_outlined), label: const Text(S.changeAvatar)),
                TextFormField(
                  controller: _name,
                  maxLength: 100,
                  decoration: const InputDecoration(labelText: S.fullName),
                  validator: AuthValidators.fullName,
                ),
                TextFormField(controller: _bio, maxLength: 500, maxLines: 3, decoration: const InputDecoration(labelText: S.bio)),
                TextFormField(
                  key: const Key('profile_phone'),
                  controller: _phone,
                  keyboardType: TextInputType.phone,
                  decoration: InputDecoration(
                    labelText: S.phoneOptional,
                    hintText: S.phoneHint,
                    helperText: S.phonePrivate,
                    helperMaxLines: 3,
                    suffixIcon: ValueListenableBuilder(
                      valueListenable: _phone,
                      builder: (_, v, _) => v.text.isEmpty
                          ? const SizedBox.shrink()
                          : IconButton(icon: const Icon(Icons.clear), tooltip: S.delete, onPressed: _phone.clear),
                    ),
                  ),
                  validator: AuthValidators.optionalPhone,
                ),
                const SizedBox(height: 8),
                const SizedBox(height: 16),
                FilledButton(onPressed: _busy ? null : _save, child: const Text(S.save)),
              ]),
            ),
    );
  }
}

/// TK04: chọn ít nhất 3 sở thích (dùng cho gợi ý địa điểm S1).
class InterestsScreen extends ConsumerStatefulWidget {
  const InterestsScreen({super.key, this.onboarding = false});
  final bool onboarding;
  @override
  ConsumerState<InterestsScreen> createState() => _InterestsScreenState();
}

class _InterestsScreenState extends ConsumerState<InterestsScreen> {
  static const min = 3;
  Set<int>? _selected;
  bool _busy = false;

  Future<void> _save() async {
    setState(() => _busy = true);
    try {
      await ref.read(socialRepositoryProvider).updateInterests(_selected!.toList());
      ref.invalidate(myProfileProvider);
      if (mounted) context.pop();
    } on ApiException catch (e) {
      if (mounted) _snack(context, e.fieldError('tagIds') ?? e.message, error: true);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final tags = ref.watch(tagsProvider);
    final me = ref.watch(myProfileProvider);
    _selected ??= me.value?.interestTagIds.toSet();
    final selected = _selected ?? const <int>{};
    return PopScope(
      canPop: !widget.onboarding,
      child: Scaffold(
        appBar: AppBar(title: const Text(S.interestsTitle), automaticallyImplyLeading: !widget.onboarding),
        body: !widget.onboarding && _selected == null && me.hasError
            ? Center(
                child: Padding(
                  padding: const EdgeInsets.all(24),
                  child: Column(mainAxisSize: MainAxisSize.min, children: [
                    Text(me.error is ApiException ? (me.error! as ApiException).message : S.unknownError, textAlign: TextAlign.center),
                    const SizedBox(height: 12),
                    FilledButton(onPressed: () => ref.invalidate(myProfileProvider), child: const Text(S.retry)),
                  ]),
                ),
              )
            : !widget.onboarding && _selected == null && me.isLoading
                ? const Center(child: CircularProgressIndicator())
                : tags.when(
                    loading: () => const SkeletonList(),
                    error: (e, _) => Center(
                      child: Padding(
                        padding: const EdgeInsets.all(24),
                        child: Column(mainAxisSize: MainAxisSize.min, children: [
                          Text(e is ApiException ? e.message : S.unknownError, textAlign: TextAlign.center),
                          const SizedBox(height: 12),
                          FilledButton(onPressed: () => ref.invalidate(tagsProvider), child: const Text(S.retry)),
                        ]),
                      ),
                    ),
                    data: (list) => ListView(padding: const EdgeInsets.all(16), children: [
                      Text(S.interestsHint(min)),
                      const SizedBox(height: 16),
                      Wrap(spacing: 8, runSpacing: 8, children: [
                        for (final t in list)
                          FilterChip(
                            key: Key('interest_${t.id}'),
                            label: Text(t.name),
                            selected: selected.contains(t.id),
                            onSelected: (on) => setState(() {
                              final current = _selected ??= <int>{};
                              on ? current.add(t.id) : current.remove(t.id);
                            }),
                          ),
                      ]),
                      const SizedBox(height: 24),
                      Text(S.interestsSelected(selected.length, min), textAlign: TextAlign.center),
                      const SizedBox(height: 8),
                      FilledButton(
                        key: const Key('save_interests'),
                        onPressed: selected.length >= min && !_busy
                            ? () {
                                _selected ??= {...selected};
                                _save();
                              }
                            : null,
                        child: Text(widget.onboarding ? S.continueText : S.save),
                      ),
                    ]),
                  ),
      ),
    );
  }
}

/// TK05: quyền riêng tư.
class PrivacyScreen extends ConsumerStatefulWidget {
  const PrivacyScreen({super.key});
  @override
  ConsumerState<PrivacyScreen> createState() => _PrivacyScreenState();
}

class _PrivacyScreenState extends ConsumerState<PrivacyScreen> {
  Privacy? _p;

  Future<void> _update(Privacy p) async {
    final old = _p;
    setState(() => _p = p);
    try {
      final saved = await ref.read(socialRepositoryProvider).updatePrivacy(p);
      ref.invalidate(myProfileProvider);
      if (mounted) setState(() => _p = saved);
    } on ApiException catch (e) {
      if (mounted) {
        setState(() => _p = old);
        _snack(context, e.message, error: true);
      }
    }
  }

  Widget _visibility(String title, Audience value, ValueChanged<Audience> onChanged) => Padding(
        padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
        child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Text(title, style: Theme.of(context).textTheme.titleSmall),
          const SizedBox(height: 6),
          SegmentedButton<Audience>(
            segments: [for (final v in Audience.values) ButtonSegment(value: v, label: Text(visibilityLabel(v)))],
            selected: {value},
            onSelectionChanged: (s) => onChanged(s.first),
          ),
        ]),
      );

  @override
  Widget build(BuildContext context) {
    final me = ref.watch(myProfileProvider);
    _p ??= me.value?.privacy;
    final p = _p;
    return Scaffold(
      appBar: AppBar(title: const Text(S.privacyTitle)),
      body: p != null
          ? ListView(children: [
              _visibility(S.defaultPostVisibility, p.defaultPost, (v) => _update(p.copyWith(defaultPost: v))),
              _visibility(S.defaultCheckInVisibility, p.defaultCheckIn, (v) => _update(p.copyWith(defaultCheckIn: v))),
              _visibility(S.footprintVisibility, p.footprint, (v) => _update(p.copyWith(footprint: v))),
              SwitchListTile(title: const Text(S.searchable), value: p.searchable, onChanged: (v) => _update(p.copyWith(searchable: v))),
            ])
          : me.hasError
              ? Center(
                  child: Padding(
                    padding: const EdgeInsets.all(24),
                    child: Column(mainAxisSize: MainAxisSize.min, children: [
                      Text(me.error is ApiException ? (me.error! as ApiException).message : S.unknownError, textAlign: TextAlign.center),
                      const SizedBox(height: 12),
                      FilledButton(onPressed: () => ref.invalidate(myProfileProvider), child: const Text(S.retry)),
                    ]),
                  ),
                )
              : const Center(child: CircularProgressIndicator()),
    );
  }
}

/// TK03: đổi mật khẩu (các phiên khác bị đăng xuất).
class ChangePasswordScreen extends ConsumerStatefulWidget {
  const ChangePasswordScreen({super.key});
  @override
  ConsumerState<ChangePasswordScreen> createState() => _ChangePasswordScreenState();
}

class _ChangePasswordScreenState extends ConsumerState<ChangePasswordScreen> {
  final _form = GlobalKey<FormState>();
  final _current = TextEditingController();
  final _next = TextEditingController();
  bool _busy = false;
  Map<String, List<String>> _errors = const {};

  @override
  void dispose() {
    _current.dispose();
    _next.dispose();
    super.dispose();
  }

  Future<void> _save() async {
    setState(() => _errors = const {});
    if (!_form.currentState!.validate()) return;
    setState(() => _busy = true);
    try {
      await ref.read(socialRepositoryProvider).changePassword(_current.text, _next.text);
      final email = ref.read(authControllerProvider).value?.user?.email;
      if (email != null) await ref.read(savedLoginStoreProvider).replacePassword(email, _next.text);
      if (!mounted) return;
      _snack(context, S.passwordChanged);
      context.pop();
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() => _errors = e.fieldErrors);
      _form.currentState!.validate();
      if (e.fieldErrors.isEmpty) _snack(context, e.message, error: true);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final hasPassword = ref.watch(myProfileProvider).value?.hasPassword ?? true;
    return Scaffold(
      appBar: AppBar(title: const Text(S.changePassword)),
      body: Form(
        key: _form,
        child: ListView(padding: const EdgeInsets.all(16), children: [
          if (hasPassword)
            TextFormField(
              controller: _current,
              obscureText: true,
              decoration: const InputDecoration(labelText: S.currentPassword),
              validator: (v) => AuthValidators.requiredPassword(v) ?? _errors['currentPassword']?.first,
            ),
          const SizedBox(height: 12),
          TextFormField(
            controller: _next,
            obscureText: true,
            decoration: const InputDecoration(labelText: S.newPassword, helperText: S.passwordRule),
            validator: (v) => AuthValidators.newPassword(v) ?? _errors['newPassword']?.first,
          ),
          const SizedBox(height: 24),
          FilledButton(onPressed: _busy ? null : _save, child: const Text(S.save)),
        ]),
      ),
    );
  }
}

/// TK03: quên mật khẩu: nhập email -> nhận mã 6 số -> đặt mật khẩu mới.
class ForgotPasswordScreen extends ConsumerStatefulWidget {
  const ForgotPasswordScreen({super.key});
  @override
  ConsumerState<ForgotPasswordScreen> createState() => _ForgotPasswordScreenState();
}

class _ForgotPasswordScreenState extends ConsumerState<ForgotPasswordScreen> {
  final _form = GlobalKey<FormState>();
  final _email = TextEditingController();
  final _code = TextEditingController();
  final _password = TextEditingController();
  bool _codeSent = false;
  bool _busy = false;

  @override
  void dispose() {
    for (final c in [_email, _code, _password]) {
      c.dispose();
    }
    super.dispose();
  }

  Future<void> _submit() async {
    if (!_form.currentState!.validate()) return;
    setState(() => _busy = true);
    final repo = ref.read(socialRepositoryProvider);
    try {
      if (!_codeSent) {
        await repo.forgotPassword(_email.text.trim());
        if (mounted) {
          setState(() => _codeSent = true);
          showInfoSnack(context, S.codeSent);
        }
      } else {
        await repo.resetPassword(email: _email.text.trim(), code: _code.text.trim(), newPassword: _password.text);
        await ref.read(savedLoginStoreProvider).replacePassword(_email.text.trim(), _password.text);
        if (!mounted) return;
        showInfoSnack(context, S.resetDone);
        context.pop();
      }
    } on ApiException catch (e) {
      if (mounted) showErrorSnack(context, e.fieldError('newPassword') ?? e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => AuthScaffold(
        showBack: true,
        child: Form(
          key: _form,
          child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            Text(S.resetPasswordTitle, textAlign: TextAlign.center, style: Theme.of(context).textTheme.titleLarge),
            const SizedBox(height: 8),
            const Text(S.resetPasswordHint, textAlign: TextAlign.center),
            const SizedBox(height: 16),
            TextFormField(
              controller: _email,
              enabled: !_codeSent,
              keyboardType: TextInputType.emailAddress,
              decoration: const InputDecoration(labelText: S.email, prefixIcon: Icon(Icons.email_outlined)),
              validator: AuthValidators.email,
            ),
            if (_codeSent) ...[
              const SizedBox(height: 16),
              TextFormField(
                controller: _code,
                keyboardType: TextInputType.number,
                maxLength: 6,
                decoration: const InputDecoration(labelText: S.otpCode, prefixIcon: Icon(Icons.pin_outlined)),
                validator: AuthValidators.otp,
              ),
              TextFormField(
                controller: _password,
                obscureText: true,
                decoration: const InputDecoration(labelText: S.newPassword, helperText: S.passwordRule, prefixIcon: Icon(Icons.lock_outline)),
                validator: AuthValidators.newPassword,
              ),
            ],
            const SizedBox(height: 24),
            FilledButton(onPressed: _busy ? null : _submit, child: Text(_codeSent ? S.save : S.sendCode)),
          ]),
        ),
      );
}
