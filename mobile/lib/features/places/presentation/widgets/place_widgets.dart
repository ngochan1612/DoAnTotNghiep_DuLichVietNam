import 'package:material_ui/material_ui.dart';

import '../../../../core/l10n/strings_vi.dart';
import '../../../../core/media/media_url.dart';
import '../../../../core/theme/app_theme.dart';
import '../../domain/place_models.dart';

/// Hàng sao (đọc). value 0..5, có nửa sao.
class RatingStars extends StatelessWidget {
  const RatingStars({super.key, required this.value, this.size = 16});
  final double value;
  final double size;

  @override
  Widget build(BuildContext context) => Row(
        mainAxisSize: MainAxisSize.min,
        children: List.generate(5, (i) {
          final icon = value >= i + 0.75
              ? Icons.star_rounded
              : value >= i + 0.25
                  ? Icons.star_half_rounded
                  : Icons.star_outline_rounded;
          return Icon(icon, size: size, color: Colors.amber.shade700);
        }),
      );
}

/// Chọn số sao (1..5) khi viết đánh giá.
class StarPicker extends StatelessWidget {
  const StarPicker({super.key, required this.value, required this.onChanged});
  final int value;
  final ValueChanged<int> onChanged;

  @override
  Widget build(BuildContext context) => Row(
        mainAxisAlignment: MainAxisAlignment.center,
        children: List.generate(5, (i) {
          final star = i + 1;
          return IconButton(
            key: Key('star_$star'),
            iconSize: 40,
            tooltip: '$star',
            onPressed: () => onChanged(star),
            icon: Icon(star <= value ? Icons.star_rounded : Icons.star_outline_rounded, color: Colors.amber.shade700),
          );
        }),
      );
}

/// Biểu tượng của danh mục, hiện thay ảnh khi địa điểm chưa có ảnh.
/// Id cố định theo data/seed/categories.json; màn hình nào chỉ có tên danh mục thì so theo tên.
IconData placeCategoryIcon({int? categoryId, String? categoryName}) {
  final byId = switch (categoryId) {
    1 => Icons.photo_camera_outlined, // Tham quan
    2 => Icons.restaurant_outlined, // Ẩm thực
    3 => Icons.local_cafe_outlined, // Cà phê
    4 => Icons.hotel_outlined, // Lưu trú
    5 => Icons.forest_outlined, // Thiên nhiên
    6 => Icons.account_balance_outlined, // Văn hóa – Lịch sử
    51 => Icons.local_hospital_outlined,
    52 => Icons.medical_services_outlined,
    53 => Icons.local_police_outlined,
    54 => Icons.local_gas_station_outlined,
    _ => null,
  };
  if (byId != null) return byId;
  return switch (categoryName?.trim()) {
    'Tham quan' => Icons.photo_camera_outlined,
    'Ẩm thực' => Icons.restaurant_outlined,
    'Cà phê' => Icons.local_cafe_outlined,
    'Lưu trú' => Icons.hotel_outlined,
    'Thiên nhiên' => Icons.forest_outlined,
    'Văn hóa – Lịch sử' => Icons.account_balance_outlined,
    'Bệnh viện' => Icons.local_hospital_outlined,
    'Trạm y tế – Phòng khám' => Icons.medical_services_outlined,
    'Công an' => Icons.local_police_outlined,
    'Cây xăng' => Icons.local_gas_station_outlined,
    _ => Icons.landscape_outlined,
  };
}

/// Ảnh mạng có nền chờ; chưa có ảnh hoặc ảnh lỗi thì hiện biểu tượng của danh mục.
class PlaceImageView extends StatelessWidget {
  const PlaceImageView({
    super.key,
    required this.url,
    this.fit = BoxFit.cover,
    this.iconSize = 32,
    this.categoryId,
    this.categoryName,
    this.showNoPhotoText = false,
    this.kind = CoverKind.none,
  });
  final String? url;
  final BoxFit fit;
  final double iconSize;
  final int? categoryId;
  final String? categoryName;
  /// Ghi "Chưa có ảnh" dưới biểu tượng (ô ảnh lớn ở trang chi tiết).
  final bool showNoPhotoText;
  /// Nguồn ảnh bìa: ảnh minh họa và ảnh từ bài viết được gắn nhãn khi ô ảnh đủ rộng để đọc.
  final CoverKind kind;

  /// Ô ảnh hẹp hơn mức này (ảnh nhỏ 48–56 px trong danh sách) không gắn nhãn.
  static const labelMinWidth = 90.0;

  @override
  Widget build(BuildContext context) {
    final icon = Icon(placeCategoryIcon(categoryId: categoryId, categoryName: categoryName),
        size: iconSize, color: TourVColors.mint);
    final placeholder = Container(
      color: TourVColors.field,
      alignment: Alignment.center,
      child: showNoPhotoText && url == null
          ? Column(mainAxisSize: MainAxisSize.min, children: [
              icon,
              const SizedBox(height: 8),
              Text(S.noPlacePhoto, style: TextStyle(color: Colors.grey.shade600)),
            ])
          : icon,
    );
    if (url == null) return placeholder;
    final image = Image.network(
      mediaUrl(url!), // ảnh lưu trên máy chủ TourV có đường dẫn tương đối /media/...
      fit: fit,
      errorBuilder: (_, _, _) => placeholder,
      loadingBuilder: (context, child, progress) => progress == null ? child : placeholder,
    );
    final label = switch (kind) {
      CoverKind.illustration => S.coverIllustration,
      CoverKind.post => S.coverFromPost,
      _ => null,
    };
    if (label == null) return image;
    return LayoutBuilder(builder: (context, constraints) {
      if (constraints.maxWidth < labelMinWidth) return image;
      final large = constraints.maxWidth >= 200;
      return Stack(fit: StackFit.expand, children: [
        image,
        Positioned(
          left: large ? 10 : 4,
          bottom: large ? 10 : 4,
          child: Container(
            key: const Key('cover_label'),
            padding: EdgeInsets.symmetric(horizontal: large ? 8 : 5, vertical: 2),
            decoration: BoxDecoration(color: Colors.black.withValues(alpha: 0.55), borderRadius: BorderRadius.circular(6)),
            child: Text(label, style: TextStyle(color: Colors.white, fontSize: large ? 12 : 10, fontWeight: FontWeight.w500)),
          ),
        ),
      ]);
    });
  }
}

class PlaceCard extends StatelessWidget {
  const PlaceCard({super.key, required this.place, required this.onTap});
  final PlaceSummary place;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final subtitle = [place.categoryName, if (place.provinceName != null) place.provinceName!].join(' · ');
    return Card(
      margin: const EdgeInsets.symmetric(horizontal: 16, vertical: 6),
      clipBehavior: Clip.antiAlias,
      elevation: 0,
      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(16), side: BorderSide(color: Colors.grey.shade200)),
      child: InkWell(
        onTap: onTap,
        child: Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            SizedBox(
                width: 104,
                height: 104,
                child: PlaceImageView(
                    url: place.thumbnailUrl, categoryId: place.categoryId, categoryName: place.categoryName, kind: place.thumbnailKind)),
            Expanded(
              child: Padding(
                padding: const EdgeInsets.fromLTRB(12, 10, 12, 10),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(place.name, maxLines: 2, overflow: TextOverflow.ellipsis,
                        style: theme.textTheme.titleMedium?.copyWith(fontWeight: FontWeight.w600)),
                    const SizedBox(height: 2),
                    Text(subtitle, maxLines: 1, overflow: TextOverflow.ellipsis,
                        style: theme.textTheme.bodySmall?.copyWith(color: Colors.grey.shade700)),
                    const SizedBox(height: 6),
                    Row(children: [
                      RatingStars(value: place.rating, size: 14),
                      const SizedBox(width: 4),
                      Text(place.rating.toStringAsFixed(1), style: theme.textTheme.labelMedium),
                      const SizedBox(width: 4),
                      Flexible(
                        child: Text('(${S.ratingCount(place.ratingCount)})', maxLines: 1, overflow: TextOverflow.ellipsis,
                            style: theme.textTheme.labelSmall?.copyWith(color: Colors.grey.shade600)),
                      ),
                    ]),
                    if (place.distanceKm != null) ...[
                      const SizedBox(height: 4),
                      Row(children: [
                        const Icon(Icons.near_me_outlined, size: 14, color: TourVColors.primary),
                        const SizedBox(width: 4),
                        Text(S.distance(place.distanceKm!),
                            style: theme.textTheme.labelMedium?.copyWith(color: TourVColors.primary)),
                      ]),
                    ],
                  ],
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

/// Nhãn trạng thái đề xuất (DD05).
class ProposalStatusChip extends StatelessWidget {
  const ProposalStatusChip({super.key, required this.status});
  final String status;

  @override
  Widget build(BuildContext context) {
    final (label, color) = switch (status) {
      'approved' => (S.statusApproved, TourVColors.primary),
      'rejected' => (S.statusRejected, TourVColors.danger),
      _ => (S.statusPending, Colors.orange.shade800),
    };
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
      decoration: BoxDecoration(color: color.withValues(alpha: 0.1), borderRadius: BorderRadius.circular(20)),
      child: Text(label, style: TextStyle(color: color, fontWeight: FontWeight.w600, fontSize: 12)),
    );
  }
}
