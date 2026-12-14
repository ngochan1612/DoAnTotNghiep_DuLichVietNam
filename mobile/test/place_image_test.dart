import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/config/app_config.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/features/places/domain/place_models.dart';
import 'package:tourv_mobile/features/trips/data/trips_repository.dart';
import 'package:tourv_mobile/features/places/presentation/widgets/place_widgets.dart';

/// Ảnh địa điểm admin tải lên (QT04) lưu trên máy chủ TourV với đường dẫn tương đối /media/...
void main() {
  String? networkUrl(WidgetTester tester) {
    final image = tester.widget<Image>(find.byType(Image));
    return (image.image as NetworkImage).url;
  }

  testWidgets('a relative photo link is loaded from the TourV server', (tester) async {
    await tester.pumpWidget(const MaterialApp(home: PlaceImageView(url: '/media/places/a.jpg')));
    expect(networkUrl(tester), '${AppConfig.apiBaseUrl}/media/places/a.jpg');
  });

  testWidgets('a full link (Wikimedia Commons, Cloudinary) is kept as it is', (tester) async {
    const commons = 'https://commons.wikimedia.org/wiki/Special:FilePath/Ben_Thanh.jpg';
    await tester.pumpWidget(const MaterialApp(home: PlaceImageView(url: commons)));
    expect(networkUrl(tester), commons);
  });

  // Ảnh bìa (chốt 04/12/2026): ảnh minh họa và ảnh từ bài viết luôn có nhãn khi ô ảnh đủ rộng để đọc.
  Widget box(double width, CoverKind kind) => MaterialApp(
        home: Center(child: SizedBox(width: width, height: 104, child: PlaceImageView(url: 'https://img/pho.jpg', kind: kind))),
      );

  testWidgets('an illustration is labelled "Ảnh minh họa" on a card, a post photo "Ảnh từ bài viết"', (tester) async {
    await tester.pumpWidget(box(104, CoverKind.illustration));
    expect(find.text(S.coverIllustration), findsOneWidget);
    await tester.pumpWidget(box(360, CoverKind.post));
    expect(find.text(S.coverFromPost), findsOneWidget);
  });

  testWidgets('official photos have no label, and tiny thumbnails are too small for one', (tester) async {
    await tester.pumpWidget(box(360, CoverKind.official));
    expect(find.byKey(const Key('cover_label')), findsNothing);
    await tester.pumpWidget(box(48, CoverKind.illustration));
    expect(find.byKey(const Key('cover_label')), findsNothing);
  });

  test('JSON: the cover kind of lists, lodging and the detail page', () {
    expect(CoverKind.parse('illustration'), CoverKind.illustration);
    expect(CoverKind.parse('post'), CoverKind.post);
    expect(CoverKind.parse(null), CoverKind.none);
    expect(CoverKind.parse('something-new'), CoverKind.none);

    final summary = PlaceSummary.fromJson({
      'id': 'p1', 'name': 'Phở Thìn', 'categoryId': 2, 'categoryName': 'Ẩm thực', 'latitude': 21.0, 'longitude': 105.8,
      'rating': 4.2, 'ratingCount': 3, 'thumbnailUrl': 'https://img/pho.jpg', 'thumbnailKind': 'illustration',
    });
    expect(summary.thumbnailKind, CoverKind.illustration);
    expect(PlaceSummary.fromJson({'id': 'p2', 'name': 'Cũ', 'categoryId': 1}).thumbnailKind, CoverKind.none,
        reason: 'an older server sends no kind');

    final lodging = LodgingSuggestion.fromJson({
      'placeId': 'l1', 'name': 'Mây Homestay', 'distanceKm': 1.2, 'ratingCount': 0, 'postCount': 0, 'thumbnailKind': 'post',
    });
    expect(lodging.thumbnailKind, CoverKind.post);

    final detail = PlaceDetail.fromJson({
      'id': 'p1', 'name': 'Phở Thìn', 'latitude': 21.0, 'longitude': 105.8, 'images': [],
      'cover': {'url': 'https://img/pho.jpg', 'kind': 'illustration', 'attribution': 'Tayzar44 · CC BY 4.0 · Wikimedia Commons'},
    });
    expect(detail.cover!.kind, CoverKind.illustration);
    expect(detail.cover!.attribution, contains('CC BY 4.0'));
    expect(PlaceDetail.fromJson({'id': 'p2', 'name': 'Chùa', 'latitude': 0, 'longitude': 0}).cover, isNull);
  });
}
