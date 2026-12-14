import 'dart:math' as math;

import 'package:material_ui/material_ui.dart';

import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/theme/app_theme.dart';
import '../../domain/social_models.dart';

/// XH03: tên tiếng Việt của một cảm xúc.
String reactionLabel(Reaction r) => S.reactionLabels[r.index];

Color reactionColor(Reaction r) => switch (r) {
      Reaction.like => TourVColors.primary,
      Reaction.love => TourVColors.danger,
      Reaction.angry => Colors.deepOrange.shade800,
      _ => TourVColors.warning,
    };

/// XH03: nút cảm xúc của bài viết. Nhấn = Thích (nhấn lại để bỏ), nhấn giữ = hiện thanh 6 cảm xúc để chọn.
/// [onChanged] nhận cảm xúc mới, hoặc null khi bỏ cảm xúc.
class ReactionButton extends StatefulWidget {
  const ReactionButton({super.key, required this.reaction, required this.onChanged});

  final Reaction? reaction;
  final ValueChanged<Reaction?> onChanged;

  @override
  State<ReactionButton> createState() => _ReactionButtonState();
}

class _ReactionButtonState extends State<ReactionButton> {
  static const _dockWidth = 300.0;
  OverlayEntry? _dock;

  @override
  void dispose() {
    _closeDock();
    super.dispose();
  }

  void _closeDock() {
    _dock?.remove();
    _dock = null;
  }

  void _tap() => widget.onChanged(widget.reaction == null ? Reaction.like : null);

  void _openDock() {
    _closeDock();
    final box = context.findRenderObject() as RenderBox?;
    if (box == null) return;
    final origin = box.localToGlobal(Offset.zero);
    final screen = MediaQuery.sizeOf(context);
    final left = origin.dx.clamp(8.0, math.max(8.0, screen.width - _dockWidth - 8)).toDouble();
    // Hiện phía trên nút; sát mép trên màn hình thì hiện phía dưới.
    final top = origin.dy > 72 ? origin.dy - 60 : origin.dy + box.size.height + 4;
    _dock = OverlayEntry(
      builder: (_) => Stack(children: [
        Positioned.fill(
          child: GestureDetector(key: const Key('reaction_dock_barrier'), behavior: HitTestBehavior.opaque, onTap: _closeDock),
        ),
        Positioned(
          left: left,
          top: top,
          child: ReactionDock(
            selected: widget.reaction,
            onSelected: (r) {
              _closeDock();
              // Chọn lại đúng cảm xúc đang có thì bỏ cảm xúc (như bản cũ).
              widget.onChanged(r == widget.reaction ? null : r);
            },
          ),
        ),
      ]),
    );
    Overlay.of(context).insert(_dock!);
  }

  @override
  Widget build(BuildContext context) {
    final r = widget.reaction;
    return Semantics(
      hint: S.reactHint,
      child: TextButton.icon(
        key: const Key('reaction_button'),
        onPressed: _tap,
        onLongPress: _openDock,
        icon: r == null
            ? Icon(Icons.thumb_up_outlined, color: Colors.grey.shade700)
            : Text(r.emoji, style: const TextStyle(fontSize: 18)),
        label: Text(
          r == null ? S.like : reactionLabel(r),
          style: TextStyle(color: r == null ? Colors.grey.shade800 : reactionColor(r), fontWeight: r == null ? null : FontWeight.w600),
        ),
      ),
    );
  }
}

/// Thanh 6 cảm xúc nổi lên khi nhấn giữ nút cảm xúc.
class ReactionDock extends StatelessWidget {
  const ReactionDock({super.key, required this.onSelected, this.selected});

  final ValueChanged<Reaction> onSelected;
  final Reaction? selected;

  @override
  Widget build(BuildContext context) => TweenAnimationBuilder<double>(
        tween: Tween(begin: 0.6, end: 1),
        duration: const Duration(milliseconds: 160),
        curve: Curves.easeOutBack,
        builder: (context, scale, child) => Transform.scale(scale: scale, alignment: Alignment.bottomLeft, child: child),
        child: Material(
          key: const Key('reaction_dock'),
          color: Colors.white,
          elevation: 8,
          shape: const StadiumBorder(),
          child: Semantics(
            label: S.chooseReaction,
            child: Padding(
              padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 4),
              child: Row(
                mainAxisSize: MainAxisSize.min,
                children: [
                  for (final r in Reaction.values)
                    Tooltip(
                      message: reactionLabel(r),
                      child: InkWell(
                        key: Key('reaction_${r.name}'),
                        customBorder: const CircleBorder(),
                        onTap: () => onSelected(r),
                        child: AnimatedContainer(
                          duration: const Duration(milliseconds: 120),
                          padding: const EdgeInsets.all(7),
                          decoration: BoxDecoration(
                            shape: BoxShape.circle,
                            color: r == selected ? TourVColors.field : Colors.transparent,
                          ),
                          child: Text(r.emoji, style: const TextStyle(fontSize: 26)),
                        ),
                      ),
                    ),
                ],
              ),
            ),
          ),
        ),
      );
}

/// Các cảm xúc được thả nhiều nhất và tổng số, hiện phía trên hàng nút của bài viết.
class ReactionSummary extends StatelessWidget {
  const ReactionSummary({super.key, required this.top, required this.total});

  final List<Reaction> top;
  final int total;

  @override
  Widget build(BuildContext context) {
    if (total <= 0) return const SizedBox.shrink();
    final shown = top.isEmpty ? const [Reaction.like] : top;
    return Semantics(
      label: S.reactionTotal(total),
      excludeSemantics: true,
      child: Row(mainAxisSize: MainAxisSize.min, children: [
        for (final r in shown) Text(r.emoji, style: const TextStyle(fontSize: 15)),
        const SizedBox(width: 6),
        Text('$total', style: TextStyle(color: Colors.grey.shade700)),
      ]),
    );
  }
}
