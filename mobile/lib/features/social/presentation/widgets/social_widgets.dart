import 'dart:async';

import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:share_plus/share_plus.dart';

import '../../../../core/api/api_exception.dart';
import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/media/media_url.dart';
import '../../../../core/theme/app_theme.dart';
import '../../../auth/presentation/providers/auth_controller.dart';
import '../../../auth/presentation/widgets/require_login.dart';
import '../../../places/data/places_repository.dart';
import '../../../places/domain/place_models.dart' show PlaceFilter, PlaceSummary;
import '../../../places/presentation/widgets/place_widgets.dart';
import '../../data/social_repository.dart';
import '../../domain/social_models.dart';
import 'post_video.dart';
import 'reaction_widgets.dart';

class UserAvatar extends StatelessWidget {
  const UserAvatar({super.key, required this.name, this.url, this.radius = 20});
  final String name;
  final String? url;
  final double radius;

  @override
  Widget build(BuildContext context) => CircleAvatar(
        radius: radius,
        backgroundColor: TourVColors.field,
        backgroundImage: url == null ? null : NetworkImage(mediaUrl(url!)),
        child: url == null
            ? Text(name.isEmpty ? '?' : name.characters.first.toUpperCase(),
                style: TextStyle(color: TourVColors.primary, fontSize: radius * 0.8, fontWeight: FontWeight.w600))
            : null,
      );
}

String timeLabel(DateTime utc) {
  final d = DateTime.now().toUtc().difference(utc);
  final short = S.timeAgo(d);
  if (short.isNotEmpty) return short;
  final l = utc.toLocal();
  return '${l.day}/${l.month}/${l.year}';
}

IconData visibilityIcon(Audience v) => switch (v) {
      Audience.public => Icons.public,
      Audience.followers => Icons.group_outlined,
      Audience.private => Icons.lock_outline,
    };

String visibilityLabel(Audience v) => switch (v) {
      Audience.public => S.visibilityPublic,
      Audience.followers => S.visibilityFollowers,
      Audience.private => S.visibilityPrivate,
    };

/// Mở bảng chia sẻ của điện thoại (Zalo, Messenger, tin nhắn…). Thay được trong test.
final shareTextProvider = Provider<Future<void> Function(String text, String subject)>(
  (ref) => (text, subject) async {
    await SharePlus.instance.share(ShareParams(text: text, subject: subject));
  },
);

/// Biểu tượng theo mã OpenWeather ("01d" nắng, "02n" ít mây ban đêm, "10d" mưa…), không cần tải ảnh.
IconData weatherIconData(String code) {
  final night = code.endsWith('n');
  return switch (code.length >= 2 ? code.substring(0, 2) : code) {
    '01' => night ? Icons.nightlight_round : Icons.wb_sunny,
    '02' => night ? Icons.nights_stay_outlined : Icons.wb_cloudy_outlined,
    '03' || '04' => Icons.cloud_outlined,
    '09' || '10' => Icons.water_drop_outlined,
    '11' => Icons.thunderstorm_outlined,
    '13' => Icons.ac_unit,
    '50' => Icons.foggy,
    _ => Icons.wb_cloudy_outlined,
  };
}

Color weatherColor(String code) => switch (code.length >= 2 ? code.substring(0, 2) : code) {
      '01' => code.endsWith('n') ? Colors.indigo : Colors.orange.shade700,
      '02' => code.endsWith('n') ? Colors.indigo : Colors.amber.shade800,
      '09' || '10' => Colors.blue.shade600,
      '11' => Colors.deepPurple,
      '13' => Colors.lightBlue,
      _ => Colors.blueGrey,
    };

/// Thẻ thời tiết của bài viết: biểu tượng + nhiệt độ; giữ nhấn để xem mô tả.
class PostWeatherChip extends StatelessWidget {
  const PostWeatherChip({super.key, required this.weather});
  final PostWeather weather;

  @override
  Widget build(BuildContext context) => Tooltip(
        message: S.weatherTagTooltip(weather.temperatureLabel, weather.description),
        child: Chip(
          key: const Key('post_weather'),
          visualDensity: VisualDensity.compact,
          avatar: Icon(weatherIconData(weather.icon), size: 18, color: weatherColor(weather.icon)),
          label: Text(weather.temperatureLabel),
        ),
      );
}

/// Sửa bài viết: nội dung, chế độ hiển thị, giữ hay gỡ thẻ thời tiết.
class _EditPostSheet extends StatefulWidget {
  const _EditPostSheet({required this.post});
  final Post post;

  @override
  State<_EditPostSheet> createState() => _EditPostSheetState();
}

class _EditPostSheetState extends State<_EditPostSheet> {
  late final _content = TextEditingController(text: widget.post.content);
  late Audience _visibility = widget.post.visibility;
  bool _keepWeather = true;

  @override
  void dispose() {
    _content.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final weather = widget.post.weather;
    return Padding(
      padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(context).bottom),
      child: SingleChildScrollView(
        padding: const EdgeInsets.fromLTRB(16, 16, 16, 12),
        child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          Text(S.editPost, style: Theme.of(context).textTheme.titleMedium),
          const SizedBox(height: 12),
          TextField(
            key: const Key('edit_post_content'),
            controller: _content,
            minLines: 3,
            maxLines: 8,
            maxLength: 5000,
            decoration: const InputDecoration(hintText: S.postHint),
          ),
          SegmentedButton<Audience>(
            segments: [
              for (final v in Audience.values) ButtonSegment(value: v, icon: Icon(visibilityIcon(v)), label: Text(visibilityLabel(v))),
            ],
            selected: {_visibility},
            onSelectionChanged: (s) => setState(() => _visibility = s.first),
          ),
          if (weather != null)
            SwitchListTile(
              key: const Key('edit_post_keep_weather'),
              contentPadding: EdgeInsets.zero,
              secondary: Icon(weatherIconData(weather.icon), color: weatherColor(weather.icon)),
              title: Text(S.keepWeatherTag('${weather.temperatureLabel}, ${weather.description}')),
              value: _keepWeather,
              onChanged: (v) => setState(() => _keepWeather = v),
            ),
          Padding(
            padding: const EdgeInsets.only(top: 8),
            child: Text(S.editPostNote, style: Theme.of(context).textTheme.bodySmall),
          ),
          const SizedBox(height: 8),
          Row(mainAxisAlignment: MainAxisAlignment.end, children: [
            TextButton(onPressed: () => Navigator.pop(context), child: const Text(S.cancel)),
            const SizedBox(width: 8),
            FilledButton(
              key: const Key('edit_post_save'),
              style: TourVTheme.compactFilled,
              onPressed: () => Navigator.pop(context, (content: _content.text.trim(), visibility: _visibility, keepWeather: _keepWeather)),
              child: const Text(S.save),
            ),
          ]),
        ]),
      ),
    );
  }
}

/// Bài viết trong bảng tin. [onChanged] nhận bài sau khi thả cảm xúc/chia sẻ, [onDeleted] khi tác giả xóa,
/// [onUnshared] khi người đăng lại gỡ bài đăng lại của mình.
class PostCard extends ConsumerStatefulWidget {
  const PostCard({super.key, required this.post, this.sharedBy, this.onChanged, this.onDeleted, this.onUnshared, this.openOnTap = true});
  final Post post;
  final SharedBy? sharedBy;
  final ValueChanged<Post>? onChanged;
  final VoidCallback? onDeleted;
  final VoidCallback? onUnshared;
  final bool openOnTap;

  @override
  ConsumerState<PostCard> createState() => _PostCardState();
}

class _PostCardState extends ConsumerState<PostCard> {
  bool _busy = false;

  Post get post => widget.post;

  Future<void> _run(Future<void> Function() action) async {
    if (_busy) return;
    setState(() => _busy = true);
    try {
      await action();
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  /// XH03: thả, đổi hoặc bỏ ([reaction] null) cảm xúc. Hiện ngay rồi lấy số liệu từ máy chủ; lỗi thì trả lại như cũ.
  Future<void> _react(Reaction? reaction) async {
    if (_busy || reaction == post.myReaction) return;
    if (!await ensureSignedIn(context, ref)) return;
    final before = post;
    widget.onChanged?.call(before.reacted(reaction));
    await _run(() async {
      final repo = ref.read(socialRepositoryProvider);
      try {
        final updated = reaction == null ? await repo.unreact(before.id) : await repo.react(before.id, reaction);
        widget.onChanged?.call(updated);
      } on ApiException {
        widget.onChanged?.call(before);
        rethrow;
      }
    });
  }

  /// Lưu / bỏ lưu bài viết. Hiện ngay, lỗi thì trả lại như cũ.
  Future<void> _toggleSave() async {
    if (_busy) return;
    if (!await ensureSignedIn(context, ref)) return;
    final before = post;
    final save = !before.savedByMe;
    widget.onChanged?.call(before.copyWith(savedByMe: save));
    await _run(() async {
      final repo = ref.read(socialRepositoryProvider);
      try {
        if (save) {
          widget.onChanged?.call(await repo.savePost(before.id));
        } else {
          await repo.unsavePost(before.id);
        }
      } on ApiException {
        widget.onChanged?.call(before);
        rethrow;
      }
      if (!mounted) return;
      final router = GoRouter.maybeOf(context);
      ScaffoldMessenger.of(context)
        ..hideCurrentSnackBar()
        ..showSnackBar(SnackBar(
          content: Text(save ? S.postSaved : S.postUnsaved),
          action: save && router != null ? SnackBarAction(label: S.view, onPressed: () => router.push('/saved-posts')) : null,
        ));
    });
  }

  Future<void> _share() async {
    if (!await ensureSignedIn(context, ref) || !mounted) return;
    final controller = TextEditingController();
    final ok = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text(S.repost),
        content: TextField(controller: controller, maxLength: 1000, decoration: const InputDecoration(hintText: S.shareHint)),
        actions: [
          TextButton(onPressed: () => Navigator.pop(context, false), child: const Text(S.cancel)),
          FilledButton(onPressed: () => Navigator.pop(context, true), child: const Text(S.repost)),
        ],
      ),
    );
    if (ok != true) return;
    await _run(() async {
      final updated = await ref.read(socialRepositoryProvider).share(post.id, controller.text.trim().isEmpty ? null : controller.text.trim());
      widget.onChanged?.call(updated);
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text(S.shared)));
    });
  }

  /// Chia sẻ ra ngoài TourV (bảng chia sẻ của điện thoại). Chỉ bài công khai.
  Future<void> _shareOutside() async {
    if (post.visibility != Audience.public) {
      ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text(S.shareOnlyPublic)));
      return;
    }
    final w = post.weather;
    final text = S.sharePostText(
      author: post.author.fullName,
      content: post.content,
      places: [for (final p in post.places) p.name],
      weather: w == null ? null : '${w.temperatureLabel}, ${w.description}',
      imageUrl: post.images.isEmpty ? null : post.images.first.url,
    );
    await ref.read(shareTextProvider)(text, S.sharePostSubject(post.author.fullName));
  }

  /// Đổi chế độ hiển thị (Ẩn bài viết = Chỉ mình tôi). [undoTo]: chế độ cũ để hoàn tác.
  Future<void> _setVisibility(Audience visibility, {String? message, Audience? undoTo}) async {
    if (visibility == post.visibility) return;
    await _run(() async {
      final updated = await ref.read(socialRepositoryProvider).updatePost(post.id, content: post.content, visibility: visibility);
      widget.onChanged?.call(updated);
      if (!mounted) return;
      ScaffoldMessenger.of(context)
        ..hideCurrentSnackBar()
        ..showSnackBar(SnackBar(
          content: Text(message ?? S.postAudienceChanged(visibilityLabel(visibility))),
          action: undoTo == null ? null : SnackBarAction(label: S.undo, onPressed: () => _setVisibility(undoTo)),
        ));
    });
  }

  Future<void> _chooseVisibility() async {
    final picked = await showModalBottomSheet<Audience>(
      context: context,
      builder: (context) => SafeArea(
        child: Column(mainAxisSize: MainAxisSize.min, children: [
          const ListTile(title: Text(S.postAudienceTitle)),
          for (final v in Audience.values)
            ListTile(
              key: Key('audience_${v.name}'),
              leading: Icon(visibilityIcon(v)),
              title: Text(visibilityLabel(v)),
              subtitle: v == Audience.private ? const Text(S.hidePostHint) : null,
              trailing: v == post.visibility ? const Icon(Icons.check, color: TourVColors.primary) : null,
              onTap: () => Navigator.pop(context, v),
            ),
        ]),
      ),
    );
    if (picked != null) await _setVisibility(picked, undoTo: post.visibility);
  }

  Future<void> _edit() async {
    final result = await showModalBottomSheet<({String content, Audience visibility, bool keepWeather})>(
      context: context,
      isScrollControlled: true,
      builder: (_) => _EditPostSheet(post: post),
    );
    if (result == null) return;
    await _run(() async {
      final updated = await ref
          .read(socialRepositoryProvider)
          .updatePost(post.id, content: result.content, visibility: result.visibility, keepWeather: result.keepWeather);
      widget.onChanged?.call(updated);
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text(S.postUpdated)));
    });
  }

  Future<void> _unshare() async {
    final ok = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        content: const Text(S.removeRepostConfirm),
        actions: [
          TextButton(onPressed: () => Navigator.pop(context, false), child: const Text(S.cancel)),
          TextButton(onPressed: () => Navigator.pop(context, true), child: const Text(S.removeRepost)),
        ],
      ),
    );
    if (ok != true) return;
    await _run(() async {
      await ref.read(socialRepositoryProvider).deleteShare(widget.sharedBy!.shareId);
      widget.onUnshared?.call();
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text(S.repostRemoved)));
    });
  }

  Future<void> _delete() async {
    final ok = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        content: const Text(S.deletePostConfirm),
        actions: [
          TextButton(onPressed: () => Navigator.pop(context, false), child: const Text(S.cancel)),
          TextButton(onPressed: () => Navigator.pop(context, true), child: const Text(S.delete)),
        ],
      ),
    );
    if (ok != true) return;
    await _run(() async {
      await ref.read(socialRepositoryProvider).deletePost(post.id);
      widget.onDeleted?.call();
    });
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    // Only a repost needs the signed-in user (to offer "Gỡ bài đăng lại" on my own reposts).
    final sharedBy = widget.sharedBy;
    final sharedByMe = sharedBy != null && sharedBy.user.id == ref.watch(authControllerProvider.select((a) => a.value?.user?.id));
    return Card(
      margin: const EdgeInsets.symmetric(vertical: 6),
      elevation: 0,
      shape: const RoundedRectangleBorder(),
      color: Colors.white,
      child: InkWell(
        onTap: widget.openOnTap ? () => context.push('/posts/${post.id}') : null,
        child: Padding(
          padding: const EdgeInsets.symmetric(vertical: 10),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              if (widget.sharedBy != null)
                Padding(
                  padding: const EdgeInsets.fromLTRB(16, 0, 16, 8),
                  child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                    Row(children: [
                      const Icon(Icons.repeat, size: 16, color: Colors.grey),
                      const SizedBox(width: 6),
                      Text(S.sharedBy(widget.sharedBy!.user.fullName), style: theme.textTheme.labelMedium?.copyWith(color: Colors.grey.shade700)),
                    ]),
                    if (widget.sharedBy!.content != null) Text(widget.sharedBy!.content!),
                  ]),
                ),
              ListTile(
                leading: GestureDetector(
                  onTap: () => context.push('/users/${post.author.id}'),
                  child: UserAvatar(name: post.author.fullName, url: post.author.avatarUrl),
                ),
                title: Text(post.author.fullName, style: const TextStyle(fontWeight: FontWeight.w600)),
                subtitle: Row(children: [
                  Text(timeLabel(post.createdAt)),
                  const SizedBox(width: 6),
                  Icon(visibilityIcon(post.visibility), size: 14),
                ]),
                trailing: PopupMenuButton<String>(
                  onSelected: (v) async {
                    if (v == 'delete') await _delete();
                    if (v == 'unshare') await _unshare();
                    if (v == 'edit') await _edit();
                    if (v == 'audience') await _chooseVisibility();
                    if (v == 'hide') await _setVisibility(Audience.private, message: S.postHidden, undoTo: post.visibility);
                    if (v == 'unhide') await _setVisibility(Audience.public, message: S.postUnhidden, undoTo: post.visibility);
                    if (v == 'ask_ai' && context.mounted && await ensureSignedIn(context, ref) && context.mounted) {
                      final q = S.askAboutPlaces([for (final p in post.places) p.name]);
                      await context.push(Uri(path: '/chatbot', queryParameters: {'q': q}).toString());
                    }
                    if (v == 'report' && context.mounted && await ensureSignedIn(context, ref) && context.mounted) {
                      await showReportSheet(context, targetType: 'post', targetId: post.id);
                    }
                  },
                  itemBuilder: (_) => [
                    if (post.places.isNotEmpty)
                      const PopupMenuItem(
                        value: 'ask_ai',
                        child: ListTile(leading: Icon(Icons.support_agent), title: Text(S.askAssistant), contentPadding: EdgeInsets.zero),
                      ),
                    if (sharedByMe) const PopupMenuItem(value: 'unshare', child: Text(S.removeRepost)),
                    if (post.isMine) ...[
                      const PopupMenuItem(
                        value: 'edit',
                        child: ListTile(leading: Icon(Icons.edit_outlined), title: Text(S.editPost), contentPadding: EdgeInsets.zero),
                      ),
                      PopupMenuItem(
                        value: 'audience',
                        child: ListTile(
                          leading: Icon(visibilityIcon(post.visibility)),
                          title: Text(S.postAudience(visibilityLabel(post.visibility))),
                          contentPadding: EdgeInsets.zero,
                        ),
                      ),
                      if (post.visibility != Audience.private)
                        const PopupMenuItem(
                          value: 'hide',
                          child: ListTile(
                            leading: Icon(Icons.visibility_off_outlined),
                            title: Text(S.hidePost),
                            subtitle: Text(S.hidePostHint),
                            contentPadding: EdgeInsets.zero,
                          ),
                        )
                      else
                        const PopupMenuItem(
                          value: 'unhide',
                          child: ListTile(
                            leading: Icon(Icons.visibility_outlined),
                            title: Text(S.unhidePost),
                            subtitle: Text(S.unhidePostHint),
                            contentPadding: EdgeInsets.zero,
                          ),
                        ),
                      const PopupMenuItem(
                        value: 'delete',
                        child: ListTile(leading: Icon(Icons.delete_outline), title: Text(S.deletePost), contentPadding: EdgeInsets.zero),
                      ),
                    ],
                    if (!post.isMine) const PopupMenuItem(value: 'report', child: Text(S.report)),
                  ],
                ),
              ),
              if (post.places.isNotEmpty || post.weather != null)
                Padding(
                  padding: const EdgeInsets.symmetric(horizontal: 16),
                  child: Wrap(spacing: 6, runSpacing: 4, crossAxisAlignment: WrapCrossAlignment.center, children: [
                    for (final p in post.places)
                      ActionChip(
                        visualDensity: VisualDensity.compact,
                        avatar: const Icon(Icons.place, size: 16, color: TourVColors.primary),
                        label: Text(p.name),
                        onPressed: () => context.push('/places/${p.id}'),
                      ),
                    if (post.weather case final w?) PostWeatherChip(weather: w),
                  ]),
                ),
              if (post.content.isNotEmpty)
                Padding(
                  padding: const EdgeInsets.fromLTRB(16, 8, 16, 8),
                  child: _RichContent(text: post.content),
                ),
              // ST06: lịch trình công khai được chia sẻ
              if (post.itinerary case final it?)
                Padding(
                  padding: const EdgeInsets.fromLTRB(16, 0, 16, 8),
                  child: ActionChip(
                    key: const Key('post_itinerary'),
                    avatar: const Icon(Icons.route_outlined, size: 18, color: TourVColors.primary),
                    label: Text('${it.title} · ${S.daysAndPlaces(it.dayCount, it.placeCount)}'),
                    onPressed: () async {
                      if (await ensureSignedIn(context, ref) && context.mounted) context.push('/itineraries/${it.id}');
                    },
                  ),
                ),
              if (post.video != null) PostVideoView(key: ValueKey(post.video!.url), video: post.video!),
              if (post.images.isNotEmpty) _Images(images: post.images),
              if (post.likeCount > 0)
                Padding(
                  padding: const EdgeInsets.fromLTRB(16, 8, 16, 0),
                  child: Align(
                    alignment: Alignment.centerLeft,
                    child: ReactionSummary(key: const Key('reaction_summary'), top: post.topReactions, total: post.likeCount),
                  ),
                ),
              Padding(
                padding: const EdgeInsets.symmetric(horizontal: 8),
                // Thích · bình luận · Đăng lại · Chia sẻ thu nhỏ một chút khi hàng quá hẹp (máy nhỏ, chữ lớn) thay vì tràn.
                child: Row(children: [
                  Expanded(
                    child: FittedBox(
                      fit: BoxFit.scaleDown,
                      alignment: Alignment.centerLeft,
                      child: Row(mainAxisSize: MainAxisSize.min, children: [
                        ReactionButton(reaction: post.myReaction, onChanged: _react),
                        TextButton.icon(
                          onPressed: () => context.push('/posts/${post.id}'),
                          icon: Icon(Icons.chat_bubble_outline, color: Colors.grey.shade700),
                          label: Text('${post.commentCount}'),
                        ),
                        if (!post.isMine && post.visibility == Audience.public)
                          Tooltip(
                            message: S.repost,
                            child: TextButton.icon(
                              key: const Key('repost_post'),
                              onPressed: _share,
                              icon: Icon(Icons.repeat, color: Colors.grey.shade700),
                              label: Text('${post.shareCount}'),
                            ),
                          ),
                        // Chia sẻ ra ngoài (Zalo, Messenger…), bên phải nút Đăng lại. Chỉ bài công khai.
                        if (post.visibility == Audience.public)
                          Tooltip(
                            message: S.shareOutside,
                            child: TextButton.icon(
                              key: const Key('share_post'),
                              onPressed: _shareOutside,
                              icon: Icon(Icons.share_outlined, color: Colors.grey.shade700),
                              label: Text(S.share, style: TextStyle(color: Colors.grey.shade800)),
                            ),
                          ),
                      ]),
                    ),
                  ),
                  IconButton(
                    key: const Key('save_post'),
                    tooltip: post.savedByMe ? S.unsavePost : S.savePost,
                    onPressed: _toggleSave,
                    icon: Icon(post.savedByMe ? Icons.bookmark : Icons.bookmark_border,
                        color: post.savedByMe ? TourVColors.primary : Colors.grey.shade700),
                  ),
                ]),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

/// Nội dung bài viết: #hashtag bấm được.
class _RichContent extends StatelessWidget {
  const _RichContent({required this.text});
  final String text;

  @override
  Widget build(BuildContext context) {
    final spans = <InlineSpan>[];
    final regex = RegExp(r'#[\p{L}\p{M}\p{N}_]+', unicode: true);
    var last = 0;
    for (final m in regex.allMatches(text)) {
      if (m.start > last) spans.add(TextSpan(text: text.substring(last, m.start)));
      final tag = m.group(0)!;
      spans.add(WidgetSpan(
        alignment: PlaceholderAlignment.baseline,
        baseline: TextBaseline.alphabetic,
        child: GestureDetector(
          onTap: () => context.push('/hashtags/${Uri.encodeComponent(tag.substring(1))}'),
          child: Text(tag, style: const TextStyle(color: TourVColors.primary, fontWeight: FontWeight.w600)),
        ),
      ));
      last = m.end;
    }
    if (last < text.length) spans.add(TextSpan(text: text.substring(last)));
    return Text.rich(TextSpan(children: spans, style: DefaultTextStyle.of(context).style));
  }
}

class _Images extends StatefulWidget {
  const _Images({required this.images});
  final List<PostImage> images;

  @override
  State<_Images> createState() => _ImagesState();
}

class _ImagesState extends State<_Images> {
  int _index = 0;

  @override
  Widget build(BuildContext context) {
    final first = widget.images.first;
    final ratio = first.width > 0 && first.height > 0 ? (first.width / first.height).clamp(0.8, 1.9) : 4 / 3;
    return Column(children: [
      AspectRatio(
        aspectRatio: ratio.toDouble(),
        child: PageView(
          onPageChanged: (i) => setState(() => _index = i),
          children: [for (final img in widget.images) PlaceImageView(url: mediaUrl(img.url))],
        ),
      ),
      if (widget.images.length > 1)
        Padding(
          padding: const EdgeInsets.only(top: 6),
          child: Row(mainAxisAlignment: MainAxisAlignment.center, children: [
            for (var i = 0; i < widget.images.length; i++)
              Container(
                width: 6,
                height: 6,
                margin: const EdgeInsets.symmetric(horizontal: 2),
                decoration: BoxDecoration(shape: BoxShape.circle, color: i == _index ? TourVColors.primary : Colors.grey.shade300),
              ),
          ]),
        ),
    ]);
  }
}

/// XH06: báo cáo bài viết, bình luận, người dùng, đánh giá.
Future<void> showReportSheet(BuildContext context, {required String targetType, required String targetId}) =>
    showModalBottomSheet(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => _ReportSheet(targetType: targetType, targetId: targetId),
    );

class _ReportSheet extends ConsumerStatefulWidget {
  const _ReportSheet({required this.targetType, required this.targetId});
  final String targetType;
  final String targetId;

  @override
  ConsumerState<_ReportSheet> createState() => _ReportSheetState();
}

class _ReportSheetState extends ConsumerState<_ReportSheet> {
  int _reason = 0;
  final _details = TextEditingController();
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _details.dispose();
    super.dispose();
  }

  Future<void> _send() async {
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await ref.read(socialRepositoryProvider).report(
          targetType: widget.targetType, targetId: widget.targetId, reason: _reason, details: _details.text.trim());
      if (!mounted) return;
      Navigator.pop(context);
      ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text(S.reportSent)));
    } on ApiException catch (e) {
      if (mounted) setState(() => _error = e.fieldError('details') ?? e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => Padding(
        padding: EdgeInsets.fromLTRB(16, 0, 16, MediaQuery.viewInsetsOf(context).bottom + 16),
        child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          Text(S.report, style: Theme.of(context).textTheme.titleLarge, textAlign: TextAlign.center),
          const SizedBox(height: 8),
          RadioGroup<int>(
            groupValue: _reason,
            onChanged: (v) => setState(() => _reason = v ?? 0),
            child: Column(children: [
              for (var i = 0; i < S.reportReasons.length; i++) RadioListTile<int>(value: i, title: Text(S.reportReasons[i])),
            ]),
          ),
          TextField(controller: _details, maxLength: 1000, maxLines: 3, decoration: const InputDecoration(labelText: S.reportDetails)),
          if (_error != null) Text(_error!, style: const TextStyle(color: TourVColors.danger)),
          FilledButton(onPressed: _busy ? null : _send, child: const Text(S.report)),
        ]),
      );
}

/// Chọn địa điểm đã duyệt để gắn vào bài viết (XH01: bắt buộc ít nhất 1).
Future<PlaceSummary?> pickPlace(BuildContext context) => showModalBottomSheet<PlaceSummary>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (_) => const _PlacePicker(),
    );

class _PlacePicker extends ConsumerStatefulWidget {
  const _PlacePicker();
  @override
  ConsumerState<_PlacePicker> createState() => _PlacePickerState();
}

class _PlacePickerState extends ConsumerState<_PlacePicker> {
  Timer? _debounce;
  List<PlaceSummary> _results = const [];
  bool _loading = false;

  @override
  void initState() {
    super.initState();
    _search('');
  }

  @override
  void dispose() {
    _debounce?.cancel();
    super.dispose();
  }

  void _onChanged(String q) {
    _debounce?.cancel();
    _debounce = Timer(const Duration(milliseconds: 350), () => _search(q));
  }

  Future<void> _search(String q) async {
    setState(() => _loading = true);
    try {
      final page = await ref.read(placesRepositoryProvider).search(PlaceFilter(q: q), size: 30);
      if (mounted) setState(() => _results = page.items);
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  @override
  Widget build(BuildContext context) => SizedBox(
        height: MediaQuery.sizeOf(context).height * 0.75,
        child: Column(children: [
          Padding(
            padding: const EdgeInsets.symmetric(horizontal: 16),
            child: TextField(
              autofocus: true,
              onChanged: _onChanged,
              decoration: const InputDecoration(hintText: S.searchPlaces, prefixIcon: Icon(Icons.search)),
            ),
          ),
          if (_loading) const LinearProgressIndicator(minHeight: 2),
          Expanded(
            child: ListView.builder(
              itemCount: _results.length,
              itemBuilder: (context, i) {
                final p = _results[i];
                return ListTile(
                  leading: const Icon(Icons.place_outlined, color: TourVColors.primary),
                  title: Text(p.name),
                  subtitle: Text([p.categoryName, if (p.provinceName != null) p.provinceName!].join(' · ')),
                  onTap: () => Navigator.pop(context, p),
                );
              },
            ),
          ),
        ]),
      );
}
