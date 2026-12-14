import 'package:material_ui/material_ui.dart';

import '../api/api_exception.dart';
import '../l10n/strings_vi.dart';
import '../theme/app_theme.dart';

/// Bốn trạng thái dùng chung cho mọi màn hình (docs/quy-chuan-giao-dien.md):
/// đang tải = khung xương [SkeletonList], trống = [EmptyState], lỗi = [ErrorState] có nút thử lại,
/// thành công = [showToast].

/// Khung xương nhấp nháy nhẹ (shimmer) thay cho vòng xoay. Một AnimationController cho cả danh sách.
class SkeletonList extends StatefulWidget {
  const SkeletonList({super.key, this.itemCount = 5, this.withImage = false, this.shrinkWrap = false});

  final int itemCount;

  /// Thẻ có ô ảnh lớn (bảng tin, địa điểm) thay cho dòng có ảnh đại diện nhỏ.
  final bool withImage;

  /// Dùng bên trong một danh sách khác (không tự cuộn).
  final bool shrinkWrap;

  @override
  State<SkeletonList> createState() => _SkeletonListState();
}

class _SkeletonListState extends State<SkeletonList> with SingleTickerProviderStateMixin {
  late final _controller = AnimationController(vsync: this, duration: const Duration(milliseconds: 1100))
    ..repeat(reverse: true);

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final items = [for (var i = 0; i < widget.itemCount; i++) _SkeletonCard(withImage: widget.withImage, index: i)];
    return Semantics(
      label: S.loading,
      child: FadeTransition(
        opacity: Tween(begin: 0.55, end: 1.0).animate(CurvedAnimation(parent: _controller, curve: Curves.easeInOut)),
        child: widget.shrinkWrap
            ? Column(children: items)
            : ListView(
                key: const Key('skeleton_list'),
                physics: const NeverScrollableScrollPhysics(),
                padding: const EdgeInsets.all(TourVSpacing.l),
                children: items,
              ),
      ),
    );
  }
}

class _SkeletonCard extends StatelessWidget {
  const _SkeletonCard({required this.withImage, required this.index});
  final bool withImage;
  final int index;

  @override
  Widget build(BuildContext context) {
    // Độ dài dòng chữ khác nhau một chút để khung xương trông như nội dung thật.
    final widths = [0.62, 0.48, 0.71, 0.55, 0.66];
    return Container(
      margin: const EdgeInsets.only(bottom: TourVSpacing.m),
      padding: const EdgeInsets.all(TourVSpacing.l),
      decoration: BoxDecoration(
        color: TourVColors.surface,
        borderRadius: TourVRadius.card,
        border: Border.all(color: TourVColors.border),
      ),
      child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
        Row(children: [
          const SkeletonBox(width: 40, height: 40, radius: 20),
          const SizedBox(width: TourVSpacing.m),
          Expanded(
            child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
              FractionallySizedBox(widthFactor: widths[index % widths.length], child: const SkeletonBox(height: 14)),
              const SizedBox(height: TourVSpacing.s),
              const FractionallySizedBox(widthFactor: 0.35, child: SkeletonBox(height: 12)),
            ]),
          ),
        ]),
        if (withImage) ...[
          const SizedBox(height: TourVSpacing.m),
          const SkeletonBox(height: 160, radius: TourVRadius.m),
        ],
      ]),
    );
  }
}

/// Một khối xám bo góc của khung xương.
class SkeletonBox extends StatelessWidget {
  const SkeletonBox({super.key, this.width, required this.height, this.radius = TourVRadius.s});
  final double? width;
  final double height;
  final double radius;

  @override
  Widget build(BuildContext context) => Container(
        width: width,
        height: height,
        decoration: BoxDecoration(color: const Color(0xFFE8EEE6), borderRadius: BorderRadius.circular(radius)),
      );
}

/// Màn hình trống có hướng dẫn: biểu tượng, tiêu đề, một dòng giải thích và (nếu có) nút hành động.
class EmptyState extends StatelessWidget {
  const EmptyState({super.key, required this.icon, required this.title, this.message, this.actionLabel, this.onAction});

  final IconData icon;
  final String title;
  final String? message;
  final String? actionLabel;
  final VoidCallback? onAction;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return Center(
      child: SingleChildScrollView(
        padding: const EdgeInsets.symmetric(horizontal: TourVSpacing.xxl, vertical: TourVSpacing.xxxl),
        child: Column(mainAxisSize: MainAxisSize.min, children: [
          Container(
            width: 72,
            height: 72,
            decoration: const BoxDecoration(color: TourVColors.field, shape: BoxShape.circle),
            child: Icon(icon, size: 34, color: TourVColors.primary),
          ),
          const SizedBox(height: TourVSpacing.l),
          Text(title, textAlign: TextAlign.center, style: theme.textTheme.titleMedium),
          if (message != null) ...[
            const SizedBox(height: TourVSpacing.s),
            Text(message!, textAlign: TextAlign.center, style: theme.textTheme.bodyMedium?.copyWith(color: TourVColors.inkSecondary)),
          ],
          if (actionLabel != null && onAction != null) ...[
            const SizedBox(height: TourVSpacing.xl),
            FilledButton(style: TourVTheme.compactFilled, onPressed: onAction, child: Text(actionLabel!)),
          ],
        ]),
      ),
    );
  }
}

/// Lỗi thân thiện: nói chuyện gì xảy ra bằng lời dễ hiểu và có nút Thử lại.
class ErrorState extends StatelessWidget {
  const ErrorState({super.key, required this.error, this.onRetry, this.compact = false});

  final Object error;
  final VoidCallback? onRetry;

  /// Dạng một dòng, dùng bên trong thẻ hoặc danh sách.
  final bool compact;

  static String messageOf(Object error) => error is ApiException ? error.message : S.unknownError;

  static bool _offline(Object error) => error is ApiException && error.statusCode == null;

  @override
  Widget build(BuildContext context) {
    final message = messageOf(error);
    final retry = onRetry == null
        ? null
        : OutlinedButton.icon(
            key: const Key('error_retry'),
            onPressed: onRetry,
            icon: const Icon(Icons.refresh, size: 18),
            label: const Text(S.retry),
          );
    if (compact) {
      return Padding(
        padding: const EdgeInsets.symmetric(vertical: TourVSpacing.s),
        child: Row(children: [
          const Icon(Icons.error_outline, color: TourVColors.warning, size: 20),
          const SizedBox(width: TourVSpacing.s),
          Expanded(child: Text(message, style: Theme.of(context).textTheme.bodySmall)),
          ?retry,
        ]),
      );
    }
    return EmptyState(
      icon: _offline(error) ? Icons.wifi_off_rounded : Icons.cloud_off_outlined,
      title: _offline(error) ? S.errorOfflineTitle : S.errorTitle,
      message: message,
      actionLabel: onRetry == null ? null : S.retry,
      onAction: onRetry,
    );
  }
}

/// Toast thành công/lỗi: thông báo nổi có biểu tượng, tự ẩn sau 3 giây.
void showToast(BuildContext context, String message, {bool error = false}) {
  final messenger = ScaffoldMessenger.maybeOf(context);
  if (messenger == null) return;
  messenger
    ..hideCurrentSnackBar()
    ..showSnackBar(SnackBar(
      duration: const Duration(seconds: 3),
      content: Row(children: [
        Icon(error ? Icons.error_outline : Icons.check_circle_rounded,
            color: error ? const Color(0xFFFFAB91) : const Color(0xFFA5D6A7), size: 20),
        const SizedBox(width: TourVSpacing.m),
        Expanded(child: Text(message)),
      ]),
    ));
}

/// Phản hồi khi chạm: thu nhỏ 3% trong 100 ms rồi bật lại (vi tương tác nhẹ, chạy 60 fps vì chỉ đổi transform).
class PressableScale extends StatefulWidget {
  const PressableScale({super.key, required this.child, this.onTap});
  final Widget child;
  final VoidCallback? onTap;

  @override
  State<PressableScale> createState() => _PressableScaleState();
}

class _PressableScaleState extends State<PressableScale> {
  bool _down = false;

  void _set(bool v) {
    if (_down != v) setState(() => _down = v);
  }

  @override
  Widget build(BuildContext context) => Listener(
        onPointerDown: (_) => _set(true),
        onPointerUp: (_) => _set(false),
        onPointerCancel: (_) => _set(false),
        child: AnimatedScale(
          scale: _down ? 0.97 : 1,
          duration: const Duration(milliseconds: 100),
          curve: Curves.easeOut,
          child: widget.onTap == null ? widget.child : GestureDetector(onTap: widget.onTap, child: widget.child),
        ),
      );
}
