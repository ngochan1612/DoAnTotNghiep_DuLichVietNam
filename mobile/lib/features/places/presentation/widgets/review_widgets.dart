import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/api/api_exception.dart';
import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/media/media_url.dart';
import '../../../../core/theme/app_theme.dart';
import '../../data/places_repository.dart';
import '../../domain/place_models.dart';
import 'place_widgets.dart';

String formatDate(DateTime utc) {
  final d = utc.toLocal();
  String two(int n) => n.toString().padLeft(2, '0');
  return '${two(d.day)}/${two(d.month)}/${d.year}';
}

class ReviewTile extends StatelessWidget {
  const ReviewTile({super.key, required this.review, this.onEdit});
  final Review review;
  final VoidCallback? onEdit;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final initial = review.userName.isEmpty ? '?' : review.userName.characters.first.toUpperCase();
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 8),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          CircleAvatar(
            radius: 18,
            backgroundColor: TourVColors.field,
            backgroundImage: review.userAvatarUrl == null ? null : NetworkImage(mediaUrl(review.userAvatarUrl!)),
            child: review.userAvatarUrl == null ? Text(initial, style: const TextStyle(color: TourVColors.primary)) : null,
          ),
          const SizedBox(width: 12),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(children: [
                  Expanded(
                    child: Text(review.isMine ? '${review.userName} (${S.yourReview.toLowerCase()})' : review.userName,
                        style: theme.textTheme.titleSmall, maxLines: 1, overflow: TextOverflow.ellipsis),
                  ),
                  Text(formatDate(review.updatedAt), style: theme.textTheme.labelSmall?.copyWith(color: Colors.grey)),
                ]),
                const SizedBox(height: 2),
                Row(children: [
                  RatingStars(value: review.rating.toDouble(), size: 14),
                  if (review.hasVisited) ...[
                    const SizedBox(width: 8),
                    const Icon(Icons.verified, size: 14, color: TourVColors.primary),
                    const SizedBox(width: 2),
                    Text(S.visited, style: theme.textTheme.labelSmall?.copyWith(color: TourVColors.primary)),
                  ],
                ]),
                if (review.content != null) ...[
                  const SizedBox(height: 4),
                  Text(review.content!),
                ],
                if (onEdit != null)
                  Align(
                    alignment: Alignment.centerLeft,
                    child: TextButton.icon(
                      style: TextButton.styleFrom(padding: EdgeInsets.zero, visualDensity: VisualDensity.compact),
                      onPressed: onEdit,
                      icon: const Icon(Icons.edit_outlined, size: 16),
                      label: const Text(S.editReview),
                    ),
                  ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

/// Phân bố số sao: index 0 = 1 sao.
class RatingSummary extends StatelessWidget {
  const RatingSummary({super.key, required this.rating, required this.count, required this.distribution});
  final double rating;
  final int count;
  final List<int> distribution;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final max = distribution.fold<int>(0, (a, b) => b > a ? b : a);
    return Row(
      children: [
        Column(children: [
          Text(rating.toStringAsFixed(1), style: theme.textTheme.displaySmall?.copyWith(fontWeight: FontWeight.w700)),
          RatingStars(value: rating),
          const SizedBox(height: 4),
          Text(S.ratingCount(count), style: theme.textTheme.labelSmall),
        ]),
        const SizedBox(width: 20),
        Expanded(
          child: Column(
            children: [
              for (var star = 5; star >= 1; star--)
                Padding(
                  padding: const EdgeInsets.symmetric(vertical: 1.5),
                  child: Row(children: [
                    SizedBox(width: 14, child: Text('$star', style: theme.textTheme.labelSmall)),
                    const SizedBox(width: 6),
                    Expanded(
                      child: ClipRRect(
                        borderRadius: BorderRadius.circular(4),
                        child: LinearProgressIndicator(
                          minHeight: 8,
                          value: max == 0 ? 0 : distribution[star - 1] / max,
                          backgroundColor: Colors.grey.shade200,
                          color: Colors.amber.shade700,
                        ),
                      ),
                    ),
                  ]),
                ),
            ],
          ),
        ),
      ],
    );
  }
}

/// DD04: viết/sửa/xóa đánh giá của tôi. Trả true khi có thay đổi.
Future<bool> showReviewEditor(BuildContext context, {required String placeId, required String placeName, Review? existing}) async {
  final changed = await showModalBottomSheet<bool>(
    context: context,
    isScrollControlled: true,
    showDragHandle: true,
    builder: (_) => _ReviewEditor(placeId: placeId, placeName: placeName, existing: existing),
  );
  return changed ?? false;
}

class _ReviewEditor extends ConsumerStatefulWidget {
  const _ReviewEditor({required this.placeId, required this.placeName, this.existing});
  final String placeId;
  final String placeName;
  final Review? existing;

  @override
  ConsumerState<_ReviewEditor> createState() => _ReviewEditorState();
}

class _ReviewEditorState extends ConsumerState<_ReviewEditor> {
  late int _rating = widget.existing?.rating ?? 0;
  late final _content = TextEditingController(text: widget.existing?.content ?? '');
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _content.dispose();
    super.dispose();
  }

  Future<void> _save() async {
    if (_rating == 0) {
      setState(() => _error = S.chooseStars);
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await ref.read(placesRepositoryProvider).saveMyReview(widget.placeId, rating: _rating, content: _content.text);
      if (mounted) Navigator.pop(context, true);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.fieldError('content') ?? e.fieldError('rating') ?? e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _delete() async {
    final ok = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        content: const Text(S.deleteReviewConfirm),
        actions: [
          TextButton(onPressed: () => Navigator.pop(context, false), child: const Text(S.cancel)),
          TextButton(onPressed: () => Navigator.pop(context, true), child: const Text(S.delete)),
        ],
      ),
    );
    if (ok != true) return;
    setState(() => _busy = true);
    try {
      await ref.read(placesRepositoryProvider).deleteMyReview(widget.placeId);
      if (mounted) Navigator.pop(context, true);
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: EdgeInsets.fromLTRB(20, 0, 20, MediaQuery.viewInsetsOf(context).bottom + 20),
      child: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Text(widget.existing == null ? S.writeReview : S.editReview,
              textAlign: TextAlign.center, style: Theme.of(context).textTheme.titleLarge),
          Text(widget.placeName, textAlign: TextAlign.center, style: Theme.of(context).textTheme.bodySmall),
          const SizedBox(height: 8),
          StarPicker(value: _rating, onChanged: (v) => setState(() => _rating = v)),
          const SizedBox(height: 8),
          TextField(
            key: const Key('review_content'),
            controller: _content,
            maxLines: 5,
            maxLength: 2000,
            decoration: const InputDecoration(hintText: S.reviewHint),
          ),
          if (_error != null) Text(_error!, style: const TextStyle(color: TourVColors.danger)),
          const SizedBox(height: 8),
          FilledButton(
            key: const Key('review_save'),
            onPressed: _busy ? null : _save,
            child: _busy
                ? const SizedBox(width: 20, height: 20, child: CircularProgressIndicator(strokeWidth: 2, color: Colors.white))
                : const Text(S.save),
          ),
          if (widget.existing != null)
            TextButton(
              onPressed: _busy ? null : _delete,
              style: TextButton.styleFrom(foregroundColor: TourVColors.danger),
              child: const Text(S.delete),
            ),
        ],
      ),
    );
  }
}
