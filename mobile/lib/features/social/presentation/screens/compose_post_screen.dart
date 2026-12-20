import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:image_picker/image_picker.dart';

import '../../../../core/api/api_exception.dart';
import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/media/media_url.dart';
import '../../../../core/theme/app_theme.dart';
import '../../../places/domain/place_models.dart' show PlaceSummary;
import '../../../places/presentation/providers/places_providers.dart' show placeWeatherProvider;
import '../../data/social_repository.dart';
import '../../domain/social_models.dart';
import '../providers/social_providers.dart';
import '../widgets/post_suggestion_sheet.dart';
import '../widgets/post_video.dart';
import '../widgets/social_widgets.dart';

/// Mở màn hình đăng bài với sẵn địa điểm và (ST06) lịch trình muốn chia sẻ.
class ComposeArgs {
  const ComposeArgs({this.places = const [], this.itineraryId, this.itineraryTitle});
  final List<PlaceSummary> places;
  final String? itineraryId;
  final String? itineraryTitle;
}

/// XH01: đăng bài gắn ≥ 1 địa điểm đã duyệt, tối đa 10 ảnh (EXIF/GPS bị xóa ở máy chủ).
class ComposePostScreen extends ConsumerStatefulWidget {
  const ComposePostScreen({super.key, this.initialPlace, this.args});
  final PlaceSummary? initialPlace;
  final ComposeArgs? args;

  @override
  ConsumerState<ComposePostScreen> createState() => _ComposePostScreenState();
}

class _ComposePostScreenState extends ConsumerState<ComposePostScreen> {
  static const maxImages = 10;
  final _content = TextEditingController();
  final _places = <PlaceSummary>[];
  final _images = <UploadedImage>[];
  Audience? _visibility;
  bool _uploading = false;
  bool _posting = false;
  bool _aiWriting = false;
  /// Thẻ thời tiết (không bắt buộc): máy chủ lấy thời tiết hiện tại ở địa điểm đầu tiên khi đăng.
  bool _addWeather = false;

  /// XH08: một video ≤ 60 giây; [_videoProgress] khác null khi đang tải lên.
  PostVideo? _video;
  double? _videoProgress;

  /// ST06: lịch trình công khai gắn vào bài.
  String? _itineraryId;

  @override
  void initState() {
    super.initState();
    if (widget.initialPlace != null) _places.add(widget.initialPlace!);
    for (final p in widget.args?.places ?? const <PlaceSummary>[]) {
      if (_places.length < 10 && _places.every((x) => x.id != p.id)) _places.add(p);
    }
    _itineraryId = widget.args?.itineraryId;
    // Chế độ hiển thị mặc định lấy từ cài đặt quyền riêng tư (TK05).
    ref.read(myProfileProvider.future).then((p) {
      if (mounted && _visibility == null) setState(() => _visibility = p.privacy.defaultPost);
    }).catchError((_) {});
  }

  @override
  void dispose() {
    _content.dispose();
    super.dispose();
  }

  Future<void> _addPlace() async {
    final p = await pickPlace(context);
    if (p != null && _places.every((x) => x.id != p.id) && _places.length < 10) setState(() => _places.add(p));
  }

  Future<void> _addImages() async {
    final picked = await ImagePicker().pickMultiImage(limit: maxImages - _images.length, maxWidth: 2048, imageQuality: 90);
    if (picked.isEmpty) return;
    setState(() => _uploading = true);
    try {
      for (final file in picked.take(maxImages - _images.length)) {
        final uploaded = await ref.read(socialRepositoryProvider).uploadImage(file.path);
        if (mounted) setState(() => _images.add(uploaded));
      }
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    } finally {
      if (mounted) setState(() => _uploading = false);
    }
  }

  /// XH08: chọn video, kiểm tra thời lượng trên máy (đỡ tải lên vô ích), rồi tải lên; máy chủ kiểm tra lại và xóa vị trí GPS.
  Future<void> _addVideo() async {
    final picked = await ImagePicker().pickVideo(source: ImageSource.gallery, maxDuration: const Duration(seconds: 60));
    if (picked == null || !mounted) return;
    final duration = await localVideoDuration(picked.path);
    if (!mounted) return;
    if (duration != null && duration > const Duration(milliseconds: 60500)) {
      ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text(S.videoTooLongLocal)));
      return;
    }
    setState(() => _videoProgress = 0);
    try {
      final video = await ref.read(socialRepositoryProvider).uploadVideo(picked.path,
          onProgress: (p) {
            if (mounted) setState(() => _videoProgress = p);
          });
      if (mounted) setState(() => _video = video);
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.fieldError('file') ?? e.message)));
    } finally {
      if (mounted) setState(() => _videoProgress = null);
    }
  }

  /// AI03: AI gợi ý từ địa điểm đã gắn và nội dung đang viết; người dùng xem, bỏ bớt hashtag rồi mới đưa vào ô soạn.
  Future<void> _aiWrite() async {
    if (_places.isEmpty) {
      ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text(S.aiWriteNeedsPlace)));
      return;
    }
    setState(() => _aiWriting = true);
    try {
      final draft = _content.text.trim();
      final ids = _places.map((p) => p.id).toList();
      final repo = ref.read(socialRepositoryProvider);
      final preview = await repo.previewPost(placeIds: ids, draft: draft.isEmpty ? null : draft);
      if (!mounted) return;
      final approved = await showDialog<bool>(
        context: context,
        builder: (dialog) => AlertDialog(
          title: const Text('Gửi nội dung cho Google Gemini?'),
          content: SingleChildScrollView(child: Column(mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start, children: [
              const Text('Đây là nội dung TourV sẽ gửi để tạo gợi ý. Nếu còn tên riêng hoặc chi tiết nhạy cảm, hãy quay lại sửa bản nháp.'),
              const SizedBox(height: 12),
              SelectableText(preview),
            ])),
          actions: [
            TextButton(onPressed: () => Navigator.pop(dialog, false), child: const Text('Quay lại soạn')),
            FilledButton(key: const Key('approve_gemini'), onPressed: () => Navigator.pop(dialog, true),
              child: const Text('Đồng ý gửi')),
          ],
        ),
      );
      if (approved != true || !mounted) return;
      final suggestion = await repo.suggestPost(placeIds: ids, draft: draft.isEmpty ? null : draft, approvedContent: preview);
      if (!mounted) return;
      final text = await showModalBottomSheet<String>(
        context: context,
        showDragHandle: true,
        isScrollControlled: true,
        builder: (_) => PostSuggestionSheet(suggestion: suggestion),
      );
      if (text != null && mounted) {
        setState(() => _content.text = text.length > 5000 ? text.substring(0, 5000) : text);
      }
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.fieldError('draft') ?? e.message)));
    } finally {
      if (mounted) setState(() => _aiWriting = false);
    }
  }

  Future<void> _submit() async {
    if (_places.isEmpty) {
      ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text(S.tagPlacesRequired)));
      return;
    }
    setState(() => _posting = true);
    try {
      await ref.read(socialRepositoryProvider).createPost(
            content: _content.text.trim(),
            placeIds: _places.map((p) => p.id).toList(),
            images: _images,
            visibility: _visibility ?? Audience.public,
            video: _video,
            itineraryId: _itineraryId,
            addWeather: _addWeather,
          );
      if (!mounted) return;
      ref.invalidate(feedProvider(false));
      ref.invalidate(feedProvider(true));
      ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text(S.posted)));
      context.pop();
    } on ApiException catch (e) {
      if (mounted) {
        final msg = e.fieldError('placeIds') ?? e.fieldError('content') ?? e.fieldError('images') ?? e.message;
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(msg)));
      }
    } finally {
      if (mounted) setState(() => _posting = false);
    }
  }

  /// Thêm thẻ thời tiết: chỉ hiện khi có dự báo cho địa điểm đầu tiên; mặc định không bật.
  Widget _weatherOption(PlaceSummary place) {
    final weather = ref.watch(placeWeatherProvider(place.id)).value;
    if (weather == null) return const SizedBox.shrink();
    final temperature = '${weather.nowTemperature.round()}°C';
    return Padding(
      padding: const EdgeInsets.only(top: 8),
      child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
        FilterChip(
          key: const Key('compose_weather'),
          avatar: Icon(weatherIconData(weather.nowIcon), size: 18, color: weatherColor(weather.nowIcon)),
          label: Text(S.addWeatherTag('$temperature, ${weather.nowDescription}')),
          selected: _addWeather,
          onSelected: _posting ? null : (v) => setState(() => _addWeather = v),
        ),
        Text(S.weatherTagHint(place.name), style: Theme.of(context).textTheme.bodySmall),
      ]),
    );
  }

  @override
  Widget build(BuildContext context) {
    final vis = _visibility ?? Audience.public;
    return Scaffold(
      appBar: AppBar(
        title: const Text(S.newPost),
        actions: [
          Padding(
            padding: const EdgeInsets.only(right: 12),
            child: FilledButton(
              key: const Key('submit_post'),
              style: TourVTheme.compactFilled,
              onPressed: _aiWriting || _posting || _uploading || _videoProgress != null ? null : _submit,
              child: _posting
                  ? const SizedBox(width: 18, height: 18, child: CircularProgressIndicator(strokeWidth: 2, color: Colors.white))
                  : const Text(S.post),
            ),
          ),
        ],
      ),
      body: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          TextField(
            key: const Key('post_content'),
            controller: _content,
            maxLines: 8,
            minLines: 4,
            maxLength: 5000,
            decoration: const InputDecoration(hintText: S.postHint),
          ),
          Align(
            alignment: Alignment.centerLeft,
            child: TextButton.icon(
              key: const Key('ai_write'),
              onPressed: _aiWriting || _posting ? null : _aiWrite,
              icon: _aiWriting
                  ? const SizedBox(width: 16, height: 16, child: CircularProgressIndicator(strokeWidth: 2))
                  : const Icon(Icons.auto_awesome),
              label: Text(_aiWriting ? S.aiWriting : S.aiWrite),
            ),
          ),
          if (_itineraryId != null)
            InputChip(
              key: const Key('shared_itinerary'),
              avatar: const Icon(Icons.route_outlined, size: 18, color: TourVColors.primary),
              label: Text(widget.args?.itineraryTitle ?? S.itineraries),
              onDeleted: () => setState(() => _itineraryId = null),
            ),
          const SizedBox(height: 8),
          Text(S.tagPlaces, style: Theme.of(context).textTheme.titleSmall),
          Wrap(spacing: 6, children: [
            for (final p in _places)
              InputChip(
                avatar: const Icon(Icons.place, size: 16, color: TourVColors.primary),
                label: Text(p.name),
                onDeleted: () => setState(() => _places.remove(p)),
              ),
            ActionChip(avatar: const Icon(Icons.add_location_alt_outlined, size: 18), label: const Text(S.tagPlaces), onPressed: _addPlace),
          ]),
          if (_places.isNotEmpty) _weatherOption(_places.first),
          const SizedBox(height: 16),
          Row(children: [
            Expanded(child: Text(S.photosCount(_images.length, maxImages), style: Theme.of(context).textTheme.titleSmall)),
            TextButton.icon(
              onPressed: _uploading || _images.length >= maxImages ? null : _addImages,
              icon: _uploading
                  ? const SizedBox(width: 16, height: 16, child: CircularProgressIndicator(strokeWidth: 2))
                  : const Icon(Icons.add_photo_alternate_outlined),
              label: Text(_uploading ? S.uploading : S.addPhotos),
            ),
          ]),
          if (_images.isNotEmpty)
            SizedBox(
              height: 96,
              child: ListView.separated(
                scrollDirection: Axis.horizontal,
                itemCount: _images.length,
                separatorBuilder: (_, _) => const SizedBox(width: 8),
                itemBuilder: (context, i) => Stack(children: [
                  ClipRRect(
                    borderRadius: BorderRadius.circular(8),
                    child: Image.network(mediaUrl(_images[i].url), width: 96, height: 96, fit: BoxFit.cover),
                  ),
                  Positioned(
                    right: 0,
                    top: 0,
                    child: IconButton.filledTonal(
                      visualDensity: VisualDensity.compact,
                      icon: const Icon(Icons.close, size: 16),
                      onPressed: () => setState(() => _images.removeAt(i)),
                    ),
                  ),
                ]),
              ),
            ),
          Text(S.exifNote, style: Theme.of(context).textTheme.labelSmall?.copyWith(color: Colors.grey)),
          const SizedBox(height: 8),
          // XH08: một video ngắn
          if (_video == null)
            Align(
              alignment: Alignment.centerLeft,
              child: TextButton.icon(
                key: const Key('add_video'),
                onPressed: _videoProgress != null || _posting ? null : _addVideo,
                icon: _videoProgress != null
                    ? const SizedBox(width: 16, height: 16, child: CircularProgressIndicator(strokeWidth: 2))
                    : const Icon(Icons.video_call_outlined),
                label: Text(_videoProgress != null ? S.uploadingVideo(_videoProgress!) : S.addVideo),
              ),
            )
          else
            Stack(children: [
              ClipRRect(borderRadius: BorderRadius.circular(8), child: PostVideoView(video: _video!)),
              Positioned(
                right: 4,
                top: 4,
                child: IconButton.filledTonal(
                  visualDensity: VisualDensity.compact,
                  icon: const Icon(Icons.close, size: 16),
                  onPressed: () => setState(() => _video = null),
                ),
              ),
            ]),
          Text(S.videoLimit, style: Theme.of(context).textTheme.labelSmall?.copyWith(color: Colors.grey)),
          const SizedBox(height: 16),
          SegmentedButton<Audience>(
            segments: [
              for (final v in Audience.values) ButtonSegment(value: v, icon: Icon(visibilityIcon(v)), label: Text(visibilityLabel(v))),
            ],
            selected: {vis},
            onSelectionChanged: (s) => setState(() => _visibility = s.first),
          ),
        ],
      ),
    );
  }
}
