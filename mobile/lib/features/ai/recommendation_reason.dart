import '../../core/l10n/strings_vi.dart';

/// Dòng "Lý do gợi ý" của một thẻ AI01, vd "Hợp sở thích Thiên nhiên • 4,7★ • Cách 3,2 km".
/// Dựng từ các điểm thành phần API đã trả (S1 sở thích, S5 bạn bè, S6 mùa), điểm Bayes và khoảng cách.
/// Phần nào không có dữ liệu thì bỏ; không còn phần nào thì trả chuỗi rỗng.
String recommendationReason({
  required double interest,
  required double social,
  required double season,
  required String categoryName,
  required double rating,
  required int ratingCount,
  double? distanceKm,
}) {
  final parts = <String>[
    if (interest > 0 && categoryName.trim().isNotEmpty) S.reasonInterest(categoryName.trim()),
    if (ratingCount > 0 && rating > 0) S.reasonRating(_decimal(rating)),
    if (distanceKm != null && distanceKm >= 0) S.reasonDistance(formatReasonDistance(distanceKm)),
    if (season > 0) S.reasonSeason,
    if (social > 0) S.reasonFriends,
  ];
  return parts.join(S.reasonSeparator);
}

/// Khoảng cách kiểu Việt Nam: dưới 1 km ghi mét (làm tròn 10 m), từ 1 km ghi km một chữ số thập phân, dấu phẩy.
String formatReasonDistance(double km) {
  if (km < 1) {
    final m = ((km * 1000) / 10).round() * 10;
    return '${m < 10 ? 10 : m} m';
  }
  return '${_decimal(km)} km';
}

String _decimal(double v) => v.toStringAsFixed(1).replaceAll('.', ',');
