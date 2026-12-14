import 'package:material_ui/material_ui.dart';

import 'scroll_behavior.dart';

/// Bảng màu TourV (docs/quy-chuan-giao-dien.md, chốt 12/12/2026): giữ xanh lá thiên nhiên.
/// Ba màu chính: nền [background], thẻ [surface], nhấn [primary]. Các màu còn lại chỉ cho chữ, viền và trạng thái.
abstract final class TourVColors {
  /// Màu nhấn duy nhất: nút chính, tab đang chọn, liên kết, ghim bản đồ.
  static const primary = Color(0xFF2E7D32);
  /// Chỉ dùng cho biểu đồ (tương phản thấp, không dùng cho chữ hay nút).
  static const mint = Color(0xFF66BB6A);
  /// Nền chủ đạo của màn hình.
  static const background = Color(0xFFF9FBF8);
  /// Bề mặt thẻ, bottom sheet, hộp thoại.
  static const surface = Color(0xFFFFFFFF);
  /// Màu nhấn nhạt: nền chip, ô nhập, thẻ đang chọn.
  static const field = Color(0xFFF1F8E9);
  /// Chữ đậm trên nền nhạt.
  static const darkAccent = Color(0xFF1B5E20);
  /// Chữ chính (mực), không dùng đen tuyệt đối.
  static const ink = Color(0xFF1E2A26);
  /// Chữ phụ: ngày giờ, địa chỉ, chú thích.
  static const inkSecondary = Color(0xFF5C6B66);
  /// Viền thẻ, đường chia.
  static const border = Color(0xFFE3EBE1);
  /// Chỉ cho SOS, xóa, mùa thiên tai.
  static const danger = Color(0xFFC62828);
  /// Cảnh báo mức nhẹ (cam đậm, đủ tương phản trên nền sáng).
  static const warning = Color(0xFFB45309);
}

/// Khoảng cách theo lưới 4 px. Chỉ dùng các bậc này.
abstract final class TourVSpacing {
  static const xs = 4.0;
  static const s = 8.0;
  static const m = 12.0;
  /// Lề màn hình, đệm trong thẻ.
  static const l = 16.0;
  /// Giữa các khối nội dung.
  static const xl = 24.0;
  static const xxl = 32.0;
  static const xxxl = 48.0;
}

/// Bo góc: chip 8, nút/ô nhập 12, thẻ 20, bottom sheet/hộp thoại 28.
abstract final class TourVRadius {
  static const s = 8.0;
  static const m = 12.0;
  static const l = 20.0;
  static const xl = 28.0;
  static final card = BorderRadius.circular(l);
  static final control = BorderRadius.circular(m);
  static final chip = BorderRadius.circular(s);
}

/// Ba mức đổ bóng, ngả màu mực ấm.
abstract final class TourVShadows {
  static const level1 = [BoxShadow(color: Color(0x0F1E2A26), offset: Offset(0, 1), blurRadius: 2)];
  static const level2 = [BoxShadow(color: Color(0x141E2A26), offset: Offset(0, 4), blurRadius: 12)];
  static const level3 = [BoxShadow(color: Color(0x1F1E2A26), offset: Offset(0, 12), blurRadius: 32)];
}

/// Font đóng gói trong app (xem được cả khi mất mạng): tiêu đề Bricolage Grotesque, nội dung Be Vietnam Pro.
abstract final class TourVFonts {
  static const heading = 'BricolageGrotesque';
  static const body = 'BeVietnamPro';

  /// Kiểu tiêu đề; font biến thiên nên cần cả fontVariations để đổi độ đậm.
  static TextStyle headingStyle(double size, double height, int weight, {Color color = TourVColors.ink}) => TextStyle(
        fontFamily: heading,
        fontSize: size,
        height: height / size,
        fontWeight: FontWeight.values[(weight ~/ 100) - 1],
        fontVariations: [FontVariation('wght', weight.toDouble())],
        color: color,
        letterSpacing: -0.2,
      );
}

abstract final class TourVTheme {
  /// Nút gọn cho AppBar.actions, Row và ListTile.trailing. Theme mặc định cho FilledButton rộng vô hạn
  /// (Size.fromHeight), nên ở những chỗ đó bố cục báo lỗi: thanh tiêu đề mất tiêu đề, nút và cả nút quay lại,
  /// danh sách bị trống.
  static final ButtonStyle compactFilled = FilledButton.styleFrom(
    minimumSize: const Size(64, 40),
    padding: const EdgeInsets.symmetric(horizontal: TourVSpacing.l),
  );

  static TextTheme get _textTheme => TextTheme(
        displaySmall: TourVFonts.headingStyle(28, 34, 700),
        headlineSmall: TourVFonts.headingStyle(22, 28, 700),
        titleLarge: TourVFonts.headingStyle(22, 28, 700),
        titleMedium: TourVFonts.headingStyle(18, 24, 600),
        titleSmall: const TextStyle(fontSize: 15, height: 20 / 15, fontWeight: FontWeight.w600, color: TourVColors.ink),
        bodyLarge: const TextStyle(fontSize: 16, height: 24 / 16, color: TourVColors.ink),
        bodyMedium: const TextStyle(fontSize: 15, height: 22 / 15, color: TourVColors.ink),
        bodySmall: const TextStyle(fontSize: 13, height: 18 / 13, color: TourVColors.inkSecondary),
        labelLarge: const TextStyle(fontSize: 15, height: 20 / 15, fontWeight: FontWeight.w600),
        labelMedium: const TextStyle(fontSize: 12, height: 16 / 12, fontWeight: FontWeight.w600),
        labelSmall: const TextStyle(fontSize: 12, height: 16 / 12, fontWeight: FontWeight.w500),
      );

  static ThemeData get light {
    final scheme = ColorScheme.fromSeed(
      seedColor: TourVColors.primary,
      primary: TourVColors.primary,
      secondary: TourVColors.mint,
      error: TourVColors.danger,
      surface: TourVColors.surface,
      onSurface: TourVColors.ink,
    );
    final border = OutlineInputBorder(
      borderRadius: TourVRadius.control,
      borderSide: const BorderSide(color: TourVColors.border),
    );
    final controlShape = RoundedRectangleBorder(borderRadius: TourVRadius.control);
    return ThemeData(
      useMaterial3: true,
      colorScheme: scheme,
      fontFamily: TourVFonts.body,
      textTheme: _textTheme,
      scrollbarTheme: tourVScrollbarTheme(),
      scaffoldBackgroundColor: TourVColors.background,
      splashFactory: InkSparkle.splashFactory,
      dividerTheme: const DividerThemeData(color: TourVColors.border, thickness: 1, space: 1),
      appBarTheme: AppBarTheme(
        backgroundColor: TourVColors.surface,
        elevation: 0,
        scrolledUnderElevation: 0.5,
        shadowColor: const Color(0x141E2A26),
        surfaceTintColor: Colors.transparent,
        titleTextStyle: TourVFonts.headingStyle(22, 28, 700, color: TourVColors.primary),
        iconTheme: const IconThemeData(color: TourVColors.ink),
      ),
      cardTheme: CardThemeData(
        color: TourVColors.surface,
        elevation: 1,
        shadowColor: const Color(0x331E2A26),
        surfaceTintColor: Colors.transparent,
        margin: const EdgeInsets.symmetric(vertical: TourVSpacing.s / 2),
        shape: RoundedRectangleBorder(
          borderRadius: TourVRadius.card,
          side: const BorderSide(color: TourVColors.border),
        ),
      ),
      inputDecorationTheme: InputDecorationTheme(
        filled: true,
        fillColor: TourVColors.background,
        border: border,
        enabledBorder: border,
        focusedBorder: border.copyWith(borderSide: const BorderSide(color: TourVColors.primary, width: 2)),
        prefixIconColor: TourVColors.primary,
        contentPadding: const EdgeInsets.symmetric(horizontal: TourVSpacing.l, vertical: TourVSpacing.m),
      ),
      filledButtonTheme: FilledButtonThemeData(
        style: FilledButton.styleFrom(
          backgroundColor: TourVColors.primary,
          // Rộng hết chiều ngang của cha: chỉ dùng được khi cha giới hạn chiều ngang (Column, ListView).
          // Trong AppBar.actions, Row hay ListTile.trailing phải thêm style: TourVTheme.compactFilled.
          minimumSize: const Size.fromHeight(52),
          shape: controlShape,
          textStyle: const TextStyle(fontFamily: TourVFonts.body, fontWeight: FontWeight.w600, fontSize: 16),
        ).copyWith(
          // Phản hồi khi bấm: nền đậm hơn rõ ràng (vi tương tác).
          overlayColor: WidgetStateProperty.resolveWith(
            (s) => s.contains(WidgetState.pressed) ? Colors.black.withValues(alpha: 0.16) : null,
          ),
        ),
      ),
      outlinedButtonTheme: OutlinedButtonThemeData(
        style: OutlinedButton.styleFrom(
          shape: controlShape,
          side: const BorderSide(color: TourVColors.border),
          foregroundColor: TourVColors.primary,
        ),
      ),
      textButtonTheme: TextButtonThemeData(style: TextButton.styleFrom(shape: controlShape)),
      chipTheme: ChipThemeData(
        shape: RoundedRectangleBorder(borderRadius: TourVRadius.chip),
        side: const BorderSide(color: TourVColors.border),
        backgroundColor: TourVColors.surface,
        selectedColor: TourVColors.field,
        labelStyle: const TextStyle(fontSize: 13, color: TourVColors.ink),
        padding: const EdgeInsets.symmetric(horizontal: TourVSpacing.s, vertical: TourVSpacing.xs),
      ),
      bottomSheetTheme: const BottomSheetThemeData(
        backgroundColor: TourVColors.surface,
        surfaceTintColor: Colors.transparent,
        showDragHandle: true,
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.vertical(top: Radius.circular(TourVRadius.xl))),
      ),
      dialogTheme: DialogThemeData(
        backgroundColor: TourVColors.surface,
        surfaceTintColor: Colors.transparent,
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(TourVRadius.xl)),
        titleTextStyle: TourVFonts.headingStyle(20, 26, 700),
      ),
      // Toast: thông báo nổi bo góc, trượt lên từ dưới (thay cho thanh SnackBar sát mép).
      snackBarTheme: SnackBarThemeData(
        behavior: SnackBarBehavior.floating,
        backgroundColor: TourVColors.ink,
        contentTextStyle: const TextStyle(fontFamily: TourVFonts.body, fontSize: 14, color: Colors.white),
        actionTextColor: const Color(0xFFA5D6A7),
        shape: RoundedRectangleBorder(borderRadius: TourVRadius.control),
        insetPadding: const EdgeInsets.fromLTRB(TourVSpacing.l, 0, TourVSpacing.l, TourVSpacing.l),
        elevation: 6,
      ),
      // Chuyển tab: thanh chỉ báo trượt mượt dưới tab đang chọn.
      tabBarTheme: const TabBarThemeData(
        labelColor: TourVColors.primary,
        unselectedLabelColor: TourVColors.inkSecondary,
        indicatorColor: TourVColors.primary,
        indicatorSize: TabBarIndicatorSize.label,
        dividerColor: TourVColors.border,
        labelStyle: TextStyle(fontFamily: TourVFonts.body, fontWeight: FontWeight.w600, fontSize: 14),
        unselectedLabelStyle: TextStyle(fontFamily: TourVFonts.body, fontWeight: FontWeight.w500, fontSize: 14),
      ),
      navigationBarTheme: NavigationBarThemeData(
        backgroundColor: TourVColors.surface,
        surfaceTintColor: Colors.transparent,
        indicatorColor: TourVColors.field,
        indicatorShape: RoundedRectangleBorder(borderRadius: TourVRadius.control),
        labelTextStyle: WidgetStateProperty.resolveWith((s) => TextStyle(
              fontFamily: TourVFonts.body,
              fontSize: 12,
              fontWeight: s.contains(WidgetState.selected) ? FontWeight.w600 : FontWeight.w500,
              color: s.contains(WidgetState.selected) ? TourVColors.primary : TourVColors.inkSecondary,
            )),
      ),
    );
  }
}
