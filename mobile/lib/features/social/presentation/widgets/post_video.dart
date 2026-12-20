import 'dart:io';

import 'package:material_ui/material_ui.dart';
import 'package:video_player/video_player.dart';

import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/media/media_url.dart';
import '../../domain/social_models.dart';

/// XH08: video của bài viết. Chỉ tải khi người dùng bấm phát (không tự phát trên bảng tin để tiết kiệm dữ liệu).
class PostVideoView extends StatefulWidget {
  const PostVideoView({super.key, required this.video});
  final PostVideo video;

  @override
  State<PostVideoView> createState() => _PostVideoViewState();
}

class _PostVideoViewState extends State<PostVideoView> {
  VideoPlayerController? _controller;
  bool _loading = false;
  bool _failed = false;

  @override
  void dispose() {
    _controller?.dispose();
    super.dispose();
  }

  Future<void> _tap() async {
    final c = _controller;
    if (c != null) {
      if (c.value.isPlaying) {
        await c.pause();
      } else {
        await c.play();
      }
      return;
    }
    setState(() => _loading = true);
    final created = VideoPlayerController.networkUrl(Uri.parse(mediaUrl(widget.video.url)));
    try {
      await created.initialize();
      created.addListener(() {
        if (mounted) setState(() {});
      });
      await created.play();
      if (!mounted) {
        await created.dispose();
        return;
      }
      setState(() => _controller = created);
    } catch (_) {
      await created.dispose();
      if (mounted) setState(() => _failed = true);
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final c = _controller;
    // Portrait videos are shown at most 4:5 high, like the images of a post.
    final ratio = (c?.value.isInitialized ?? false) ? c!.value.aspectRatio : widget.video.aspectRatio;
    return AspectRatio(
      aspectRatio: ratio < 0.8 ? 0.8 : ratio,
      child: GestureDetector(
        onTap: _loading ? null : _tap,
        child: Container(
          color: Colors.black,
          child: Stack(alignment: Alignment.center, children: [
            if (c != null && c.value.isInitialized)
              FittedBox(
                fit: BoxFit.contain,
                child: SizedBox(width: c.value.size.width, height: c.value.size.height, child: VideoPlayer(c)),
              ),
            if (_loading) const CircularProgressIndicator(color: Colors.white),
            if (!_loading && (c == null || !c.value.isPlaying))
              Icon(_failed ? Icons.error_outline : Icons.play_circle_fill, size: 64, color: Colors.white70),
            if (_failed)
              const Positioned(bottom: 12, child: Text(S.videoUnavailable, style: TextStyle(color: Colors.white70))),
            Positioned(
              right: 8,
              top: 8,
              child: _Badge(text: S.videoDuration(widget.video.durationSeconds)),
            ),
            if (c != null && c.value.isInitialized)
              Positioned(left: 0, right: 0, bottom: 0, child: VideoProgressIndicator(c, allowScrubbing: true)),
          ]),
        ),
      ),
    );
  }
}

class _Badge extends StatelessWidget {
  const _Badge({required this.text});
  final String text;
  @override
  Widget build(BuildContext context) => Container(
        padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 2),
        decoration: BoxDecoration(color: Colors.black54, borderRadius: BorderRadius.circular(4)),
        child: Text(text, style: const TextStyle(color: Colors.white, fontSize: 12)),
      );
}

/// Thời lượng của video trên máy, đọc trước khi tải lên (null nếu không đọc được: khi đó máy chủ tự kiểm tra).
Future<Duration?> localVideoDuration(String path) async {
  final c = VideoPlayerController.file(File(path));
  try {
    await c.initialize();
    return c.value.duration;
  } catch (_) {
    return null;
  } finally {
    await c.dispose();
  }
}
