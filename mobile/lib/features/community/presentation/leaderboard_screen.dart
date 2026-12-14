import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/l10n/strings_vi.dart';
import '../../../core/theme/app_theme.dart';
import '../../places/presentation/widgets/province_filter.dart';
import '../../social/presentation/widgets/social_widgets.dart';
import '../data/community_repository.dart';
import '../domain/community_models.dart';
import '../../../core/widgets/state_views.dart';

/// Bảng xếp hạng người đóng góp theo tỉnh (chốt 06/12/2026): 30 ngày qua hoặc mọi lúc, top 20.
class LeaderboardScreen extends ConsumerStatefulWidget {
  const LeaderboardScreen({super.key, this.provinceId});
  final int? provinceId;

  @override
  ConsumerState<LeaderboardScreen> createState() => _LeaderboardScreenState();
}

class _LeaderboardScreenState extends ConsumerState<LeaderboardScreen> {
  late int? _provinceId = widget.provinceId;
  bool _allTime = false;

  @override
  Widget build(BuildContext context) {
    final data = ref.watch(leaderboardProvider((provinceId: _provinceId, allTime: _allTime)));
    final theme = Theme.of(context);
    return Scaffold(
      appBar: AppBar(title: const Text(S.leaderboard)),
      body: Column(children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(16, 8, 16, 0),
          child: Row(children: [
            Expanded(child: ProvinceFilter(value: _provinceId, onChanged: (v) => setState(() => _provinceId = v))),
            const SizedBox(width: 8),
            SegmentedButton<bool>(
              showSelectedIcon: false,
              segments: const [
                ButtonSegment(value: false, label: Text(S.leaderboardMonth)),
                ButtonSegment(value: true, label: Text(S.leaderboardAll)),
              ],
              selected: {_allTime},
              onSelectionChanged: (v) => setState(() => _allTime = v.first),
            ),
          ]),
        ),
        Padding(
          padding: const EdgeInsets.fromLTRB(16, 8, 16, 4),
          child: Text(S.leaderboardIntro, style: theme.textTheme.labelSmall?.copyWith(color: Colors.grey.shade700)),
        ),
        Expanded(
          child: data.when(
            loading: () => const SkeletonList(),
            error: (e, _) => ErrorState(error: e, onRetry: () => ref.invalidate(leaderboardProvider((provinceId: _provinceId, allTime: _allTime)))),
            data: (board) => board.entries.isEmpty
                ? const Center(child: Text(S.leaderboardEmpty, key: Key('leaderboard_empty')))
                : ListView(children: [
                    for (final e in board.entries) _EntryTile(entry: e),
                    if (board.me case final me?) ...[
                      const Divider(),
                      Padding(
                        padding: const EdgeInsets.symmetric(horizontal: 16),
                        child: Text(S.leaderboardYou, style: theme.textTheme.labelLarge),
                      ),
                      _EntryTile(entry: me),
                    ],
                  ]),
          ),
        ),
      ]),
    );
  }
}

class _EntryTile extends StatelessWidget {
  const _EntryTile({required this.entry});
  final LeaderboardEntry entry;

  @override
  Widget build(BuildContext context) {
    final e = entry;
    final medal = switch (e.rank) { 1 => const Color(0xFFE0A100), 2 => const Color(0xFF8E9AA6), 3 => const Color(0xFFB0703C), _ => null };
    return ListTile(
      key: Key('leader_${e.user.id}'),
      tileColor: e.isMe ? TourVColors.primary.withValues(alpha: 0.08) : null,
      leading: SizedBox(
        width: 84,
        child: Row(children: [
          SizedBox(
            width: 32,
            child: Text('${e.rank}',
                textAlign: TextAlign.center,
                style: TextStyle(fontWeight: FontWeight.w700, fontSize: 16, color: medal ?? Colors.grey.shade700)),
          ),
          const SizedBox(width: 4),
          UserAvatar(name: e.user.fullName, url: e.user.avatarUrl),
        ]),
      ),
      title: Text(e.user.fullName),
      subtitle: Text(S.contributionLine(e.counts.checkIns, e.counts.approvedPrices, e.counts.reviews)),
      trailing: Text(S.points(e.score), style: const TextStyle(fontWeight: FontWeight.w700)),
      onTap: () => context.push('/users/${e.user.id}'),
    );
  }
}
