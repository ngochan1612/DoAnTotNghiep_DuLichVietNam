import 'package:flutter_test/flutter_test.dart';
import 'package:tourv_mobile/features/ai/recommendation_reason.dart';

/// AI01: dòng "Lý do gợi ý" dựng từ điểm thành phần, điểm Bayes và khoảng cách; phần thiếu dữ liệu bị bỏ.
void main() {
  test('builds the full line from interest, rating and distance', () {
    expect(
      recommendationReason(
          interest: 0.4, social: 0, season: 0, categoryName: 'Thiên nhiên', rating: 4.66, ratingCount: 12, distanceKm: 3.24),
      'Hợp sở thích Thiên nhiên • 4,7★ • Cách 3,2 km',
    );
  });

  test('adds season and friends parts when S6 and S5 are set', () {
    expect(
      recommendationReason(interest: 0, social: 0.5, season: 1, categoryName: 'Tham quan', rating: 0, ratingCount: 0),
      'Đang vào mùa • Bạn bè từng đến',
    );
  });

  test('leaves out parts with no data', () {
    // không hợp sở thích, chưa có đánh giá, không có khoảng cách (gợi ý theo tỉnh)
    expect(recommendationReason(interest: 0, social: 0, season: 0, categoryName: 'Cà phê', rating: 4.2, ratingCount: 0), '');
    expect(
      recommendationReason(interest: 0.2, social: 0, season: 0, categoryName: ' ', rating: 3.9, ratingCount: 2),
      '3,9★',
      reason: 'no category name: no interest part',
    );
  });

  test('distance under 1 km is shown in metres', () {
    expect(formatReasonDistance(0.853), '850 m');
    expect(formatReasonDistance(0.001), '10 m');
    expect(formatReasonDistance(1), '1,0 km');
    expect(formatReasonDistance(12.06), '12,1 km');
  });
}
