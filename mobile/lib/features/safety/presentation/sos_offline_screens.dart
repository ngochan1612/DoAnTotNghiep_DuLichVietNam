import 'dart:async';
import 'dart:math' as math;

import 'package:flutter/services.dart' show Clipboard, ClipboardData;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api/api_exception.dart';
import '../../../core/l10n/safety_guides_vi.dart';
import '../../../core/l10n/strings_vi.dart';
import '../../../core/storage/local_store.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/utils/geo.dart';
import '../../auth/presentation/providers/auth_controller.dart';
import '../../places/data/places_repository.dart';
import '../data/safety_repository.dart';
import '../domain/sos_offline.dart';
import 'safety_providers.dart';
import 'sos_controller.dart';

/// Tab An toàn đang hiển thị và app ở tiền cảnh hay không (tạm dừng nhịp ping 20 giây khi rời tab hoặc ẩn app).
final safetyTabActiveProvider = NotifierProvider<SafetyTabActiveNotifier, bool>(SafetyTabActiveNotifier.new);

class SafetyTabActiveNotifier extends Notifier<bool> {
  @override
  bool build() => true;

  void setActive(bool active) {
    if (state != active) state = active;
  }
}

/// SOS Online/Offline (chốt 05/12/2026): có kết nối tới máy chủ hay không. null = đang kiểm tra.
/// Kiểm tra khi mở màn hình An toàn rồi 20 giây một lần trong lúc tab An toàn còn mở.
final sosConnectionProvider = NotifierProvider.autoDispose<SosConnection, bool?>(SosConnection.new);

class SosConnection extends Notifier<bool?> {
  Timer? _timer;
  bool? _last;

  @override
  bool? build() {
    ref.onDispose(() {
      _timer?.cancel();
      _timer = null;
    });
    final active = ref.watch(safetyTabActiveProvider);
    if (active) {
      _timer = Timer.periodic(const Duration(seconds: 20), (_) => check());
      Future.microtask(check);
    }
    return _last;
  }

  Future<void> check() async {
    final ok = await ref.read(safetyRepositoryProvider).ping();
    _last = ok;
    if (ref.mounted) state = ok;
  }
}

/// Thẻ chế độ SOS: Online (đủ chức năng) hoặc Offline (công cụ dùng được khi mất mạng).
/// Gọn: một dòng tóm tắt + nút công cụ; danh sách chức năng mở bằng "Chế độ này làm được gì?" (mất mạng thì mở sẵn).
class SosModeCard extends StatefulWidget {
  const SosModeCard({super.key, required this.online, this.savedPoints = 0, this.onRecheck, this.onTools, this.onGuides});

  /// null = đang kiểm tra.
  final bool? online;
  final int savedPoints;
  final VoidCallback? onRecheck;
  final VoidCallback? onTools;
  final VoidCallback? onGuides;

  @override
  State<SosModeCard> createState() => _SosModeCardState();
}

class _SosModeCardState extends State<SosModeCard> {
  late bool _expanded = widget.online == false;

  @override
  void didUpdateWidget(SosModeCard old) {
    super.didUpdateWidget(old);
    // Vừa mất mạng: mở sẵn danh sách những gì vẫn dùng được.
    if (widget.online == false && old.online != false) _expanded = true;
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final online = widget.online;
    final isOffline = online == false;
    final color = online == null ? theme.colorScheme.outline : (isOffline ? Colors.orange.shade800 : TourVColors.darkAccent);
    final items = isOffline ? S.sosOfflineItems : S.sosOnlineItems;
    return Card(
      key: Key(isOffline ? 'sos_mode_offline' : (online == null ? 'sos_mode_checking' : 'sos_mode_online')),
      // Nền đặc (pha màu chế độ lên nền thẻ), không đổ bóng: tránh nhìn như thẻ bị vô hiệu.
      elevation: 0,
      color: Color.alphaBlend(color.withValues(alpha: 0.07), theme.colorScheme.surface),
      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(16), side: BorderSide(color: color.withValues(alpha: 0.5))),
      child: Padding(
        padding: const EdgeInsets.fromLTRB(14, 8, 6, 8),
        child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Row(children: [
            Icon(isOffline ? Icons.wifi_off : Icons.wifi, color: color, size: 22),
            const SizedBox(width: 8),
            Expanded(
              child: Text(online == null ? S.sosChecking : (isOffline ? S.sosOffline : S.sosOnline),
                  style: theme.textTheme.titleMedium?.copyWith(color: color, fontWeight: FontWeight.w700)),
            ),
            if (widget.onRecheck != null)
              TextButton(
                onPressed: widget.onRecheck,
                style: TextButton.styleFrom(visualDensity: VisualDensity.compact),
                child: const Text(S.sosCheckAgain),
              ),
          ]),
          if (online != null)
            Padding(
              padding: const EdgeInsets.only(right: 8),
              child: Text(isOffline ? S.sosOfflineShort : S.sosOnlineShort, style: theme.textTheme.bodyMedium),
            ),
          if (widget.savedPoints > 0) ...[
            const SizedBox(height: 4),
            Text(S.sosSavedPoints(widget.savedPoints), key: const Key('sos_saved_points'),
                style: theme.textTheme.bodySmall?.copyWith(fontWeight: FontWeight.w600)),
          ],
          if (_expanded) ...[
            const SizedBox(height: 6),
            for (final item in items)
              Padding(
                padding: const EdgeInsets.symmetric(vertical: 1),
                child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text('•  ', style: TextStyle(color: color)),
                  Expanded(child: Text(item, style: theme.textTheme.bodyMedium)),
                ]),
              ),
            if (isOffline) ...[
              const SizedBox(height: 4),
              Text(S.sosOfflineHow, style: theme.textTheme.bodySmall),
            ],
          ],
          if (online != null)
            TextButton.icon(
              key: const Key('sos_mode_more'),
              onPressed: () => setState(() => _expanded = !_expanded),
              style: TextButton.styleFrom(visualDensity: VisualDensity.compact, padding: EdgeInsets.zero, foregroundColor: color),
              icon: Icon(_expanded ? Icons.expand_less : Icons.expand_more, size: 18),
              label: Text(_expanded ? S.sosModeLess : S.sosModeMore),
            ),
          Wrap(spacing: 8, runSpacing: 4, children: [
            if (widget.onTools != null)
              OutlinedButton.icon(
                onPressed: widget.onTools,
                style: OutlinedButton.styleFrom(visualDensity: VisualDensity.compact),
                icon: const Icon(Icons.my_location, size: 18),
                label: const Text(S.sosTools),
              ),
            if (widget.onGuides != null)
              OutlinedButton.icon(
                onPressed: widget.onGuides,
                style: OutlinedButton.styleFrom(visualDensity: VisualDensity.compact),
                icon: const Icon(Icons.menu_book_outlined, size: 18),
                label: const Text(S.sosGuides),
              ),
          ]),
        ]),
      ),
    );
  }
}

/// Thẻ chế độ trên tab An toàn, nối với kết nối và SOS hiện tại.
class SosModeSection extends ConsumerWidget {
  const SosModeSection({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final online = ref.watch(sosConnectionProvider);
    final saved = ref.watch(sosControllerProvider.select((s) => s.savedPoints));
    return SosModeCard(
      online: online,
      savedPoints: saved,
      onRecheck: () => ref.read(sosConnectionProvider.notifier).check(),
      onTools: () => context.push('/safety/tools'),
      onGuides: () => context.push('/safety/guides'),
    );
  }
}

String _hhmm(DateTime utc) {
  final l = utc.toLocal();
  return '${l.hour.toString().padLeft(2, '0')}:${l.minute.toString().padLeft(2, '0')} ${l.day}/${l.month}';
}

IconData facilityIcon(String category) {
  final c = category.toLowerCase();
  if (c.contains('công an')) return Icons.local_police_outlined;
  if (c.contains('xăng')) return Icons.local_gas_station_outlined;
  return Icons.local_hospital_outlined;
}

/// "Vị trí & hỗ trợ quanh tôi": tọa độ để đọc cho tổng đài, sơ đồ quanh bạn và cơ sở hỗ trợ gần nhất.
/// Mất mạng vẫn dùng được: GPS, tọa độ lưu trên máy, cơ sở hỗ trợ đã tải sẵn theo tỉnh.
class SosToolsScreen extends ConsumerStatefulWidget {
  const SosToolsScreen({super.key});
  @override
  ConsumerState<SosToolsScreen> createState() => _SosToolsScreenState();
}

class _SosToolsScreenState extends ConsumerState<SosToolsScreen> {
  SavedPoint? _fix;
  List<NearFacility> _near = const [];
  bool _fromPack = false;
  bool _locating = false;

  SafetyRepository get _repo => ref.read(safetyRepositoryProvider);

  @override
  void initState() {
    super.initState();
    final saved = LocalStore.box(LocalStore.safety).get('lastFix') as Map?;
    _fix = saved == null ? null : SavedPoint.fromJson(Map<String, dynamic>.from(saved));
    if (_fix != null) _offlineNearest();
  }

  void _offlineNearest() {
    final f = _fix;
    if (f == null) return;
    setState(() {
      _near = nearestFacilities(_repo.cachedFacilityPacks(), f.lat, f.lng);
      _fromPack = true;
    });
  }

  /// Vị trí chỉ lấy khi người dùng bấm; chỉ lưu trên máy.
  Future<void> _getGps() async {
    setState(() => _locating = true);
    final fix = await sosFix();
    if (!mounted) return;
    if (fix == null) {
      setState(() => _locating = false);
      ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text(S.locationDenied)));
      return;
    }
    final point = SavedPoint(lat: fix.lat, lng: fix.lng, recordedAt: fix.recordedAt, isLastKnown: fix.isLastKnown);
    await LocalStore.box(LocalStore.safety).put('lastFix', point.toJson());
    setState(() => _fix = point);
    _offlineNearest();
    try {
      // Có mạng: 5 nơi gần nhất từ máy chủ, và tải sẵn cơ sở hỗ trợ của tỉnh đang đứng cho lần mất mạng sau.
      final online = await _repo.facilities(point.lat, point.lng);
      if (!mounted) return;
      setState(() {
        _near = [
          for (final f in online)
            (facility: f, km: f.distanceKm, bearing: bearingDeg(point.lat, point.lng, f.latitude, f.longitude)),
        ];
        _fromPack = false;
      });
      final province = await ref.read(placesRepositoryProvider).locateProvince(point.lat, point.lng);
      if (province != null) unawaited(_repo.syncFacilityPack(province.id));
    } on ApiException {
      // mất mạng: giữ kết quả từ dữ liệu đã tải
    } finally {
      if (mounted) setState(() => _locating = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final fix = _fix;
    final sos = ref.watch(sosControllerProvider);
    final name = ref.watch(authControllerProvider).value?.user?.fullName ?? '';
    return Scaffold(
      appBar: AppBar(title: const Text(S.sosTools)),
      body: ListView(padding: const EdgeInsets.all(16), children: [
        Card(
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Text(S.myLocation, style: theme.textTheme.titleMedium),
              const SizedBox(height: 8),
              if (fix == null)
                const Text(S.noGpsYet)
              else ...[
                SelectableText(coordinatesText(fix.lat, fix.lng),
                    key: const Key('my_coordinates'), style: theme.textTheme.headlineSmall?.copyWith(fontWeight: FontWeight.w700)),
                Text(S.readToOperator(fix.lat.toStringAsFixed(6), fix.lng.toStringAsFixed(6))),
                Text('${S.gpsMeasuredAt(_hhmm(fix.recordedAt))}${fix.isLastKnown ? ' (${S.gpsLastKnown})' : ''} · ${S.gpsOnPhoneOnly}',
                    style: theme.textTheme.bodySmall),
              ],
              const SizedBox(height: 8),
              Wrap(spacing: 8, runSpacing: 4, children: [
                FilledButton.icon(
                  key: const Key('get_gps'),
                  onPressed: _locating ? null : _getGps,
                  icon: _locating
                      ? const SizedBox(width: 16, height: 16, child: CircularProgressIndicator(strokeWidth: 2))
                      : const Icon(Icons.gps_fixed, size: 18),
                  label: const Text(S.getGps),
                ),
                if (fix != null) ...[
                  OutlinedButton.icon(
                    onPressed: () async {
                      await Clipboard.setData(ClipboardData(text: coordinatesText(fix.lat, fix.lng)));
                      if (context.mounted) {
                        ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text(S.coordinatesCopied)));
                      }
                    },
                    icon: const Icon(Icons.copy, size: 18),
                    label: const Text(S.copyCoordinates),
                  ),
                  OutlinedButton.icon(
                    onPressed: () => openMapAt(fix.lat, fix.lng),
                    icon: const Icon(Icons.map_outlined, size: 18),
                    label: const Text(S.openGoogleMaps),
                  ),
                ],
                if (sos.pendingOffline)
                  FilledButton.icon(
                    style: FilledButton.styleFrom(backgroundColor: TourVColors.danger),
                    onPressed: () => ref.read(sosControllerProvider.notifier).smsLatest(name),
                    icon: const Icon(Icons.sms_outlined, size: 18),
                    label: const Text(S.smsLatest),
                  ),
              ]),
              const SizedBox(height: 4),
              Text(S.openGoogleMapsHint, style: theme.textTheme.bodySmall),
            ]),
          ),
        ),
        if (fix != null) ...[
          const SizedBox(height: 12),
          Text(S.sketchMap, style: theme.textTheme.titleMedium),
          const SizedBox(height: 8),
          SosSketchMap(lat: fix.lat, lng: fix.lng, items: _near),
          Padding(padding: const EdgeInsets.only(top: 4), child: Text(S.sketchNote, style: theme.textTheme.bodySmall)),
          const SizedBox(height: 12),
          Text(_fromPack ? S.facilitiesFromPack : S.nearestFacilities, style: theme.textTheme.titleMedium),
          if (_near.isEmpty)
            Padding(
              padding: const EdgeInsets.symmetric(vertical: 8),
              child: Text(_repo.cachedFacilityPacks().isEmpty ? S.noFacilityPack : S.noFacilityNear),
            ),
          for (final (i, n) in _near.indexed) FacilityTile(index: i + 1, near: n),
        ],
        const SizedBox(height: 12),
        OutlinedButton.icon(
          onPressed: () => context.push('/safety/guides'),
          icon: const Icon(Icons.menu_book_outlined),
          label: const Text(S.sosGuides),
        ),
      ]),
    );
  }
}

/// Một cơ sở hỗ trợ: số thứ tự (khớp sơ đồ), khoảng cách, hướng, nút gọi (trình quay số, không tự gọi) và mở bản đồ.
class FacilityTile extends StatelessWidget {
  const FacilityTile({super.key, required this.index, required this.near});
  final int index;
  final NearFacility near;

  @override
  Widget build(BuildContext context) {
    final f = near.facility;
    return ListTile(
      key: Key('facility_$index'),
      contentPadding: EdgeInsets.zero,
      leading: CircleAvatar(
        backgroundColor: TourVColors.field,
        child: Text('$index', style: const TextStyle(fontWeight: FontWeight.w700, color: TourVColors.primary)),
      ),
      title: Row(children: [
        Icon(facilityIcon(f.category), size: 18, color: TourVColors.primary),
        const SizedBox(width: 4),
        Expanded(child: Text(f.name)),
      ]),
      subtitle: Text([f.category, S.facilityDirection(S.distance(near.km), compassVi(near.bearing)), ?f.address].join(' · ')),
      trailing: f.phone == null ? null : IconButton(icon: const Icon(Icons.phone), onPressed: () => dial(f.phone!)),
      onTap: () => openMapAt(f.latitude, f.longitude),
    );
  }
}

/// Sơ đồ không cần mạng: bạn ở giữa, phía trên là hướng Bắc, các vòng khoảng cách và cơ sở hỗ trợ đánh số.
class SosSketchMap extends StatelessWidget {
  const SosSketchMap({super.key, required this.lat, required this.lng, required this.items});
  final double lat;
  final double lng;
  final List<NearFacility> items;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final farthest = items.fold<double>(0, (m, n) => math.max(m, n.km));
    final radiusKm = sketchRadiusKm(farthest);
    return AspectRatio(
      aspectRatio: 1,
      child: LayoutBuilder(builder: (context, c) {
        final size = c.maxWidth;
        final center = size / 2;
        final radiusPx = center - 22;
        const dot = 26.0;
        return Container(
          decoration: BoxDecoration(color: TourVColors.field, borderRadius: BorderRadius.circular(16)),
          child: Stack(children: [
            Positioned.fill(child: CustomPaint(painter: _RingsPainter(color: theme.colorScheme.outline))),
            for (final (i, label) in [radiusKm / 2, radiusKm].indexed)
              Positioned(
                left: center + 4,
                top: center - radiusPx * (i == 0 ? 0.5 : 1) + 2,
                child: Text(S.distance(label), style: theme.textTheme.labelSmall),
              ),
            Positioned(
              left: center - 8,
              top: 2,
              child: Text(S.sketchNorth, style: theme.textTheme.titleSmall?.copyWith(fontWeight: FontWeight.w800)),
            ),
            for (final (i, n) in items.indexed)
              () {
                final o = sketchOffsetKm(lat, lng, n.facility.latitude, n.facility.longitude);
                var dx = o.eastKm / radiusKm * radiusPx;
                var dy = -o.northKm / radiusKm * radiusPx;
                final len = math.sqrt(dx * dx + dy * dy);
                if (len > radiusPx) {
                  dx = dx / len * radiusPx;
                  dy = dy / len * radiusPx;
                }
                return Positioned(
                  key: Key('sketch_marker_${i + 1}'),
                  left: center + dx - dot / 2,
                  top: center + dy - dot / 2,
                  child: Tooltip(
                    message: n.facility.name,
                    child: CircleAvatar(
                      radius: dot / 2,
                      backgroundColor: TourVColors.danger,
                      child: Text('${i + 1}', style: const TextStyle(color: Colors.white, fontSize: 12, fontWeight: FontWeight.w700)),
                    ),
                  ),
                );
              }(),
            Positioned(
              key: const Key('sketch_me'),
              left: center - 9,
              top: center - 9,
              child: Tooltip(
                message: S.sketchMe,
                child: Container(
                  width: 18,
                  height: 18,
                  decoration: BoxDecoration(
                      color: TourVColors.primary, shape: BoxShape.circle, border: Border.all(color: Colors.white, width: 3)),
                ),
              ),
            ),
          ]),
        );
      }),
    );
  }
}

class _RingsPainter extends CustomPainter {
  _RingsPainter({required this.color});
  final Color color;

  @override
  void paint(Canvas canvas, Size size) {
    final center = Offset(size.width / 2, size.height / 2);
    final r = size.width / 2 - 22;
    final ring = Paint()
      ..color = color.withValues(alpha: 0.5)
      ..style = PaintingStyle.stroke
      ..strokeWidth = 1;
    canvas.drawCircle(center, r, ring);
    canvas.drawCircle(center, r / 2, ring);
    final axis = Paint()
      ..color = color.withValues(alpha: 0.25)
      ..strokeWidth = 1;
    canvas.drawLine(Offset(center.dx, center.dy - r), Offset(center.dx, center.dy + r), axis);
    canvas.drawLine(Offset(center.dx - r, center.dy), Offset(center.dx + r, center.dy), axis);
  }

  @override
  bool shouldRepaint(_RingsPainter old) => old.color != color;
}

/// Hướng dẫn xử lý tình huống (đóng gói trong app, xem được khi mất mạng).
class SafetyGuidesScreen extends ConsumerWidget {
  const SafetyGuidesScreen({super.key});

  static const _icons = {
    'call': Icons.phone_in_talk_outlined,
    'location': Icons.my_location,
    'lost': Icons.explore_outlined,
    'hiking': Icons.terrain_outlined,
    'vehicle': Icons.two_wheeler,
    'first_aid': Icons.medical_services_outlined,
    'belongings': Icons.account_balance_wallet_outlined,
    'battery': Icons.battery_alert_outlined,
  };

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final theme = Theme.of(context);
    // Số gọi được lấy từ danh bạ khẩn cấp đã đồng bộ (bản lưu trên máy khi mất mạng), không gọi số không có trong danh bạ.
    final directory = {for (final h in ref.watch(provinceHotlinesProvider(null)).value ?? const <Hotline>[]) h.number};
    return Scaffold(
      appBar: AppBar(title: const Text(S.sosGuides)),
      body: ListView(padding: const EdgeInsets.all(16), children: [
        Text(S.guidesDisclaimer, style: theme.textTheme.bodySmall),
        const SizedBox(height: 8),
        for (final g in safetyGuides)
          Card(
            child: ExpansionTile(
              key: Key('guide_${g.key}'),
              leading: Icon(_icons[g.key] ?? Icons.info_outline, color: TourVColors.primary),
              title: Text(g.title, style: const TextStyle(fontWeight: FontWeight.w600)),
              childrenPadding: const EdgeInsets.fromLTRB(16, 0, 16, 12),
              expandedCrossAxisAlignment: CrossAxisAlignment.start,
              children: [
                if (g.calmNote != null)
                  Container(
                    width: double.infinity,
                    margin: const EdgeInsets.only(bottom: 8),
                    padding: const EdgeInsets.all(10),
                    decoration: BoxDecoration(
                      color: TourVColors.field,
                      borderRadius: BorderRadius.circular(10),
                    ),
                    child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
                      const Icon(Icons.favorite_outline, size: 18, color: TourVColors.primary),
                      const SizedBox(width: 8),
                      Expanded(child: Text(g.calmNote!, style: const TextStyle(fontWeight: FontWeight.w500))),
                    ]),
                  ),
                for (final (i, step) in g.steps.indexed)
                  Padding(
                    padding: const EdgeInsets.symmetric(vertical: 3),
                    child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
                      Text('${i + 1}. ', style: const TextStyle(fontWeight: FontWeight.w700)),
                      Expanded(child: Text(step)),
                    ]),
                  ),
                if (g.appTip != null)
                  Container(
                    width: double.infinity,
                    margin: const EdgeInsets.only(top: 8),
                    padding: const EdgeInsets.all(10),
                    decoration: BoxDecoration(
                      color: Color.alphaBlend(TourVColors.primary.withValues(alpha: 0.08), theme.colorScheme.surface),
                      borderRadius: BorderRadius.circular(10),
                    ),
                    child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
                      const Icon(Icons.tips_and_updates_outlined, size: 18, color: TourVColors.primary),
                      const SizedBox(width: 8),
                      Expanded(child: Text(g.appTip!, style: theme.textTheme.bodySmall?.copyWith(fontWeight: FontWeight.w600))),
                    ]),
                  ),
                const SizedBox(height: 8),
                Wrap(spacing: 8, runSpacing: 4, children: [
                  OutlinedButton.icon(
                    onPressed: () => context.push('/safety/tools'),
                    style: OutlinedButton.styleFrom(visualDensity: VisualDensity.compact),
                    icon: const Icon(Icons.my_location, size: 16),
                    label: const Text(S.sosTools),
                  ),
                  if (g.emergencyNumber case final number? when directory.contains(number))
                    FilledButton.icon(
                      key: Key('guide_call_${g.key}'),
                      onPressed: () => dial(number),
                      style: FilledButton.styleFrom(
                        backgroundColor: TourVColors.danger,
                        visualDensity: VisualDensity.compact,
                      ),
                      icon: const Icon(Icons.phone, size: 16),
                      label: Text(S.callHotline(number)),
                    ),
                ]),
              ],
            ),
          ),
      ]),
    );
  }
}
