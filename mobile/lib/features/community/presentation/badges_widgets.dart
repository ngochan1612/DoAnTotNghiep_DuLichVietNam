import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/l10n/strings_vi.dart';
import '../../../core/theme/app_theme.dart';
import '../data/community_repository.dart';
import '../domain/community_models.dart';

IconData badgeIcon(String kind) => switch (kind) {
      'explorer' => Icons.explore,
      'checkIn' => Icons.where_to_vote,
      'priceHunter' => Icons.sell,
      'reviewer' => Icons.star,
      'mapper' => Icons.add_location_alt,
      _ => Icons.auto_stories,
    };

/// Màu theo cấp: đồng, bạc, vàng, rồi màu chính của app. Chưa đạt thì xám.
Color badgeColor(int level) => switch (level) {
      0 => Colors.grey.shade400,
      1 => const Color(0xFFB0703C),
      2 => const Color(0xFF8E9AA6),
      3 => const Color(0xFFE0A100),
      _ => TourVColors.primary,
    };

/// Hàng huy hiệu nhỏ dưới số liệu của trang cá nhân; bấm để xem tiến độ từng huy hiệu và bảng xếp hạng.
class ProfileBadgesRow extends ConsumerWidget {
  const ProfileBadgesRow({super.key, required this.userId, required this.isMe});
  final String userId;
  final bool isMe;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final data = ref.watch(userBadgesProvider(userId)).value;
    if (data == null) return const SizedBox.shrink();
    final earned = data.badges.where((b) => b.earned).toList();
    return InkWell(
      key: const Key('profile_badges'),
      borderRadius: BorderRadius.circular(12),
      onTap: () => showModalBottomSheet<void>(
        context: context,
        isScrollControlled: true,
        showDragHandle: true,
        builder: (_) => BadgesSheet(badges: data, isMe: isMe),
      ),
      child: Padding(
        padding: const EdgeInsets.symmetric(vertical: 6, horizontal: 4),
        child: Row(children: [
          for (final b in earned.take(6))
            Padding(
              padding: const EdgeInsets.only(right: 4),
              child: Icon(badgeIcon(b.kind), size: 20, color: badgeColor(b.level)),
            ),
          if (earned.isEmpty) Icon(Icons.military_tech_outlined, size: 20, color: Colors.grey.shade500),
          const SizedBox(width: 6),
          Expanded(child: Text(S.contributionScore(data.score), style: Theme.of(context).textTheme.labelLarge)),
          const Icon(Icons.chevron_right, size: 20),
        ]),
      ),
    );
  }
}

class BadgesSheet extends StatelessWidget {
  const BadgesSheet({super.key, required this.badges, required this.isMe});
  final UserBadges badges;
  final bool isMe;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return SafeArea(
      child: SingleChildScrollView(
        padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
        child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, mainAxisSize: MainAxisSize.min, children: [
          Text(S.badges, style: theme.textTheme.titleLarge),
          Text(S.contributionScore(badges.score), style: theme.textTheme.bodyMedium),
          if (!isMe) Text(S.badgesNote, style: theme.textTheme.labelSmall?.copyWith(color: Colors.grey.shade700)),
          const SizedBox(height: 8),
          for (final b in badges.badges) BadgeTile(badge: b),
          const SizedBox(height: 8),
          OutlinedButton.icon(
            key: const Key('open_leaderboard'),
            onPressed: () {
              Navigator.of(context).pop();
              context.push('/leaderboard');
            },
            icon: const Icon(Icons.leaderboard_outlined),
            label: const Text(S.leaderboard),
          ),
        ]),
      ),
    );
  }
}

class BadgeTile extends StatelessWidget {
  const BadgeTile({super.key, required this.badge});
  final UserBadge badge;

  @override
  Widget build(BuildContext context) {
    final b = badge;
    final next = b.nextTarget;
    return ListTile(
      key: Key('badge_${b.kind}'),
      contentPadding: EdgeInsets.zero,
      leading: CircleAvatar(
        backgroundColor: badgeColor(b.level).withValues(alpha: 0.15),
        child: Icon(badgeIcon(b.kind), color: badgeColor(b.level)),
      ),
      title: Text('${S.badgeName(b.kind)} · ${S.badgeLevel(b.level, b.maxLevel)}'),
      subtitle: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
        Text(next == null ? S.badgeMax : S.badgeNext(b.value, next, S.badgeMeasure(b.kind))),
        if (next != null)
          Padding(
            padding: const EdgeInsets.only(top: 4),
            child: LinearProgressIndicator(value: (b.value / next).clamp(0, 1).toDouble(), color: badgeColor(b.level == 0 ? 1 : b.level)),
          ),
      ]),
    );
  }
}
