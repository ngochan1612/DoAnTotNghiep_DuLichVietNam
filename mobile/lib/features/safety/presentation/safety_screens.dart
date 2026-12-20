import 'dart:async';

import 'package:flutter/services.dart' show HapticFeedback;
import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/api/api_exception.dart';
import '../../../core/l10n/strings_vi.dart';
import '../../../core/location/location_service.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/utils/vietnam_phone.dart';
import '../../auth/presentation/providers/auth_controller.dart';
import '../../auth/presentation/widgets/require_login.dart';
import '../../places/data/places_repository.dart';
import '../../places/presentation/providers/places_providers.dart';
import '../../social/data/social_repository.dart';
import '../../social/domain/social_models.dart' show UserSummary;
import '../../social/presentation/widgets/social_widgets.dart';
import '../data/safety_repository.dart';
import 'safety_timer_card.dart';
import 'safety_providers.dart';
import 'sos_controller.dart';
import 'sos_offline_screens.dart';
import '../domain/sos_offline.dart';
import '../../../core/widgets/state_views.dart';

void _snack(BuildContext context, String text, {bool error = false}) => ScaffoldMessenger.of(context)
  ..hideCurrentSnackBar()
  ..showSnackBar(SnackBar(content: Text(text), backgroundColor: error ? TourVColors.danger : null));

String _hhmm(DateTime utc) {
  final l = utc.toLocal();
  return '${l.hour.toString().padLeft(2, '0')}:${l.minute.toString().padLeft(2, '0')}';
}

/// Tab An toàn: SOS (AT02), liên hệ khẩn cấp (AT01), danh bạ khẩn cấp offline (AT03).
class SafetyScreen extends ConsumerStatefulWidget {
  const SafetyScreen({super.key});
  @override
  ConsumerState<SafetyScreen> createState() => _SafetyScreenState();
}

class _SafetyScreenState extends ConsumerState<SafetyScreen> {
  late final AppLifecycleListener _lifecycle;

  @override
  void initState() {
    super.initState();
    // SOS chờ gửi (PendingOffline) được gửi lại khi mở màn hình hoặc khi app quay lại.
    Future.microtask(_refresh);
    _lifecycle = AppLifecycleListener(onResume: _refresh);
  }

  @override
  void dispose() {
    _lifecycle.dispose();
    super.dispose();
  }

  Future<void> _refresh() async {
    if (ref.read(authControllerProvider).value?.isSignedIn ?? false) {
      await ref.read(sosControllerProvider.notifier).refresh();
      ref.invalidate(incomingSosProvider);
    }
    await ref.read(sosConnectionProvider.notifier).check();
  }

  @override
  Widget build(BuildContext context) {
    final user = ref.watch(authControllerProvider).value?.user;
    final sos = ref.watch(sosControllerProvider);
    ref.watch(sosRealtimeProvider);
    ref.listen(sosControllerProvider, (prev, next) {
      if (next.error != null && next.error != prev?.error) _snack(context, next.error!, error: true);
    });

    return Scaffold(
      appBar: AppBar(title: const Text(S.tabSafety)),
      body: RefreshIndicator(
        onRefresh: _refresh,
        child: ListView(padding: const EdgeInsets.all(16), children: [
          if (user == null)
            Card(
              child: Padding(
                padding: const EdgeInsets.all(16),
                child: Column(children: [
                  const Text(S.sosLoginRequired, textAlign: TextAlign.center),
                  const SizedBox(height: 12),
                  FilledButton(onPressed: () => ref.read(authControllerProvider.notifier).logout(), child: const Text(S.login)),
                ]),
              ),
            )
          else ...[
            const _IncomingSos(),
            if (sos.active != null)
              _Banner(
                color: TourVColors.danger,
                icon: Icons.sos,
                text: '${S.sosActive} · ${S.sosStatus(sos.active!.status)}',
                action: S.viewDetail,
                onTap: () => context.push('/sos/${sos.active!.id}'),
              ),
            if (sos.pendingOffline)
              _Banner(
                color: Colors.orange.shade800,
                icon: Icons.cloud_off,
                text: S.sosPendingOffline,
                action: S.sosRetry,
                onTap: () => ref.read(sosControllerProvider.notifier).retryPending(),
              ),
            const SizedBox(height: 8),
            // Nút SOS đặt đầu tab để thấy ngay khi mở.
            Center(child: SosButton(userName: user.fullName, enabled: sos.active == null && !sos.pendingOffline && !sos.sending)),
            const SizedBox(height: 8),
            Text(S.sosInfo, textAlign: TextAlign.center, style: Theme.of(context).textTheme.bodySmall),
            const SizedBox(height: 12),
          ],
          if (user == null) const SizedBox(height: 12),
          // SOS hai chế độ (chốt 05/12/2026): Online / Offline và các công cụ dùng được khi mất mạng.
          const SosModeSection(),
          if (user != null) ...[
            const SizedBox(height: 12),
            const _ContactsCard(),
            const SizedBox(height: 16),
            const SafetyTimerCard(),
          ],
          const SizedBox(height: 16),
          const DirectorySection(),
        ]),
      ),
    );
  }
}

class _Banner extends StatelessWidget {
  const _Banner({required this.color, required this.icon, required this.text, required this.action, required this.onTap});
  final Color color;
  final IconData icon;
  final String text;
  final String action;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) => Card(
        color: color.withValues(alpha: 0.08),
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(16), side: BorderSide(color: color)),
        child: ListTile(
          leading: Icon(icon, color: color),
          title: Text(text, style: TextStyle(color: color, fontWeight: FontWeight.w600)),
          trailing: TextButton(onPressed: onTap, child: Text(action)),
          onTap: onTap,
        ),
      );
}

class _IncomingSos extends ConsumerWidget {
  const _IncomingSos();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final incoming = ref.watch(incomingSosProvider).value ?? const <SosEvent>[];
    return Column(children: [
      for (final e in incoming)
        _Banner(
          color: TourVColors.danger,
          icon: Icons.warning_amber_rounded,
          text: S.sosFrom(e.user.fullName),
          action: S.viewDetail,
          onTap: () => context.push('/sos/${e.id}'),
        ),
    ]);
  }
}

/// Nút SOS: giữ 3 giây là gửi ngay; thả tay trước 3 giây là hủy. Chốt ngày 04/12/2026: bỏ bước đếm ngược 5 giây,
/// gửi nhầm thì bấm "Tôi đã an toàn".
class SosButton extends ConsumerStatefulWidget {
  const SosButton({super.key, required this.userName, required this.enabled});
  final String userName;
  final bool enabled;

  @override
  ConsumerState<SosButton> createState() => _SosButtonState();
}

class _SosButtonState extends ConsumerState<SosButton> with SingleTickerProviderStateMixin {
  static const holdDuration = Duration(seconds: 3);
  late final AnimationController _hold = AnimationController(vsync: this, duration: holdDuration)
    ..addListener(() => setState(() {}))
    ..addStatusListener((s) {
      if (s == AnimationStatus.completed) _send();
    });

  @override
  void dispose() {
    _hold.dispose();
    super.dispose();
  }

  Future<void> _send() async {
    _hold.reset();
    HapticFeedback.heavyImpact();
    final controller = ref.read(sosControllerProvider.notifier);
    await controller.send(widget.userName);
    if (!mounted) return;
    final state = ref.read(sosControllerProvider);
    if (state.active != null) {
      _snack(context, S.sosSent);
      context.push('/sos/${state.active!.id}');
    } else if (state.pendingOffline) {
      await showDialog<void>(
        context: context,
        builder: (context) => AlertDialog(
          title: const Text(S.sosOfflineTitle),
          content: const Text(S.sosOfflineBody),
          actions: [TextButton(onPressed: () => Navigator.pop(context), child: const Text(S.close))],
        ),
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final sending = ref.watch(sosControllerProvider.select((s) => s.sending));
    final holding = _hold.value > 0;
    return Column(children: [
      Listener(
        onPointerDown: widget.enabled ? (_) => _hold.forward(from: 0) : null,
        onPointerUp: (_) {
          if (!_hold.isCompleted) _hold.reset();
        },
        onPointerCancel: (_) => _hold.reset(),
        child: SizedBox(
          key: const Key('sos_button'),
          width: 200,
          height: 200,
          child: Stack(alignment: Alignment.center, children: [
            SizedBox(
              width: 200,
              height: 200,
              child: CircularProgressIndicator(
                value: _hold.value,
                strokeWidth: 10,
                backgroundColor: TourVColors.danger.withValues(alpha: 0.15),
                color: TourVColors.danger,
              ),
            ),
            Container(
              width: 168,
              height: 168,
              decoration: BoxDecoration(
                shape: BoxShape.circle,
                color: widget.enabled ? TourVColors.danger : Colors.grey,
                boxShadow: [BoxShadow(color: TourVColors.danger.withValues(alpha: 0.35), blurRadius: 24, spreadRadius: 2)],
              ),
              alignment: Alignment.center,
              child: sending
                  ? const CircularProgressIndicator(color: Colors.white)
                  : const Text('SOS', style: TextStyle(color: Colors.white, fontSize: 48, fontWeight: FontWeight.w900, letterSpacing: 4)),
            ),
          ]),
        ),
      ),
      const SizedBox(height: 8),
      Text(sending ? S.sosSending : holding ? S.sosHolding : S.sosHold, style: Theme.of(context).textTheme.titleSmall),
    ]);
  }
}

class _ContactsCard extends ConsumerWidget {
  const _ContactsCard();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final contacts = ref.watch(contactsProvider).value;
    final count = contacts?.length ?? 0;
    return Card(
      child: ListTile(
        leading: const Icon(Icons.contact_phone_outlined, color: TourVColors.primary),
        title: const Text(S.emergencyContacts),
        subtitle: Text(count == 0 ? S.sosNoContacts : contacts!.map((c) => c.name).join(', ')),
        trailing: TextButton(onPressed: () => context.push('/safety/contacts'), child: const Text(S.manage)),
        onTap: () => context.push('/safety/contacts'),
      ),
    );
  }
}

/// AT03: 112 -> số khẩn cấp quốc gia -> đường dây nóng du lịch của tỉnh -> 5 cơ sở hỗ trợ gần nhất. Lưu Hive để dùng offline.
class DirectorySection extends ConsumerStatefulWidget {
  const DirectorySection({super.key});
  @override
  ConsumerState<DirectorySection> createState() => _DirectorySectionState();
}

class _DirectorySectionState extends ConsumerState<DirectorySection> {
  int? _provinceId;
  List<Hotline> _hotlines = const [];
  List<Facility> _facilities = const [];
  /// Số cơ sở hỗ trợ của tỉnh đã tải sẵn cho SOS Offline.
  int _packCount = 0;
  int _syncGeneration = 0;
  bool _syncing = false;
  bool _locating = false;

  SafetyRepository get _repo => ref.read(safetyRepositoryProvider);

  @override
  void initState() {
    super.initState();
    _provinceId = savedDirectoryProvince();
    _hotlines = _repo.cachedHotlines(_provinceId);
    _facilities = _repo.cachedFacilities();
    Future.microtask(_sync);
  }

  Future<void> _sync() async {
    setState(() => _syncing = true);
    final generation = ++_syncGeneration;
    final provinceId = _provinceId;
    final repo = _repo;
    final list = await repo.syncHotlines(provinceId);
    if (!mounted || generation != _syncGeneration) return;
    if (provinceId != null) await repo.syncHotlines(null); // giữ bản quốc gia cho nút gọi khẩn cấp
    // SOS Offline: tải sẵn mọi cơ sở hỗ trợ của tỉnh để tìm nơi gần nhất khi mất mạng.
    final packCount = provinceId == null ? 0 : await repo.syncFacilityPack(provinceId);
    if (mounted && generation == _syncGeneration) {
      setState(() {
        _hotlines = list;
        _packCount = packCount;
        _syncing = false;
      });
    }
  }

  Future<void> _choose(int? id) async {
    await saveDirectoryProvince(id);
    if (!mounted) return;
    setState(() {
      _provinceId = id;
      _hotlines = _repo.cachedHotlines(id);
    });
    await _sync();
  }

  /// Vị trí chỉ lấy khi người dùng bấm.
  Future<void> _useMyLocation() async {
    setState(() => _locating = true);
    try {
      final pos = await ref.read(locationServiceProvider).currentForDirectory();
      if (!mounted) return;
      final province = await ref.read(placesRepositoryProvider).locateProvince(pos.lat, pos.lng);
      if (!mounted) return;
      final facilities = await _repo.facilities(pos.lat, pos.lng);
      if (!mounted) return;
      setState(() => _facilities = facilities);
      await _choose(province?.id);
      if (province == null && mounted) _snack(context, S.chooseProvinceHint);
    } on LocationException catch (e) {
      if (mounted) _snack(context, e.message, error: true);
    } on ApiException catch (e) {
      if (e.statusCode == null) {
        await _nearestOffline();
      } else if (mounted) {
        _snack(context, e.message, error: true);
      }
    } finally {
      if (mounted) setState(() => _locating = false);
    }
  }

  /// Mất mạng: tìm 5 nơi gần nhất trong cơ sở hỗ trợ đã tải sẵn (GPS không cần mạng).
  Future<void> _nearestOffline() async {
    final fix = await sosFix();
    if (fix == null || !mounted) return;
    final near = nearestFacilities(_repo.cachedFacilityPacks(), fix.lat, fix.lng);
    setState(() => _facilities = [
          for (final n in near)
            Facility(name: n.facility.name, category: n.facility.category, phone: n.facility.phone, address: n.facility.address,
                latitude: n.facility.latitude, longitude: n.facility.longitude, distanceKm: n.km),
        ]);
    if (near.isEmpty) _snack(context, _repo.cachedFacilityPacks().isEmpty ? S.noFacilityPack : S.noFacilityNear);
  }

  Future<void> _report(Hotline h) async {
    if (!await ensureSignedIn(context, ref) || !mounted) return;
    final note = TextEditingController();
    final ok = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: Text('${S.reportWrongNumber}: ${h.number}'),
        content: TextField(controller: note, maxLength: 500, decoration: const InputDecoration(labelText: S.note)),
        actions: [
          TextButton(onPressed: () => Navigator.pop(context, false), child: const Text(S.cancel)),
          FilledButton(onPressed: () => Navigator.pop(context, true), child: const Text(S.report)),
        ],
      ),
    );
    if (ok != true) return;
    try {
      await _repo.reportHotline(h.id, note.text.trim().isEmpty ? null : note.text.trim());
      if (mounted) _snack(context, S.reportSent);
    } on ApiException catch (e) {
      if (mounted) _snack(context, e.message, error: true);
    }
  }

  Widget _hotlineTile(Hotline h) => ListTile(
        contentPadding: EdgeInsets.zero,
        leading: CircleAvatar(
          backgroundColor: h.type == 'national' ? TourVColors.danger.withValues(alpha: 0.1) : TourVColors.field,
          child: Icon(Icons.phone, color: h.type == 'national' ? TourVColors.danger : TourVColors.primary),
        ),
        title: Text(h.name),
        subtitle: Text(h.number, style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 16)),
        trailing: FilledButton(style: TourVTheme.compactFilled, onPressed: () => dial(h.number), child: const Text(S.callNumber)),
        onLongPress: () => _report(h),
      );

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final provinces = ref.watch(provincesProvider).value ?? const [];
    final national = _hotlines.where((h) => h.type == 'national').toList();
    final local = _hotlines.where((h) => h.type != 'national').toList();
    return Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
      Row(children: [
        Expanded(
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Text(S.directory, style: theme.textTheme.titleLarge),
            Text(S.directoryOffline, style: theme.textTheme.bodySmall),
          ]),
        ),
        if (_syncing) const SizedBox(width: 18, height: 18, child: CircularProgressIndicator(strokeWidth: 2)),
      ]),
      const SizedBox(height: 8),
      Text(S.nationalNumbers, style: theme.textTheme.titleSmall),
      for (final h in national) _hotlineTile(h),
      const SizedBox(height: 12),
      Text(S.provinceHotline, style: theme.textTheme.titleSmall),
      Row(children: [
        Expanded(
          child: DropdownButtonFormField<int>(
            initialValue: provinces.any((p) => p.id == _provinceId) ? _provinceId : null,
            isExpanded: true,
            decoration: const InputDecoration(hintText: S.chooseProvinceHint),
            items: [for (final p in provinces) DropdownMenuItem(value: p.id, child: Text(p.name))],
            onChanged: _choose,
          ),
        ),
        IconButton(
          tooltip: S.myLocationProvince,
          onPressed: _locating ? null : _useMyLocation,
          icon: _locating
              ? const SizedBox(width: 18, height: 18, child: CircularProgressIndicator(strokeWidth: 2))
              : const Icon(Icons.my_location),
        ),
      ]),
      for (final h in local) _hotlineTile(h),
      if (_provinceId != null && local.isEmpty)
        Padding(padding: const EdgeInsets.symmetric(vertical: 8), child: Text(S.noProvinceHotline, style: theme.textTheme.bodySmall)),
      if (_packCount > 0)
        Padding(
          padding: const EdgeInsets.only(top: 4),
          child: Text(S.facilityPackCount(_packCount), key: const Key('facility_pack_count'), style: theme.textTheme.bodySmall),
        ),
      const SizedBox(height: 12),
      Row(children: [
        Expanded(child: Text(S.nearestFacilities, style: theme.textTheme.titleSmall)),
        TextButton.icon(
          onPressed: _locating ? null : _useMyLocation,
          icon: const Icon(Icons.near_me_outlined, size: 18),
          label: const Text(S.findNearest),
        ),
      ]),
      for (final f in _facilities)
        ListTile(
          contentPadding: EdgeInsets.zero,
          leading: const Icon(Icons.local_hospital_outlined, color: TourVColors.primary),
          title: Text(f.name),
          subtitle: Text([f.category, S.distance(f.distanceKm), ?f.address].join(' · ')),
          trailing: f.phone == null ? null : IconButton(icon: const Icon(Icons.phone), onPressed: () => dial(f.phone!)),
          onTap: () => openMapAt(f.latitude, f.longitude),
        ),
    ]);
  }
}

/// Chi tiết SOS: người gửi thấy trạng thái và nút "Tôi đã an toàn"; người nhận thấy vị trí, pin và nút "Đã thấy".
class SosDetailScreen extends ConsumerStatefulWidget {
  const SosDetailScreen({super.key, required this.id});
  final String id;
  @override
  ConsumerState<SosDetailScreen> createState() => _SosDetailScreenState();
}

class _SosDetailScreenState extends ConsumerState<SosDetailScreen> {
  SosEvent? _event;
  String? _error;
  bool _busy = false;
  Timer? _poll;

  SafetyRepository get _repo => ref.read(safetyRepositoryProvider);

  @override
  void initState() {
    super.initState();
    _load();
    _poll = Timer.periodic(const Duration(seconds: 20), (_) => _load());
  }

  @override
  void dispose() {
    _poll?.cancel();
    super.dispose();
  }

  Future<void> _load() async {
    try {
      final e = await _repo.sos(widget.id);
      if (mounted) setState(() => _event = e);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    }
  }

  Future<void> _run(Future<void> Function() action) async {
    setState(() => _busy = true);
    try {
      await action();
      await _load();
    } on ApiException catch (e) {
      if (mounted) _snack(context, e.message, error: true);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    ref.listen(sosUpdatesProvider, (_, next) {
      if (next.value == widget.id) _load();
    });
    final e = _event;
    final me = ref.watch(authControllerProvider).value?.user?.id;
    if (e == null) {
      return Scaffold(appBar: AppBar(), body: Center(child: _error == null ? const CircularProgressIndicator() : Text(_error!)));
    }
    final mine = e.user.id == me;
    final acked = e.acknowledgedBy.any((u) => u.id == me);
    final emergency = firstEmergencyNumber(_repo);
    final theme = Theme.of(context);
    final loc = e.lastLocation;

    return Scaffold(
      appBar: AppBar(title: Text(mine ? S.sosActive : S.incomingSos)),
      body: ListView(padding: const EdgeInsets.all(16), children: [
        Row(children: [
          UserAvatar(name: e.user.fullName, url: e.user.avatarUrl, radius: 24),
          const SizedBox(width: 12),
          Expanded(
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Text(e.user.fullName, style: theme.textTheme.titleMedium),
              Text(S.startedAt(_hhmm(e.startedAt))),
            ]),
          ),
          Chip(
            label: Text(S.sosStatus(e.status)),
            backgroundColor: e.isOpen ? TourVColors.danger.withValues(alpha: 0.1) : TourVColors.field,
          ),
        ]),
        const SizedBox(height: 12),
        Card(child: Padding(padding: const EdgeInsets.all(12), child: SelectableText(e.message))),
        if (loc != null)
          ListTile(
            contentPadding: EdgeInsets.zero,
            leading: const Icon(Icons.location_on, color: TourVColors.danger),
            title: Text('${loc.latitude.toStringAsFixed(5)}, ${loc.longitude.toStringAsFixed(5)}'),
            subtitle: Text([
              if (loc.batteryPercent != null) S.battery(loc.batteryPercent!),
              loc.isLastKnown ? S.lastKnown(_hhmm(loc.recordedAt)) : S.measuredAt(_hhmm(loc.recordedAt)),
            ].join(' · ')),
            trailing: TextButton(onPressed: () => openMapAt(loc.latitude, loc.longitude), child: const Text(S.openMap)),
          ),
        const SizedBox(height: 8),
        if (e.acknowledgedBy.isEmpty && mine && e.isOpen)
          const Text(S.sosNoAckYet, style: TextStyle(color: TourVColors.danger, fontWeight: FontWeight.w600))
        else if (e.acknowledgedBy.isNotEmpty)
          Wrap(spacing: 6, crossAxisAlignment: WrapCrossAlignment.center, children: [
            const Text(S.sosAcknowledgedBy),
            for (final UserSummary u in e.acknowledgedBy) Chip(avatar: const Icon(Icons.check, size: 16), label: Text(u.fullName)),
          ]),
        const SizedBox(height: 16),
        if (mine && e.isOpen) ...[
          Text(S.sosSharing, style: theme.textTheme.bodySmall),
          Text(S.sosNextUpdate(e.nextUpdateSeconds), style: theme.textTheme.bodySmall),
          const SizedBox(height: 12),
          FilledButton.icon(
            key: const Key('sos_safe'),
            style: FilledButton.styleFrom(backgroundColor: TourVColors.primary, minimumSize: const Size.fromHeight(52)),
            onPressed: _busy
                ? null
                : () => _run(() async {
                      await ref.read(sosControllerProvider.notifier).resolve(e.id);
                      if (context.mounted) context.pop();
                    }),
            icon: const Icon(Icons.verified_user),
            label: const Text(S.sosSafe),
          ),
        ],
        if (!mine && e.isOpen)
          FilledButton.icon(
            key: const Key('sos_ack'),
            style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52)),
            onPressed: _busy || acked ? null : () => _run(() => _repo.acknowledge(e.id)),
            icon: const Icon(Icons.visibility),
            label: const Text(S.sosSeen),
          ),
        if (!mine && e.isOpen && e.senderPhone != null) ...[
          const SizedBox(height: 8),
          FilledButton.tonalIcon(
            key: const Key('sos_call_back'),
            style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(48)),
            onPressed: () => dial(e.senderPhone!),
            icon: const Icon(Icons.call),
            label: Text(S.sosCallBack(e.user.fullName, formatVietnamMobile(e.senderPhone!))),
          ),
        ],
        const SizedBox(height: 8),
        if (emergency != null)
          OutlinedButton.icon(
            style: OutlinedButton.styleFrom(foregroundColor: TourVColors.danger, minimumSize: const Size.fromHeight(48)),
            onPressed: () => dial(emergency.number),
            icon: const Icon(Icons.phone),
            label: Text(S.callHotline(emergency.number)),
          ),
      ]),
    );
  }
}

/// AT01: tối đa 5 liên hệ: người dùng TourV (nhận thông báo đẩy) hoặc số điện thoại (nhận SMS khi mất mạng).
class EmergencyContactsScreen extends ConsumerWidget {
  const EmergencyContactsScreen({super.key});
  static const max = 5;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final data = ref.watch(contactsProvider);
    final count = data.value?.length ?? 0;
    return Scaffold(
      appBar: AppBar(title: Text('${S.emergencyContacts} (${S.contactsCount(count, max)})')),
      floatingActionButton: count >= max
          ? null
          : FloatingActionButton.extended(
              onPressed: () => showModalBottomSheet(
                context: context,
                isScrollControlled: true,
                showDragHandle: true,
                builder: (_) => const _AddContactSheet(),
              ),
              icon: const Icon(Icons.person_add_alt),
              label: const Text(S.addContact),
            ),
      body: data.when(
        loading: () => const SkeletonList(),
        error: (e, _) => ErrorState(error: e, onRetry: () => ref.invalidate(contactsProvider)),
        data: (list) => list.isEmpty
            ? const Center(child: Padding(padding: EdgeInsets.all(32), child: Text(S.sosNoContacts, textAlign: TextAlign.center)))
            : ListView(children: [
                for (final c in list)
                  ListTile(
                    leading: c.user != null
                        ? UserAvatar(name: c.user!.fullName, url: c.user!.avatarUrl)
                        : const CircleAvatar(child: Icon(Icons.phone)),
                    title: Text(c.name),
                    subtitle: Text([?c.relation, c.phoneNumber ?? S.contactFromApp].join(' · ')),
                    trailing: IconButton(
                      icon: const Icon(Icons.delete_outline),
                      onPressed: () async {
                        await ref.read(safetyRepositoryProvider).deleteContact(c.id);
                        ref.invalidate(contactsProvider);
                      },
                    ),
                  ),
              ]),
      ),
    );
  }
}

class _AddContactSheet extends ConsumerStatefulWidget {
  const _AddContactSheet();
  @override
  ConsumerState<_AddContactSheet> createState() => _AddContactSheetState();
}

class _AddContactSheetState extends ConsumerState<_AddContactSheet> {
  bool _byPhone = false;
  final _name = TextEditingController();
  final _phone = TextEditingController();
  final _relation = TextEditingController();
  Timer? _debounce;
  List<UserSummary> _results = const [];
  UserSummary? _picked;
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _debounce?.cancel();
    for (final c in [_name, _phone, _relation]) {
      c.dispose();
    }
    super.dispose();
  }

  void _search(String q) {
    _debounce?.cancel();
    _debounce = Timer(const Duration(milliseconds: 350), () async {
      if (q.trim().length < 2) return;
      final r = await ref.read(socialRepositoryProvider).searchUsers(q.trim());
      if (mounted) setState(() => _results = r);
    });
  }

  Future<void> _save() async {
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await ref.read(safetyRepositoryProvider).addContact(
            userId: _byPhone ? null : _picked?.id,
            phone: _byPhone ? _phone.text.trim() : null,
            name: _name.text.trim().isEmpty ? (_picked?.fullName ?? '') : _name.text.trim(),
            relation: _relation.text.trim().isEmpty ? null : _relation.text.trim(),
          );
      ref.invalidate(contactsProvider);
      if (mounted) Navigator.pop(context);
    } on ApiException catch (e) {
      if (mounted) {
        setState(() => _error = e.fieldError('phoneNumber') ?? e.fieldError('name') ?? e.message);
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => Padding(
        padding: EdgeInsets.fromLTRB(16, 0, 16, MediaQuery.viewInsetsOf(context).bottom + 16),
        child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          Text(S.addContact, style: Theme.of(context).textTheme.titleLarge, textAlign: TextAlign.center),
          const SizedBox(height: 8),
          SegmentedButton<bool>(
            segments: const [
              ButtonSegment(value: false, icon: Icon(Icons.person_search), label: Text(S.contactFromApp)),
              ButtonSegment(value: true, icon: Icon(Icons.phone), label: Text(S.contactByPhone)),
            ],
            selected: {_byPhone},
            onSelectionChanged: (s) => setState(() => _byPhone = s.first),
          ),
          const SizedBox(height: 8),
          if (!_byPhone) ...[
            if (_picked == null) ...[
              TextField(onChanged: _search, decoration: const InputDecoration(hintText: S.contactSearchHint, prefixIcon: Icon(Icons.search))),
              ConstrainedBox(
                constraints: const BoxConstraints(maxHeight: 220),
                child: ListView(shrinkWrap: true, children: [
                  for (final u in _results)
                    ListTile(
                      leading: UserAvatar(name: u.fullName, url: u.avatarUrl),
                      title: Text(u.fullName),
                      onTap: () => setState(() {
                        _picked = u;
                        _name.text = u.fullName;
                      }),
                    ),
                ]),
              ),
            ] else
              ListTile(
                leading: UserAvatar(name: _picked!.fullName, url: _picked!.avatarUrl),
                title: Text(_picked!.fullName),
                trailing: IconButton(icon: const Icon(Icons.close), onPressed: () => setState(() => _picked = null)),
              ),
          ] else
            TextField(controller: _phone, keyboardType: TextInputType.phone, decoration: const InputDecoration(labelText: S.phone)),
          TextField(controller: _name, decoration: const InputDecoration(labelText: S.fullName)),
          TextField(controller: _relation, decoration: const InputDecoration(labelText: S.relation)),
          if (_error != null) Padding(padding: const EdgeInsets.only(top: 8), child: Text(_error!, style: const TextStyle(color: TourVColors.danger))),
          const SizedBox(height: 12),
          FilledButton(
            onPressed: _busy || (!_byPhone && _picked == null) ? null : _save,
            child: const Text(S.save),
          ),
        ]),
      );
}
