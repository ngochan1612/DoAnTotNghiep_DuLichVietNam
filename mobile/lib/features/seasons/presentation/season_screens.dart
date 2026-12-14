import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:latlong2/latlong.dart';
import 'package:image_picker/image_picker.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../../core/api/api_exception.dart';
import '../../../core/l10n/strings_vi.dart';
import '../../../core/map/osm_map.dart';
import '../../../core/media/media_url.dart';
import '../../../core/theme/app_theme.dart';
import '../../auth/presentation/widgets/require_login.dart';
import '../../places/presentation/widgets/place_widgets.dart';
import '../../social/data/social_repository.dart';
import '../../social/presentation/widgets/social_widgets.dart';
import '../data/season_repository.dart';
import '../../../core/widgets/state_views.dart';

final seasonCalendarProvider = FutureProvider.autoDispose.family<List<SeasonSummary>, ({int month, bool following})>(
    (ref, q) => ref.watch(seasonRepositoryProvider).calendar(month: q.following ? null : q.month, following: q.following));
final seasonDetailProvider = FutureProvider.autoDispose.family<SeasonDetail, String>((ref, id) => ref.watch(seasonRepositoryProvider).detail(id));
final placeSeasonsProvider =
    FutureProvider.autoDispose.family<List<SeasonSummary>, String>((ref, id) => ref.watch(seasonRepositoryProvider).ofPlace(id));

String seasonKindLabel(SeasonKind k) => S.seasonKinds[k == SeasonKind.hazard ? 9 : k.index];
String seasonStatusLabel(SeasonStatus s) => S.seasonStatuses[s.index];

IconData seasonIcon(SeasonKind k) => switch (k) {
      SeasonKind.flower => Icons.local_florist_outlined,
      SeasonKind.harvest => Icons.grass,
      SeasonKind.festival => Icons.celebration_outlined,
      SeasonKind.food => Icons.restaurant_outlined,
      SeasonKind.hazard => Icons.storm_outlined,
      SeasonKind.nature => Icons.landscape_outlined,
    };

/// MU01: lịch mùa theo tháng (mặc định tháng này) và các mùa đang theo dõi (MU05).
class SeasonCalendarScreen extends ConsumerStatefulWidget {
  const SeasonCalendarScreen({super.key});
  @override
  ConsumerState<SeasonCalendarScreen> createState() => _SeasonCalendarScreenState();
}

class _SeasonCalendarScreenState extends ConsumerState<SeasonCalendarScreen> {
  static final _thisMonth = DateTime.now().month;
  int _month = _thisMonth;
  bool _following = false;
  final _monthKeys = {for (var m = 1; m <= 12; m++) m: GlobalKey()};

  @override
  void initState() {
    super.initState();
    _showMonth(animate: false);
  }

  /// Đưa chip của tháng đang chọn vào giữa thanh chip (mở tab "Theo tháng" là thấy ngay tháng hiện tại, kể cả tháng 12).
  void _showMonth({bool animate = true}) => WidgetsBinding.instance.addPostFrameCallback((_) {
        final chip = _monthKeys[_month]?.currentContext;
        if (chip == null || !chip.mounted) return;
        Scrollable.ensureVisible(chip, alignment: 0.5, duration: animate ? const Duration(milliseconds: 250) : Duration.zero);
      });

  @override
  Widget build(BuildContext context) {
    final query = (month: _month, following: _following);
    final list = ref.watch(seasonCalendarProvider(query));
    return Scaffold(
      appBar: AppBar(
        title: const Text(S.seasons),
        actions: [
          IconButton(
            key: const Key('season_map'),
            tooltip: S.seasonMap,
            onPressed: () => context.push('/seasons-map', extra: _month),
            icon: const Icon(Icons.map_outlined),
          ),
        ],
      ),
      body: Column(children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(12, 8, 12, 0),
          child: SegmentedButton<bool>(
            segments: const [
              ButtonSegment(value: false, label: Text(S.seasonsThisMonth), icon: Icon(Icons.calendar_month)),
              ButtonSegment(value: true, label: Text(S.seasonsFollowing), icon: Icon(Icons.notifications_active_outlined)),
            ],
            selected: {_following},
            onSelectionChanged: (s) async {
              if (s.first && !await ensureSignedIn(context, ref)) return;
              setState(() => _following = s.first);
              if (!s.first) _showMonth(animate: false);
            },
          ),
        ),
        if (!_following)
          SizedBox(
            height: 52,
            // 12 chip luôn được dựng (ListView chỉ dựng chip đang thấy, nên không cuộn tới được tháng 12).
            child: SingleChildScrollView(
              scrollDirection: Axis.horizontal,
              padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 8),
              child: Row(children: [
                for (var m = 1; m <= 12; m++)
                  Padding(
                    key: _monthKeys[m],
                    padding: const EdgeInsets.symmetric(horizontal: 4),
                    child: Tooltip(
                      message: m == _thisMonth ? S.currentMonth : '',
                      child: ChoiceChip(
                        key: Key('season_month_$m'),
                        // Tháng hiện tại luôn có biểu tượng lịch, kể cả khi đang xem tháng khác.
                        avatar: m == _thisMonth ? const Icon(Icons.today, size: 16, color: TourVColors.primary) : null,
                        showCheckmark: false,
                        label: Text(S.monthLabel(m)),
                        selected: _month == m,
                        onSelected: (_) => setState(() => _month = m),
                      ),
                    ),
                  ),
              ]),
            ),
          ),
        Expanded(
          child: list.when(
            loading: () => const SkeletonList(),
            error: (e, _) => ErrorState(error: e, onRetry: () => ref.invalidate(seasonCalendarProvider(query))),
            data: (items) => RefreshIndicator(
              onRefresh: () => ref.refresh(seasonCalendarProvider(query).future),
              child: items.isEmpty
                  ? ListView(children: [
                      Padding(
                        padding: const EdgeInsets.all(32),
                        child: Text(_following ? S.noFollowedSeasons : S.noSeasons, textAlign: TextAlign.center),
                      ),
                    ])
                  : ListView(padding: const EdgeInsets.only(bottom: 16), children: [for (final s in items) SeasonTile(season: s)]),
            ),
          ),
        ),
      ]),
    );
  }
}

/// Một mùa trong danh sách: loại, tỉnh, các tháng, đang vào mùa / còn bao lâu, hiện trạng gần nhất.
class SeasonTile extends StatelessWidget {
  const SeasonTile({super.key, required this.season});
  final SeasonSummary season;

  @override
  Widget build(BuildContext context) {
    final s = season;
    final color = s.isHazard ? TourVColors.danger : TourVColors.primary;
    return ListTile(
      key: ValueKey('season-${s.id}'),
      leading: CircleAvatar(
        backgroundColor: color.withValues(alpha: 0.1),
        child: Icon(seasonIcon(s.kind), color: color),
      ),
      title: Text(s.name),
      subtitle: Text([
        s.provinceName,
        S.seasonMonths(s.startMonth, s.endMonth),
        if (s.inSeason) S.inSeasonNow else S.startsIn(s.monthsUntilStart),
        if (s.currentStatus != null) S.currentStatus(seasonStatusLabel(s.currentStatus!)),
      ].join(' · ')),
      trailing: s.following ? const Icon(Icons.notifications_active, color: TourVColors.primary, size: 18) : null,
      onTap: () => context.push('/seasons/${s.id}'),
    );
  }
}

/// MU03 + MU04 + MU05: chi tiết mùa, theo dõi, báo hiện trạng.
class SeasonDetailScreen extends ConsumerStatefulWidget {
  const SeasonDetailScreen({super.key, required this.id});
  final String id;
  @override
  ConsumerState<SeasonDetailScreen> createState() => _SeasonDetailScreenState();
}

class _SeasonDetailScreenState extends ConsumerState<SeasonDetailScreen> {
  bool _busy = false;

  Future<void> _follow(bool follow) async {
    if (!await ensureSignedIn(context, ref)) return;
    setState(() => _busy = true);
    try {
      await ref.read(seasonRepositoryProvider).follow(widget.id, follow: follow);
      ref.invalidate(seasonDetailProvider(widget.id));
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _report() async {
    if (!await ensureSignedIn(context, ref) || !mounted) return;
    final sent = await showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => SeasonReportSheet(seasonId: widget.id),
    );
    if (sent == true) {
      ref.invalidate(seasonDetailProvider(widget.id));
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text(S.seasonReportSent)));
    }
  }

  @override
  Widget build(BuildContext context) {
    final detail = ref.watch(seasonDetailProvider(widget.id));
    final theme = Theme.of(context);
    return Scaffold(
      appBar: AppBar(
        title: Text(detail.value?.season.name ?? S.seasons),
        actions: [
          // MU05: theo dõi / bỏ theo dõi ngay trên thanh tiêu đề (mùa thiên tai không theo dõi được)
          if (detail.value?.season case final s? when !s.isHazard)
            s.following
                ? IconButton(
                    key: const Key('unfollow_season'),
                    tooltip: S.unfollowSeason,
                    onPressed: _busy ? null : () => _follow(false),
                    icon: const Icon(Icons.notifications_active, color: TourVColors.primary),
                  )
                : IconButton(
                    key: const Key('follow_season'),
                    tooltip: S.followSeason,
                    onPressed: _busy ? null : () => _follow(true),
                    icon: const Icon(Icons.notifications_none),
                  ),
        ],
      ),
      body: detail.when(
        loading: () => const SkeletonList(),
        error: (e, _) => ErrorState(error: e, onRetry: () => ref.invalidate(seasonDetailProvider(widget.id))),
        data: (d) {
          final s = d.season;
          return ListView(padding: const EdgeInsets.all(16), children: [
            if (s.coverImageUrl != null)
              ClipRRect(
                borderRadius: BorderRadius.circular(12),
                child: AspectRatio(aspectRatio: 16 / 9, child: PlaceImageView(url: mediaUrl(s.coverImageUrl!), iconSize: 32)),
              ),
            if (s.coverImageUrl?.contains('wikimedia.org') ?? false)
              Align(
                alignment: Alignment.centerRight,
                child: Padding(padding: const EdgeInsets.only(top: 2), child: Text(S.seasonCoverCredit, style: theme.textTheme.labelSmall)),
              ),
            const SizedBox(height: 12),
            Wrap(spacing: 6, runSpacing: 6, children: [
              Chip(
                key: const Key('season_kind_chip'),
                avatar: Icon(seasonIcon(s.kind), size: 18, color: s.isHazard ? TourVColors.danger : TourVColors.primary),
                label: Text(seasonKindLabel(s.kind)),
              ),
              Chip(label: Text(s.provinceName)),
              Chip(label: Text(S.seasonMonths(s.startMonth, s.endMonth))),
              Chip(
                label: Text(s.inSeason ? S.inSeasonNow : S.startsIn(s.monthsUntilStart)),
                backgroundColor: s.inSeason ? TourVColors.field : null,
              ),
            ]),
            if (s.isHazard)
              Container(
                margin: const EdgeInsets.only(top: 12),
                padding: const EdgeInsets.all(12),
                decoration: BoxDecoration(color: TourVColors.danger.withValues(alpha: 0.08), borderRadius: BorderRadius.circular(12)),
                child: Text(S.hazardWarning(s.name, S.seasonMonths(s.startMonth, s.endMonth)),
                    style: const TextStyle(color: TourVColors.danger, fontWeight: FontWeight.w600)),
              ),
            if (d.description != null) Padding(padding: const EdgeInsets.only(top: 12), child: Text(d.description!)),
            if (d.tips != null) ...[
              const SizedBox(height: 12),
              Text(S.seasonTips, style: theme.textTheme.titleSmall),
              Text(d.tips!),
            ],
            // Nguồn: mùa đã được kiểm tra thì chỉ một dòng nguồn chính thống (bấm để mở); chưa kiểm tra thì kèm lời nhắc.
            if (!d.verified)
              Padding(padding: const EdgeInsets.only(top: 8), child: Text(S.seasonUnverified, style: theme.textTheme.bodySmall)),
            if (d.sourceUrl != null || d.sourceNote != null)
              Padding(
                padding: const EdgeInsets.only(top: 8),
                child: InkWell(
                  key: const Key('season_source'),
                  onTap: d.sourceUrl == null ? null : () => launchUrl(Uri.parse(d.sourceUrl!), mode: LaunchMode.externalApplication),
                  child: Row(children: [
                    Icon(d.verified ? Icons.verified_outlined : Icons.info_outline, size: 16,
                        color: d.verified ? TourVColors.primary : theme.colorScheme.onSurfaceVariant),
                    const SizedBox(width: 6),
                    Flexible(
                      child: Text('${S.seasonSource}: ${d.sourceNote ?? Uri.tryParse(d.sourceUrl!)?.host ?? d.sourceUrl}',
                          style: theme.textTheme.bodySmall?.copyWith(color: d.sourceUrl == null ? null : TourVColors.primary)),
                    ),
                    if (d.sourceUrl != null) ...[
                      const SizedBox(width: 4),
                      const Icon(Icons.open_in_new, size: 14, color: TourVColors.primary),
                    ],
                  ]),
                ),
              ),
            if (!s.isHazard)
              Padding(
                padding: const EdgeInsets.only(top: 8),
                child: Text(
                    s.following
                        ? '${S.followingSeason} · ${S.seasonFollowers(d.followerCount)}'
                        : '${S.followSeasonHint} ${S.seasonFollowers(d.followerCount)}.',
                    style: theme.textTheme.bodySmall),
              ),
            // (a) Địa điểm gợi ý trong mùa (SeasonPlaces); mùa thiên tai: địa điểm trong vùng ảnh hưởng.
            const SizedBox(height: 20),
            _SectionTitle(key: const Key('season_places_block'), icon: Icons.place_outlined, text: s.isHazard ? S.hazardPlaces : S.seasonPlaces),
            if (d.places.isEmpty)
              Padding(padding: const EdgeInsets.only(top: 4), child: Text(S.noSeasonPlaces, style: theme.textTheme.bodySmall)),
            for (final p in d.places)
              ListTile(
                key: Key('season_place_${p.id}'),
                contentPadding: EdgeInsets.zero,
                leading: ClipRRect(
                  borderRadius: BorderRadius.circular(8),
                  child: SizedBox(width: 48, height: 48, child: PlaceImageView(url: mediaUrlOrNull(p.thumbnailUrl), iconSize: 18)),
                ),
                title: Text(p.name),
                subtitle: Text(p.categoryName),
                trailing: const Icon(Icons.chevron_right),
                onTap: () => context.push('/places/${p.id}'),
              ),
            // (b) Hiện trạng cộng đồng (SeasonReports) + nút Báo hiện trạng (MU04). Mùa thiên tai không báo hiện trạng.
            if (!s.isHazard) ...[
              const SizedBox(height: 20),
              const _SectionTitle(key: Key('season_reports_block'), icon: Icons.groups_outlined, text: S.seasonReports),
              if (s.currentStatus != null)
                Padding(
                  padding: const EdgeInsets.only(top: 4),
                  child: Text(S.currentStatus(seasonStatusLabel(s.currentStatus!)),
                      style: const TextStyle(color: TourVColors.primary, fontWeight: FontWeight.w600)),
                ),
              if (d.recentCounts.isNotEmpty)
                Wrap(spacing: 6, children: [
                  for (final e in d.recentCounts.entries) Chip(label: Text('${seasonStatusLabel(e.key)}: ${e.value}')),
                ]),
              if (d.reports.isEmpty) Padding(padding: const EdgeInsets.only(top: 8), child: Text(S.noSeasonReports, style: theme.textTheme.bodySmall)),
              for (final r in d.reports)
                ListTile(
                  contentPadding: EdgeInsets.zero,
                  leading: UserAvatar(name: r.user.fullName, url: r.user.avatarUrl),
                  title: Text('${seasonStatusLabel(r.status)} · ${r.observedOn.day}/${r.observedOn.month}'),
                  subtitle: r.note == null && r.imageUrl == null
                      ? Text(r.user.fullName)
                      : Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                          if (r.note != null) Text(r.note!),
                          if (r.imageUrl != null)
                            Padding(
                              padding: const EdgeInsets.only(top: 4),
                              child: ClipRRect(
                                borderRadius: BorderRadius.circular(8),
                                child: Image.network(mediaUrl(r.imageUrl!), height: 120, fit: BoxFit.cover),
                              ),
                            ),
                          Text(r.user.fullName, style: theme.textTheme.bodySmall),
                        ]),
                  trailing: r.isMine
                      ? IconButton(
                          tooltip: S.delete,
                          icon: const Icon(Icons.delete_outline),
                          onPressed: () async {
                            await ref.read(seasonRepositoryProvider).deleteReport(r.id);
                            ref.invalidate(seasonDetailProvider(widget.id));
                          },
                        )
                      : null,
                ),
              const SizedBox(height: 8),
              SizedBox(
                width: double.infinity,
                child: OutlinedButton.icon(
                  key: const Key('report_season'),
                  onPressed: _report,
                  icon: const Icon(Icons.campaign_outlined),
                  label: const Text(S.reportSeason),
                ),
              ),
              Padding(
                padding: const EdgeInsets.only(top: 4),
                child: Text(S.reportSeasonHint, style: theme.textTheme.bodySmall),
              ),
            ],
          ]);
        },
      ),
    );
  }
}

/// MU04: chọn hiện trạng, ghi chú và ảnh (vị trí GPS trong ảnh bị xóa ở máy chủ).
class SeasonReportSheet extends ConsumerStatefulWidget {
  const SeasonReportSheet({super.key, required this.seasonId});
  final String seasonId;
  @override
  ConsumerState<SeasonReportSheet> createState() => _SeasonReportSheetState();
}

class _SeasonReportSheetState extends ConsumerState<SeasonReportSheet> {
  SeasonStatus _status = SeasonStatus.peak;
  final _note = TextEditingController();
  String? _imageUrl;
  bool _busy = false;

  @override
  void dispose() {
    _note.dispose();
    super.dispose();
  }

  Future<void> _photo() async {
    final picked = await ImagePicker().pickImage(source: ImageSource.gallery, maxWidth: 2048, imageQuality: 90);
    if (picked == null) return;
    setState(() => _busy = true);
    try {
      final img = await ref.read(socialRepositoryProvider).uploadImage(picked.path, folder: 'seasons');
      if (mounted) setState(() => _imageUrl = img.url);
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _send() async {
    setState(() => _busy = true);
    try {
      await ref.read(seasonRepositoryProvider).report(widget.seasonId,
          status: _status, note: _note.text.trim().isEmpty ? null : _note.text.trim(), imageUrl: _imageUrl);
      if (mounted) Navigator.pop(context, true);
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => SafeArea(
        child: Padding(
          padding: EdgeInsets.fromLTRB(16, 0, 16, 16 + MediaQuery.viewInsetsOf(context).bottom),
          child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            Text(S.reportSeasonTitle, style: Theme.of(context).textTheme.titleLarge),
            const SizedBox(height: 8),
            Wrap(spacing: 6, runSpacing: 6, children: [
              for (final s in SeasonStatus.values)
                ChoiceChip(label: Text(seasonStatusLabel(s)), selected: _status == s, onSelected: (_) => setState(() => _status = s)),
            ]),
            TextField(controller: _note, maxLength: 500, maxLines: 3, decoration: const InputDecoration(labelText: S.reportNote)),
            Row(children: [
              TextButton.icon(
                onPressed: _busy ? null : _photo,
                icon: Icon(_imageUrl == null ? Icons.add_a_photo_outlined : Icons.check_circle, color: TourVColors.primary),
                label: const Text(S.addPhotos),
              ),
              const Spacer(),
              FilledButton(
                key: const Key('send_season_report'),
                style: TourVTheme.compactFilled,
                onPressed: _busy ? null : _send,
                child: const Text(S.send),
              ),
            ]),
          ]),
        ),
      );
}

/// MU02: bản đồ các địa điểm đang vào mùa trong tháng.
class SeasonMapScreen extends ConsumerStatefulWidget {
  const SeasonMapScreen({super.key, this.month});
  final int? month;
  @override
  ConsumerState<SeasonMapScreen> createState() => _SeasonMapScreenState();
}

class _SeasonMapScreenState extends ConsumerState<SeasonMapScreen> {
  late int _month = widget.month ?? DateTime.now().month;
  List<SeasonMapPoint> _points = [];
  bool _loading = true;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    setState(() => _loading = true);
    try {
      final points = await ref.read(seasonRepositoryProvider).map(month: _month);
      if (mounted) setState(() => _points = points);
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(
          title: Text('${S.seasonMap} · ${S.monthLabel(_month)}'),
          actions: [
            PopupMenuButton<int>(
              tooltip: S.monthLabel(_month),
              icon: const Icon(Icons.calendar_month),
              onSelected: (m) {
                setState(() => _month = m);
                _load();
              },
              itemBuilder: (_) => [for (var m = 1; m <= 12; m++) PopupMenuItem(value: m, child: Text(S.monthLabel(m)))],
            ),
          ],
        ),
        body: Stack(children: [
          // Đổi tháng thì dựng lại bản đồ để vừa khung các nơi của tháng đó.
          PinsMap(
            key: ValueKey('$_month-${_points.length}'),
            color: Colors.pink,
            pins: [
              for (final p in _points)
                MapPin(
                  id: '${p.seasonId}-${p.placeId}',
                  point: LatLng(p.latitude, p.longitude),
                  title: p.seasonName,
                  subtitle: p.placeName,
                  onOpen: () => context.push('/seasons/${p.seasonId}'),
                ),
            ],
          ),
          if (_loading) const Positioned(top: 0, left: 0, right: 0, child: LinearProgressIndicator(minHeight: 2)),
          if (!_loading && _points.isEmpty)
            const Positioned(
              left: 16, right: 16, bottom: 24,
              child: Card(child: Padding(padding: EdgeInsets.all(12), child: Text(S.noSeasons, textAlign: TextAlign.center))),
            ),
        ]),
      );
}

/// MU03 + MU06 trên trang địa điểm: các mùa của địa điểm và cảnh báo mùa thiên tai của tỉnh (nếu đang trong mùa).
class PlaceSeasonsSection extends ConsumerWidget {
  const PlaceSeasonsSection({super.key, required this.placeId});
  final String placeId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final seasons = ref.watch(placeSeasonsProvider(placeId)).value ?? const <SeasonSummary>[];
    if (seasons.isEmpty) return const SizedBox.shrink();
    final hazards = seasons.where((s) => s.isHazard).toList();
    final others = seasons.where((s) => !s.isHazard).toList();
    return Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
      for (final h in hazards) HazardBanner(season: h),
      if (others.isNotEmpty) ...[
        Text(S.placeSeasons, style: Theme.of(context).textTheme.titleMedium),
        Wrap(spacing: 6, runSpacing: 6, children: [
          for (final s in others)
            ActionChip(
              avatar: Icon(seasonIcon(s.kind), size: 18, color: TourVColors.primary),
              label: Text('${s.name} · ${S.seasonMonths(s.startMonth, s.endMonth)}'),
              onPressed: () => context.push('/seasons/${s.id}'),
            ),
        ]),
      ],
    ]);
  }
}

/// MU06: dải cảnh báo mùa thiên tai (trang địa điểm, lịch trình).
class HazardBanner extends StatelessWidget {
  const HazardBanner({super.key, required this.season});
  final SeasonSummary season;

  @override
  Widget build(BuildContext context) => InkWell(
        onTap: () => context.push('/seasons/${season.id}'),
        child: Container(
          width: double.infinity,
          margin: const EdgeInsets.only(bottom: 8),
          padding: const EdgeInsets.all(10),
          decoration: BoxDecoration(color: TourVColors.danger.withValues(alpha: 0.08), borderRadius: BorderRadius.circular(10)),
          child: Row(children: [
            const Icon(Icons.storm_outlined, color: TourVColors.danger),
            const SizedBox(width: 8),
            Expanded(
              child: Text(S.hazardWarning(season.name, S.seasonMonths(season.startMonth, season.endMonth)),
                  style: const TextStyle(color: TourVColors.danger, fontWeight: FontWeight.w600)),
            ),
          ]),
        ),
      );
}

/// Tiêu đề một khối trong chi tiết mùa (biểu tượng + chữ).
class _SectionTitle extends StatelessWidget {
  const _SectionTitle({super.key, required this.icon, required this.text});
  final IconData icon;
  final String text;

  @override
  Widget build(BuildContext context) => Row(children: [
        Icon(icon, size: 20, color: TourVColors.primary),
        const SizedBox(width: 8),
        Expanded(child: Text(text, style: Theme.of(context).textTheme.titleMedium)),
      ]);
}
