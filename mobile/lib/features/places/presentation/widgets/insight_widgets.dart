import 'dart:async';

import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:geolocator/geolocator.dart';
import 'package:go_router/go_router.dart';
import 'package:image_picker/image_picker.dart';
import 'package:material_ui/material_ui.dart';

import '../../../../core/api/api_exception.dart';
import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/location/location_service.dart';
import '../../../../core/media/media_url.dart';
import '../../../../core/ocr/receipt_ocr.dart';
import '../../../../core/router/app_router.dart';
import '../../../../core/theme/app_theme.dart';
import '../../../../core/utils/format.dart';
import '../../../auth/presentation/widgets/require_login.dart';
import '../../../safety/data/safety_repository.dart';
import '../../../safety/presentation/safety_providers.dart';
import '../../../social/data/social_repository.dart';
import '../../data/places_repository.dart';
import '../../domain/insight_models.dart';
import '../../domain/place_models.dart';
import '../providers/places_providers.dart';
import '../../../../core/widgets/state_views.dart';

// ---------------------------------------------------------------- TI: thời điểm lý tưởng

/// TI ở trang chi tiết: ẩn khi lỗi mạng, hiện "Chưa đủ dữ liệu" khi dưới 20 check-in.
class IdealTimeSection extends ConsumerWidget {
  const IdealTimeSection({super.key, required this.placeId});
  final String placeId;

  @override
  Widget build(BuildContext context, WidgetRef ref) => ref.watch(placeIdealTimeProvider(placeId)).maybeWhen(
        data: (t) => IdealTimeView(data: t),
        orElse: () => const SizedBox.shrink(),
      );
}

class IdealTimeView extends StatelessWidget {
  const IdealTimeView({super.key, required this.data});
  final IdealTime data;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final t = data;
    final grey = theme.textTheme.labelSmall?.copyWith(color: Colors.grey.shade700);
    return Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
      Text(S.idealTime, style: theme.textTheme.titleMedium),
      const SizedBox(height: 8),
      if (!t.enoughData)
        _NoteBox(icon: Icons.insights_outlined, title: S.notEnoughData, body: S.idealTimeNeed(t.totalCheckIns, t.minCheckIns))
      else ...[
        if (t.bestMonths.isNotEmpty)
          _Line(icon: Icons.calendar_month_outlined, text: S.idealBestMonths(t.bestMonths.map(S.monthName).join(', '))),
        if (t.busiestDayOfWeek != null && t.busiestSlot != null && t.busiestSlot! < t.slotNames.length)
          _Line(
            icon: Icons.groups_outlined,
            text: S.idealBusiest(S.weekdays[t.busiestDayOfWeek! - 1], t.slotNames[t.busiestSlot!].toLowerCase()),
          ),
        if (t.quietestDayOfWeek != null)
          _Line(icon: Icons.self_improvement_outlined, text: S.idealQuietest(S.weekdays[t.quietestDayOfWeek! - 1])),
        const SizedBox(height: 12),
        Text(S.idealByMonth, style: theme.textTheme.labelLarge),
        const SizedBox(height: 6),
        _MonthBars(data: t),
        Text(S.idealLegend, style: grey),
        const SizedBox(height: 12),
        Text(S.idealByWeekday, style: theme.textTheme.labelLarge),
        const SizedBox(height: 6),
        _Heatmap(data: t),
        const SizedBox(height: 4),
        Text(S.idealBasedOn(t.totalCheckIns), style: grey),
      ],
    ]);
  }
}

class _Line extends StatelessWidget {
  const _Line({required this.icon, required this.text});
  final IconData icon;
  final String text;

  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.only(bottom: 4),
        child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Icon(icon, size: 18, color: TourVColors.primary),
          const SizedBox(width: 8),
          Expanded(child: Text(text)),
        ]),
      );
}

class _NoteBox extends StatelessWidget {
  const _NoteBox({required this.icon, required this.title, required this.body});
  final IconData icon;
  final String title;
  final String body;

  @override
  Widget build(BuildContext context) => Container(
        width: double.infinity,
        padding: const EdgeInsets.all(12),
        decoration: BoxDecoration(color: TourVColors.field, borderRadius: BorderRadius.circular(12)),
        child: Row(children: [
          Icon(icon, color: Colors.grey.shade600),
          const SizedBox(width: 12),
          Expanded(
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Text(title, style: const TextStyle(fontWeight: FontWeight.w600)),
              Text(body, style: Theme.of(context).textTheme.bodySmall),
            ]),
          ),
        ]),
      );
}

class _MonthBars extends StatelessWidget {
  const _MonthBars({required this.data});
  final IdealTime data;
  static const _maxHeight = 72.0;

  @override
  Widget build(BuildContext context) {
    final max = data.byMonth.fold<int>(0, (m, s) => s.checkIns > m ? s.checkIns : m);
    final style = Theme.of(context).textTheme.labelSmall;
    return Row(crossAxisAlignment: CrossAxisAlignment.end, children: [
      for (final m in data.byMonth)
        Expanded(
          child: Column(mainAxisSize: MainAxisSize.min, children: [
            Text(m.checkIns > 0 ? '${m.checkIns}' : '', style: style),
            Container(
              height: max == 0 || m.checkIns == 0 ? 2 : (_maxHeight * m.checkIns / max).clamp(4.0, _maxHeight).toDouble(),
              margin: const EdgeInsets.symmetric(horizontal: 2),
              decoration: BoxDecoration(
                color: m.checkIns == 0
                    ? Colors.grey.shade300
                    : data.bestMonths.contains(m.month)
                        ? TourVColors.primary
                        : TourVColors.mint.withValues(alpha: 0.5),
                borderRadius: const BorderRadius.vertical(top: Radius.circular(4)),
              ),
            ),
            const SizedBox(height: 2),
            Text(S.monthShort(m.month), style: style),
            Text(m.averageRating == null ? '' : m.averageRating!.toStringAsFixed(1),
                style: style?.copyWith(color: Colors.orange.shade800, fontSize: 10)),
          ]),
        ),
    ]);
  }
}

class _Heatmap extends StatelessWidget {
  const _Heatmap({required this.data});
  final IdealTime data;

  @override
  Widget build(BuildContext context) {
    final max = data.byWeekday.expand((w) => w.counts).fold<int>(0, (m, c) => c > m ? c : m);
    final style = Theme.of(context).textTheme.labelSmall;
    return Column(children: [
      Row(children: [
        const SizedBox(width: 32),
        for (final s in data.slotNames) Expanded(child: Center(child: Text(s, style: style))),
      ]),
      for (final w in data.byWeekday)
        Padding(
          padding: const EdgeInsets.only(top: 3),
          child: Row(children: [
            SizedBox(width: 32, child: Text(S.weekdaysShort[(w.dayOfWeek - 1).clamp(0, 6)], style: style)),
            for (final c in w.counts)
              Expanded(
                child: Container(
                  height: 24,
                  margin: const EdgeInsets.symmetric(horizontal: 2),
                  alignment: Alignment.center,
                  decoration: BoxDecoration(
                    color: c == 0 || max == 0 ? TourVColors.field : TourVColors.primary.withValues(alpha: 0.15 + 0.85 * c / max),
                    borderRadius: BorderRadius.circular(4),
                  ),
                  child: c == 0
                      ? null
                      : Text('$c', style: style?.copyWith(color: c / max > 0.5 ? Colors.white : TourVColors.darkAccent)),
                ),
              ),
          ]),
        ),
    ]);
  }
}

// ---------------------------------------------------------------- PR: bảng giá cộng đồng

IconData priceTypeIcon(String type) => switch (type) {
      'ticket' => Icons.confirmation_number_outlined,
      'food' => Icons.restaurant_outlined,
      'drink' => Icons.local_cafe_outlined,
      'parking' => Icons.local_parking_outlined,
      'room' => Icons.hotel_outlined,
      'transport' => Icons.directions_bus_outlined,
      'rental' => Icons.pedal_bike_outlined,
      _ => Icons.sell_outlined,
    };

/// PR ở trang chi tiết: thống kê theo loại và nút "Báo giá".
class PriceBoardSection extends ConsumerWidget {
  const PriceBoardSection({super.key, required this.place});
  final PlaceDetail place;

  Future<void> _report(BuildContext context, WidgetRef ref) async {
    if (!await ensureSignedIn(context, ref) || !context.mounted) return;
    final result = await showModalBottomSheet<PriceReportResult>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => PriceReportSheet(place: place),
    );
    if (result == null || !context.mounted) return;
    ref.invalidate(placePricesProvider(place.id));
    ScaffoldMessenger.of(context)
      ..hideCurrentSnackBar()
      ..showSnackBar(SnackBar(content: Text(result.pendingModeration ? S.pricePending : S.priceSubmitted)));
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final theme = Theme.of(context);
    final board = ref.watch(placePricesProvider(place.id));
    return Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
      Row(children: [
        Expanded(child: Text(S.priceBoard, style: theme.textTheme.titleMedium)),
        TextButton.icon(
          key: const Key('report_price'),
          onPressed: () => _report(context, ref),
          icon: const Icon(Icons.add_card_outlined),
          label: const Text(S.reportPrice),
        ),
      ]),
      board.when(
        loading: () => const LinearProgressIndicator(),
        error: (e, _) => ErrorState(error: e, onRetry: () => ref.invalidate(placePricesProvider(place.id)), compact: true),
        data: (b) => PriceBoardView(board: b),
      ),
      Align(
        alignment: Alignment.centerLeft,
        child: TextButton.icon(
          key: const Key('price_hotspots'),
          style: TextButton.styleFrom(padding: EdgeInsets.zero),
          onPressed: () => context.push(place.provinceId == null ? '/prices/hotspots' : '/prices/hotspots?provinceId=${place.provinceId}'),
          icon: const Icon(Icons.local_fire_department_outlined, size: 18),
          label: const Text(S.priceHotspots),
        ),
      ),
    ]);
  }
}

class PriceBoardView extends StatelessWidget {
  const PriceBoardView({super.key, required this.board});
  final PriceBoard board;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
      Text(S.priceBoardIntro(board.windowMonths), style: theme.textTheme.labelSmall?.copyWith(color: Colors.grey.shade700)),
      const SizedBox(height: 8),
      if (board.stats.isEmpty) Text(S.noPrices, style: theme.textTheme.bodyMedium?.copyWith(color: Colors.grey.shade700)),
      if (board.catalogPrice case final p?)
        ListTile(contentPadding: EdgeInsets.zero,
          title: Text("Giá tham khảo: ${formatVnd(p['min'])} – ${formatVnd(p['max'])}/${p['unit']}"),
          subtitle: Text("${p['source'] ?? ''} ${p['verifiedAt'] ?? ''}")),
      for (final s in board.stats) PriceStatTile(stat: s, minReports: board.minReports, estimate: board.estimateFor(s.itemType)),
      // Loại chưa có báo giá nào ở đây nhưng các nơi cùng loại gần đó đã có: chỉ hiện ước tính khu vực.
      for (final e in board.estimates)
        if (!board.stats.any((s) => s.itemType == e.itemType))
          PriceStatTile(stat: PriceStat(itemType: e.itemType, count: 0, enoughData: false), minReports: board.minReports, estimate: e),
      if (board.recent.isNotEmpty)
        Theme(
          data: theme.copyWith(dividerColor: Colors.transparent),
          child: ExpansionTile(
            tilePadding: EdgeInsets.zero,
            childrenPadding: EdgeInsets.zero,
            title: Text(S.recentPrices(board.recent.length), style: theme.textTheme.labelLarge),
            children: [for (final r in board.recent) _RecentPriceTile(report: r)],
          ),
        ),
    ]);
  }
}

/// Một loại giá: trung vị + P10–P90 khi đủ ≥ 5 báo giá, nếu không thì "Mới có n/5 báo giá".
class PriceStatTile extends StatelessWidget {
  const PriceStatTile({super.key, required this.stat, required this.minReports, this.estimate});
  final PriceStat stat;
  final int minReports;
  /// Ước tính khu vực khi nơi này chưa đủ 5 báo giá (chốt 06/12/2026), luôn ghi rõ là ước tính.
  final PriceEstimate? estimate;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final ready = stat.enoughData && stat.median != null;
    return Container(
      width: double.infinity,
      margin: const EdgeInsets.only(bottom: 8),
      padding: const EdgeInsets.all(12),
      decoration: BoxDecoration(color: TourVColors.field, borderRadius: BorderRadius.circular(12)),
      child: Row(children: [
        Icon(priceTypeIcon(stat.itemType), color: TourVColors.darkAccent),
        const SizedBox(width: 12),
        Expanded(
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Text(S.priceItemType(stat.itemType), style: theme.textTheme.labelLarge),
            if (ready) ...[
              Text('${S.priceMedian} ${formatVnd(stat.median!)}',
                  style: theme.textTheme.titleMedium?.copyWith(fontWeight: FontWeight.w700, color: TourVColors.darkAccent)),
              Text(S.priceRange(formatVnd(stat.p10 ?? stat.median!), formatVnd(stat.p90 ?? stat.median!)),
                  style: theme.textTheme.bodySmall),
            ] else ...[
              if (stat.count > 0 || estimate == null)
                Text(S.priceNeedMore(stat.count, minReports), style: theme.textTheme.bodySmall?.copyWith(color: Colors.grey.shade700)),
              if (estimate case final e?) ...[
                const SizedBox(height: 4),
                Text('${S.priceEstimateLabel}: ${formatVnd(e.median)}',
                    key: Key('price_estimate_${stat.itemType}'),
                    style: theme.textTheme.titleSmall?.copyWith(fontWeight: FontWeight.w600, fontStyle: FontStyle.italic)),
                Text(S.priceRange(formatVnd(e.p10), formatVnd(e.p90)), style: theme.textTheme.bodySmall),
                Text('${S.priceEstimateScope(e.nearby, e.radiusKm)} · ${S.priceEstimateBasis(e.count, e.placeCount)}',
                    style: theme.textTheme.labelSmall?.copyWith(color: Colors.grey.shade700)),
              ],
            ],
          ]),
        ),
        if (ready) Text(S.priceReports(stat.count), style: theme.textTheme.labelSmall),
      ]),
    );
  }
}

class _RecentPriceTile extends StatelessWidget {
  const _RecentPriceTile({required this.report});
  final PriceReportItem report;

  @override
  Widget build(BuildContext context) => ListTile(
        dense: true,
        contentPadding: EdgeInsets.zero,
        leading: Icon(priceTypeIcon(report.itemType), size: 20),
        title: Text(report.itemName),
        subtitle: Text([
          formatDay(report.paidAt),
          report.simulated ? 'Giá mô phỏng' : 'Cộng đồng đóng góp',
          if (report.status == 'approved') 'Đã duyệt',
          if (report.verifiedByLocation) S.priceByGps,
          if (report.hasReceipt) S.priceByReceipt,
        ].join(' · ')),
        trailing: Text(formatVnd(report.price), style: const TextStyle(fontWeight: FontWeight.w600)),
      );
}

/// "Giá cao bất thường" (> 1,5 × trung vị) + nút gọi đường dây nóng du lịch của tỉnh (số lấy từ bảng Hotlines).
class UnusualPriceWarning extends StatelessWidget {
  const UnusualPriceWarning({super.key, this.median, this.hotline});
  final double? median;
  final HotlineRef? hotline;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return Container(
      key: const Key('unusual_price'),
      width: double.infinity,
      padding: const EdgeInsets.all(12),
      decoration: BoxDecoration(
        color: TourVColors.danger.withValues(alpha: 0.07),
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: TourVColors.danger.withValues(alpha: 0.4)),
      ),
      child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
        Row(children: [
          const Icon(Icons.warning_amber_rounded, color: TourVColors.danger),
          const SizedBox(width: 6),
          Text(S.priceUnusual, style: theme.textTheme.titleSmall?.copyWith(color: TourVColors.danger, fontWeight: FontWeight.w700)),
        ]),
        const SizedBox(height: 4),
        Text(S.priceUnusualBody(median == null ? '?' : formatVnd(median!))),
        const SizedBox(height: 8),
        if (hotline != null) ...[
          Text(hotline!.name, style: theme.textTheme.labelMedium),
          const SizedBox(height: 4),
          FilledButton.icon(
            key: const Key('call_tourism_hotline'),
            style: FilledButton.styleFrom(backgroundColor: TourVColors.danger),
            onPressed: () => dial(hotline!.number),
            icon: const Icon(Icons.call),
            label: Text(S.callHotline(hotline!.number)),
          ),
        ] else ...[
          Text(S.priceNoHotline, style: theme.textTheme.bodySmall),
          TextButton.icon(
            onPressed: () {
              final router = GoRouter.of(context);
              Navigator.of(context).popUntil((r) => r is! PopupRoute);
              router.go(Routes.safety);
            },
            icon: const Icon(Icons.contact_phone_outlined),
            label: const Text(S.seeDirectory),
          ),
        ],
      ]),
    );
  }
}

/// Form báo giá. Bằng chứng: vị trí (chỉ lấy khi bấm, ≤ 300 m) hoặc ảnh hóa đơn.
/// Khi nhập giá > 1,5 × trung vị: cảnh báo ngay kèm số đường dây nóng du lịch của tỉnh.
class PriceReportSheet extends ConsumerStatefulWidget {
  const PriceReportSheet({super.key, required this.place});
  final PlaceDetail place;

  @override
  ConsumerState<PriceReportSheet> createState() => _PriceReportSheetState();
}

class _PriceReportSheetState extends ConsumerState<PriceReportSheet> {
  static const _maxDistance = 300.0;

  final _name = TextEditingController();
  final _price = TextEditingController();
  String _type = priceItemTypes.first;
  late DateTime _paidAt = _today;
  ({double lat, double lng})? _pos;
  double? _distance;
  String? _receiptUrl;
  /// Mã phiên chọn ảnh để tránh kết quả OCR ảnh cũ ghi đè ảnh mới hoặc lệch với ảnh đã tải lên.
  int _receiptSeq = 0;
  int _receiptUrlSeq = 0;
  int _ocrPriceSeq = 0;
  int _uploadFailedSeq = 0;
  /// Số OCR đọc được trên hóa đơn (gửi kèm để đo độ chính xác), null khi không đọc được.
  int? _ocrPrice;
  bool _ocrBusy = false;
  bool _ocrFailed = false;
  bool _ocrFilled = false;
  bool _locating = false;
  bool _uploading = false;
  bool _busy = false;
  PriceCheck? _check;
  Timer? _debounce;
  String? _error;

  static DateTime get _today {
    final n = DateTime.now();
    return DateTime(n.year, n.month, n.day);
  }

  int get _amount => int.tryParse(_price.text) ?? 0;
  bool get _gpsOk => _distance != null && _distance! <= _maxDistance;
  bool get _hasProof => _gpsOk || _receiptUrl != null;

  @override
  void dispose() {
    _debounce?.cancel();
    _name.dispose();
    _price.dispose();
    super.dispose();
  }

  void _scheduleCheck() {
    _debounce?.cancel();
    final amount = _amount;
    final type = _type;
    if (amount <= 0) {
      setState(() => _check = null);
      return;
    }
    _debounce = Timer(const Duration(milliseconds: 500), () async {
      try {
        final c = await ref.read(placesRepositoryProvider).checkPrice(widget.place.id, itemType: type, price: amount);
        if (mounted && amount == _amount && type == _type) setState(() => _check = c);
      } on ApiException {
        // Kiểm tra lỗi không chặn việc báo giá.
      }
    });
  }

  /// Vị trí chỉ được lấy khi người dùng bấm (Luật 91/2025/QH15).
  Future<void> _locate() async {
    setState(() {
      _locating = true;
      _error = null;
    });
    try {
      final pos = await ref.read(locationServiceProvider).current();
      final d = Geolocator.distanceBetween(pos.lat, pos.lng, widget.place.latitude, widget.place.longitude);
      if (mounted) {
        setState(() {
          _pos = pos;
          _distance = d;
        });
      }
    } on LocationException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _locating = false);
    }
  }

  /// Đọc tổng tiền trên ảnh ngay trên máy (ML Kit). Ô Giá còn trống (hoặc đang chứa giá tự điền cũ) thì điền sẵn.
  Future<void> _readReceipt(String path, int seq, {required bool canOverwritePrice}) async {
    setState(() {
      _ocrBusy = true;
      _ocrFailed = false;
      _ocrFilled = false;
      _ocrPrice = null;
      _ocrPriceSeq = 0;
    });
    final total = await ref.read(receiptOcrProvider).readTotal(path);
    if (!mounted || seq != _receiptSeq || _uploadFailedSeq == seq) return;
    setState(() {
      _ocrBusy = false;
      _ocrPrice = total;
      _ocrPriceSeq = total == null ? 0 : seq;
      _ocrFailed = total == null;
      if (total != null && (_amount <= 0 || canOverwritePrice)) {
        _price.text = '$total';
        _ocrFilled = true;
      }
    });
    if (_ocrFilled) _scheduleCheck();
  }

  void _useOcr() {
    setState(() {
      _price.text = '${_ocrPrice!}';
      _ocrFilled = true;
    });
    _scheduleCheck();
  }

  /// Ảnh hóa đơn: backend xóa EXIF (kể cả GPS) trước khi lưu.
  Future<void> _attach(ImageSource source) async {
    final file = await ImagePicker().pickImage(source: source, maxWidth: 2048, imageQuality: 90);
    if (file == null || !mounted) return;
    final seq = ++_receiptSeq;
    final canOverwritePrice = _amount <= 0 || _ocrFilled;
    setState(() {
      _uploading = true;
      _error = null;
    });
    unawaited(_readReceipt(file.path, seq, canOverwritePrice: canOverwritePrice));
    try {
      final img = await ref.read(socialRepositoryProvider).uploadImage(file.path, folder: 'receipts');
      if (mounted && seq == _receiptSeq) {
        setState(() {
          _receiptUrl = img.url;
          _receiptUrlSeq = seq;
        });
      }
    } on ApiException catch (e) {
      if (mounted && seq == _receiptSeq) {
        setState(() {
          _uploadFailedSeq = seq;
          _error = e.message;
          _ocrBusy = false;
          if (_ocrPriceSeq == seq || _ocrFailed) {
            _ocrPrice = null;
            _ocrPriceSeq = 0;
            _ocrFailed = false;
          }
          if (_ocrFilled) {
            _price.clear();
            _ocrFilled = false;
            _check = null;
          }
        });
      }
    } finally {
      if (mounted && seq == _receiptSeq) setState(() => _uploading = false);
    }
  }

  Future<void> _submit() async {
    final error = _name.text.trim().isEmpty
        ? S.priceNameRequired
        : _amount <= 0
            ? S.priceAmountRequired
            : !_hasProof
                ? S.priceNeedProof
                : null;
    if (error != null) {
      setState(() => _error = error);
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final r = await ref.read(placesRepositoryProvider).reportPrice(
            widget.place.id,
            itemType: _type,
            itemName: _name.text.trim(),
            price: _amount,
            paidAt: _paidAt,
            // Chỉ gửi vị trí khi nó là bằng chứng (≤ 300 m).
            lat: _gpsOk ? _pos!.lat : null,
            lng: _gpsOk ? _pos!.lng : null,
            receiptUrl: _receiptUrl,
            ocrPrice: _receiptUrl != null && _ocrPriceSeq == _receiptUrlSeq ? _ocrPrice : null,
          );
      if (!mounted) return;
      if (r.unusual && _check?.unusual != true) {
        await showDialog<void>(
          context: context,
          builder: (ctx) => AlertDialog(
            content: UnusualPriceWarning(median: r.median, hotline: r.tourismHotline),
            actions: [TextButton(onPressed: () => Navigator.pop(ctx), child: const Text(S.close))],
          ),
        );
      }
      if (mounted) Navigator.of(context).pop(r);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final today = _today;
    final firstDay = DateTime(today.year, today.month - 6, today.day);
    final small = theme.textTheme.labelSmall;
    return Padding(
      padding: EdgeInsets.fromLTRB(16, 0, 16, 16 + MediaQuery.viewInsetsOf(context).bottom),
      child: SingleChildScrollView(
        child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, mainAxisSize: MainAxisSize.min, children: [
          Text(S.reportPriceTitle, style: theme.textTheme.titleLarge),
          Text(widget.place.name, style: theme.textTheme.bodyMedium?.copyWith(color: Colors.grey.shade700)),
          const SizedBox(height: 12),
          Text(S.priceType, style: theme.textTheme.labelLarge),
          const SizedBox(height: 6),
          Wrap(spacing: 6, runSpacing: 6, children: [
            for (final t in priceItemTypes)
              ChoiceChip(
                avatar: Icon(priceTypeIcon(t), size: 16),
                label: Text(S.priceItemType(t)),
                selected: _type == t,
                onSelected: (_) {
                  setState(() => _type = t);
                  _scheduleCheck();
                },
              ),
          ]),
          const SizedBox(height: 8),
          TextField(
            key: const Key('price_name'),
            controller: _name,
            maxLength: 100,
            textCapitalization: TextCapitalization.sentences,
            decoration: const InputDecoration(labelText: S.priceItemName, hintText: S.priceItemNameHint),
          ),
          TextField(
            key: const Key('price_amount'),
            controller: _price,
            keyboardType: TextInputType.number,
            inputFormatters: [FilteringTextInputFormatter.digitsOnly, LengthLimitingTextInputFormatter(10)],
            decoration: InputDecoration(labelText: S.priceAmount, helperText: _amount > 0 ? formatVnd(_amount) : null),
            onChanged: (_) {
              setState(() => _ocrFilled = false);
              _scheduleCheck();
            },
          ),
          if (_check?.unusual == true) ...[
            const SizedBox(height: 8),
            UnusualPriceWarning(median: _check!.median, hotline: _check!.tourismHotline),
          ],
          ListTile(
            contentPadding: EdgeInsets.zero,
            leading: const Icon(Icons.event_outlined),
            title: const Text(S.pricePaidAt),
            subtitle: Text(formatDay(_paidAt)),
            trailing: const Icon(Icons.edit_calendar_outlined),
            onTap: () async {
              final d = await showDatePicker(context: context, initialDate: _paidAt, firstDate: firstDay, lastDate: today);
              if (d != null && mounted) setState(() => _paidAt = d);
            },
          ),
          Text(S.priceProof, style: theme.textTheme.labelLarge),
          const SizedBox(height: 6),
          OutlinedButton.icon(
            key: const Key('price_locate'),
            onPressed: _locating ? null : _locate,
            icon: _locating
                ? const SizedBox(width: 16, height: 16, child: CircularProgressIndicator(strokeWidth: 2))
                : Icon(_gpsOk ? Icons.check_circle : Icons.my_location),
            label: const Text(S.priceUseLocation),
          ),
          const SizedBox(height: 2),
          Text(
            _distance == null
                ? S.priceLocationHint
                : _gpsOk
                    ? S.priceLocationOk(_distance!.round())
                    : S.priceLocationFar(_distance!.round()),
            style: small?.copyWith(
              color: _distance == null ? Colors.grey.shade700 : (_gpsOk ? TourVColors.primary : TourVColors.danger),
            ),
          ),
          const SizedBox(height: 8),
          Row(children: [
            Expanded(
              child: OutlinedButton.icon(
                onPressed: _uploading ? null : () => _attach(ImageSource.camera),
                icon: const Icon(Icons.photo_camera_outlined),
                label: const Text(S.priceTakeReceipt),
              ),
            ),
            const SizedBox(width: 8),
            Expanded(
              child: OutlinedButton.icon(
                onPressed: _uploading ? null : () => _attach(ImageSource.gallery),
                icon: const Icon(Icons.receipt_long_outlined),
                label: const Text(S.pricePickReceipt),
              ),
            ),
          ]),
          if (_uploading) const Padding(padding: EdgeInsets.only(top: 6), child: LinearProgressIndicator()),
          if (_receiptUrl != null)
            Padding(
              padding: const EdgeInsets.only(top: 6),
              child: Row(children: [
                ClipRRect(
                  borderRadius: BorderRadius.circular(6),
                  child: Image.network(mediaUrl(_receiptUrl!), width: 40, height: 40, fit: BoxFit.cover,
                      errorBuilder: (_, _, _) => const Icon(Icons.receipt_long)),
                ),
                const SizedBox(width: 8),
                const Expanded(child: Text(S.priceReceiptAttached)),
                IconButton(
                  icon: const Icon(Icons.close),
                  onPressed: () => setState(() {
                    _receiptUrl = null;
                    _ocrPrice = null;
                    _ocrFailed = false;
                    _ocrFilled = false;
                  }),
                ),
              ]),
            ),
          if (_ocrBusy)
            Padding(padding: const EdgeInsets.only(top: 4), child: Text(S.ocrReading, style: small))
          else if (_ocrFailed)
            Padding(padding: const EdgeInsets.only(top: 4), child: Text(S.ocrNotFound, style: small?.copyWith(color: Colors.grey.shade700)))
          else if (_ocrPrice case final ocr?)
            if (_ocrFilled && _amount == ocr)
              Padding(
                padding: const EdgeInsets.only(top: 4),
                child: Text(S.ocrFilled(formatVnd(ocr)), key: const Key('ocr_filled'), style: small?.copyWith(color: TourVColors.primary)),
              )
            else if (_amount != ocr)
              Row(children: [
                Expanded(child: Text(S.ocrDiffers(formatVnd(ocr)), key: const Key('ocr_differs'), style: small)),
                TextButton(onPressed: _useOcr, child: const Text(S.ocrUse)),
              ]),
          if (_error != null)
            Padding(
              padding: const EdgeInsets.only(top: 8),
              child: Text(_error!, style: const TextStyle(color: TourVColors.danger)),
            ),
          const SizedBox(height: 12),
          FilledButton(
            key: const Key('price_submit'),
            onPressed: _busy ? null : _submit,
            child: _busy
                ? const SizedBox(width: 18, height: 18, child: CircularProgressIndicator(strokeWidth: 2))
                : const Text(S.priceSend),
          ),
        ]),
      ),
    );
  }
}

// ---------------------------------------------------------------- DD03: số hỗ trợ của tỉnh

/// 112 và các số khẩn cấp quốc gia, đường dây nóng du lịch của tỉnh. Lấy từ bảng Hotlines (đã lưu Hive, dùng được khi mất mạng).
class ProvinceSupportSection extends ConsumerWidget {
  const ProvinceSupportSection({super.key, required this.provinceId, this.provinceName});
  final int? provinceId;
  final String? provinceName;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final theme = Theme.of(context);
    final items = ref.watch(provinceHotlinesProvider(provinceId)).value ?? ref.read(safetyRepositoryProvider).cachedHotlines(provinceId);
    if (items.isEmpty) return const SizedBox.shrink();
    final national = items.where((h) => h.type == 'national').take(4).toList();
    final tourism = items.where((h) => h.type == 'provinceTourism').toList();
    return Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
      Row(children: [
        Expanded(
          child: Text(provinceName == null ? S.provinceSupport : '${S.provinceSupport} · $provinceName', style: theme.textTheme.titleMedium),
        ),
        TextButton(onPressed: () => context.go(Routes.safety), child: const Text(S.directory)),
      ]),
      Wrap(spacing: 8, runSpacing: 8, children: [
        for (final h in national)
          ActionChip(
            avatar: const Icon(Icons.call, size: 16, color: TourVColors.danger),
            label: Text('${h.number} · ${h.name}'),
            onPressed: () => dial(h.number),
          ),
      ]),
      const SizedBox(height: 4),
      if (tourism.isEmpty)
        Text(S.noProvinceHotline, style: theme.textTheme.bodySmall?.copyWith(color: Colors.grey.shade700))
      else
        for (final t in tourism)
          ListTile(
            contentPadding: EdgeInsets.zero,
            leading: const Icon(Icons.support_agent, color: TourVColors.primary),
            title: Text(t.name),
            subtitle: Text(t.number),
            trailing: IconButton(tooltip: S.callNumber, icon: const Icon(Icons.call), onPressed: () => dial(t.number)),
          ),
    ]);
  }
}
