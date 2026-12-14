import 'package:material_ui/material_ui.dart';

import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/theme/app_theme.dart';
import '../../domain/social_models.dart';

/// AI03: xem gợi ý của AI, bỏ bớt hashtag, rồi đưa vào ô soạn bài. Trả về nội dung đã ghép (null nếu hủy).
class PostSuggestionSheet extends StatefulWidget {
  const PostSuggestionSheet({super.key, required this.suggestion});
  final PostSuggestion suggestion;

  @override
  State<PostSuggestionSheet> createState() => _PostSuggestionSheetState();
}

class _PostSuggestionSheetState extends State<PostSuggestionSheet> {
  late final Set<String> _tags = {...widget.suggestion.hashtags};

  @override
  Widget build(BuildContext context) {
    final s = widget.suggestion;
    final theme = Theme.of(context);
    return SafeArea(
      child: Padding(
        padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
        child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          Row(children: [
            const Icon(Icons.auto_awesome, color: TourVColors.primary),
            const SizedBox(width: 8),
            Text(S.aiWriteTitle, style: theme.textTheme.titleLarge),
          ]),
          const SizedBox(height: 12),
          Flexible(
            child: SingleChildScrollView(
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Text(s.title, style: theme.textTheme.titleMedium),
                const SizedBox(height: 8),
                Text(s.content),
                if (s.hashtags.isNotEmpty) ...[
                  const SizedBox(height: 12),
                  Text(S.aiWriteHashtags, style: theme.textTheme.labelMedium),
                  Wrap(spacing: 6, children: [
                    for (final t in s.hashtags)
                      FilterChip(
                        label: Text(t),
                        selected: _tags.contains(t),
                        onSelected: (on) => setState(() => on ? _tags.add(t) : _tags.remove(t)),
                      ),
                  ]),
                ],
                const SizedBox(height: 12),
                Text(S.aiWriteNote, style: theme.textTheme.bodySmall),
              ]),
            ),
          ),
          const SizedBox(height: 12),
          Row(children: [
            Expanded(child: OutlinedButton(onPressed: () => Navigator.pop(context), child: const Text(S.cancel))),
            const SizedBox(width: 8),
            Expanded(
              child: FilledButton(
                key: const Key('use_suggestion'),
                onPressed: () => Navigator.pop(context, s.compose(s.hashtags.where(_tags.contains))),
                child: const Text(S.useSuggestion),
              ),
            ),
          ]),
        ]),
      ),
    );
  }
}
