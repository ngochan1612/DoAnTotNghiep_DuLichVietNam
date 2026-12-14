import 'package:material_ui/material_ui.dart';

import 'app_theme.dart';

/// Thanh trượt dọc cho mọi danh sách cuộn của app (bảng tin, bình luận, địa điểm…): hiện ở mép phải khi cuộn,
/// kéo được để đi nhanh tới giữa hoặc cuối danh sách. Danh sách cuộn ngang (ảnh, thẻ) không có thanh trượt.
/// Trên Android, Flutter mặc định không hiện thanh trượt nên app tự bật ở đây.
class TourVScrollBehavior extends MaterialScrollBehavior {
  const TourVScrollBehavior();

  @override
  Widget buildScrollbar(BuildContext context, Widget child, ScrollableDetails details) {
    if (axisDirectionToAxis(details.direction) != Axis.vertical) return child;
    return Scrollbar(controller: details.controller, interactive: true, child: child);
  }
}

/// Kiểu thanh trượt: viên thuốc bo tròn màu chủ đạo, to và đậm hơn khi đang kéo.
ScrollbarThemeData tourVScrollbarTheme() => ScrollbarThemeData(
      interactive: true,
      radius: const Radius.circular(8),
      minThumbLength: 56,
      crossAxisMargin: 2,
      mainAxisMargin: 4,
      thickness: WidgetStateProperty.resolveWith((states) => states.contains(WidgetState.dragged) ? 10 : 6),
      thumbColor: WidgetStateProperty.resolveWith(
        (states) => TourVColors.primary.withValues(alpha: states.contains(WidgetState.dragged) ? 0.9 : 0.55),
      ),
    );
