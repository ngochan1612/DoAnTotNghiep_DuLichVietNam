import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/core/theme/app_theme.dart';
import 'package:tourv_mobile/features/seasons/data/season_repository.dart';
import 'package:tourv_mobile/features/seasons/presentation/season_screens.dart';

Map<String, dynamic> _season({String id = 's1', String kind = 'harvest', bool inSeason = true, String? status = 'peak'}) => {
      'id': id,
      'name': 'Mùa lúa chín Mù Cang Chải',
      'kind': kind,
      'provinceId': 15,
      'provinceName': 'Lào Cai',
      'startMonth': 9,
      'endMonth': 10,
      'inSeason': inSeason,
      'monthsUntilStart': inSeason ? 0 : 2,
      'coverImageUrl': null,
      'placeCount': 2,
      'following': false,
      'currentStatus': status,
    };

class _FakeSeasons extends SeasonRepository {
  _FakeSeasons() : super(Dio());
  @override
  Future<List<SeasonSummary>> calendar({int? month, bool following = false}) async => [
        SeasonSummary.fromJson(_season()),
        SeasonSummary.fromJson({..._season(id: 's2', kind: 'hazard', status: null), 'name': 'Mùa bão miền Trung'}),
      ];

  @override
  Future<SeasonDetail> detail(String id) async => id == 'verified'
      ? SeasonDetail.fromJson({
          'season': {
            ..._season(id: id, kind: 'nature'),
            'name': 'Mùa khô du lịch Huế',
            'coverImageUrl': 'https://upload.wikimedia.org/wikipedia/commons/3/33/Ngo_Mon.jpg',
          },
          'description': 'Ít mưa.',
          'tips': 'Đi sáng sớm.',
          'sourceUrl': 'https://vietnamtourism.gov.vn/',
          'sourceNote': 'Cục Du lịch Quốc gia Việt Nam',
          'verifiedAt': '2026-12-06T00:00:00Z',
          'places': [
            {'id': 'p1', 'name': 'Đại Nội Huế', 'categoryName': 'Văn hóa – Lịch sử', 'latitude': 16.47, 'longitude': 107.58},
          ],
          'reports': [],
          'recentStatusCounts': {},
          'followerCount': 3,
        })
      : SeasonDetail.fromJson({
        'season': id == 'hazard'
            ? {..._season(id: id, kind: 'hazard', status: null), 'name': 'Mùa mưa bão Huế'}
            : {..._season(id: id), 'following': id == 'followed'},
        'description': 'Mô tả.',
        'verifiedAt': null,
        'places': [],
        'reports': [],
        'recentStatusCounts': {},
        'followerCount': 3,
      });
}

Future<void> _pumpDetail(WidgetTester tester, String id) async {
  await tester.pumpWidget(ProviderScope(
    overrides: [seasonRepositoryProvider.overrideWithValue(_FakeSeasons())],
    child: MaterialApp(theme: TourVTheme.light, home: SeasonDetailScreen(id: id)),
  ));
  await tester.pumpAndSettle();
}

void main() {
  test('season JSON: kind, months, current state from reports, detail counts', () {
    final s = SeasonSummary.fromJson(_season());
    expect(s.kind, SeasonKind.harvest);
    expect(s.currentStatus, SeasonStatus.peak);
    expect(SeasonSummary.fromJson(_season(kind: 'hazard')).isHazard, isTrue);
    expect(SeasonSummary.fromJson(_season(kind: 'unknown')).kind, SeasonKind.nature);

    final d = SeasonDetail.fromJson({
      'season': _season(),
      'description': 'Ruộng bậc thang vàng óng.',
      'verifiedAt': null,
      'places': [
        {'id': 'p1', 'name': 'Đồi Mâm Xôi', 'categoryName': 'Thiên nhiên', 'latitude': 21.8, 'longitude': 104.1},
      ],
      'reports': [],
      'recentStatusCounts': {'peak': 3, 'starting': 1},
      'followerCount': 7,
    });
    expect(d.verified, isFalse);
    expect(d.recentCounts[SeasonStatus.peak], 3);
    expect(d.places.single.name, 'Đồi Mâm Xôi');
    expect(S.seasonMonths(11, 2), 'Tháng 11 – 2');
    expect(S.startsIn(0), 'Bắt đầu tháng này');
  });

  testWidgets('calendar lists the month\'s seasons with their state, hazards included', (tester) async {
    await tester.pumpWidget(ProviderScope(
      overrides: [seasonRepositoryProvider.overrideWithValue(_FakeSeasons())],
      child: MaterialApp(theme: TourVTheme.light, home: const SeasonCalendarScreen()),
    ));
    await tester.pumpAndSettle();
    expect(tester.takeException(), isNull);
    expect(find.text('Mùa lúa chín Mù Cang Chải'), findsOneWidget);
    expect(find.text('Lào Cai · Tháng 9 – 10 · Đang vào mùa · Hiện trạng: Cao điểm'), findsOneWidget);
    expect(find.text('Mùa bão miền Trung'), findsOneWidget);
    expect(find.byIcon(Icons.storm_outlined), findsOneWidget);
  });

  testWidgets('the month bar opens on the current month, marked with a calendar icon', (tester) async {
    await tester.pumpWidget(ProviderScope(
      overrides: [seasonRepositoryProvider.overrideWithValue(_FakeSeasons())],
      child: MaterialApp(theme: TourVTheme.light, home: const SeasonCalendarScreen()),
    ));
    await tester.pumpAndSettle();
    final now = DateTime.now().month;
    final chip = find.byKey(Key('season_month_$now'));
    expect(tester.widget<ChoiceChip>(chip).selected, isTrue);
    expect(find.descendant(of: chip, matching: find.byIcon(Icons.today)), findsOneWidget);
    expect(find.byIcon(Icons.today), findsOneWidget, reason: 'only the current month is marked');
    // scrolled into view, even for the last months of the year
    final bar = tester.getRect(find.ancestor(of: chip, matching: find.byType(SingleChildScrollView)).first);
    final rect = tester.getRect(chip);
    expect(rect.left >= bar.left && rect.right <= bar.right, isTrue);
  });

  testWidgets('season detail: bell in the app bar to follow, the hazard chip in red without a bell', (tester) async {
    await _pumpDetail(tester, 's1');
    expect(find.descendant(of: find.byType(AppBar), matching: find.byKey(const Key('follow_season'))), findsOneWidget);
    expect(find.byKey(const Key('report_season')), findsOneWidget);
    final kind = tester.widget<Chip>(find.byKey(const Key('season_kind_chip')));
    expect((kind.avatar! as Icon).color, TourVColors.primary);

    await _pumpDetail(tester, 'followed');
    expect(find.descendant(of: find.byType(AppBar), matching: find.byKey(const Key('unfollow_season'))), findsOneWidget);
    expect(find.byTooltip(S.unfollowSeason), findsOneWidget);

    await _pumpDetail(tester, 'hazard');
    expect((tester.widget<Chip>(find.byKey(const Key('season_kind_chip'))).avatar! as Icon).color, TourVColors.danger);
    expect(find.byKey(const Key('follow_season')), findsNothing, reason: 'hazard seasons are not followed');
  });

  testWidgets('checked season: cover, one source line without the draft note, places then community status', (tester) async {
    await _pumpDetail(tester, 'verified');
    expect(find.text(S.seasonCoverCredit), findsOneWidget);
    await tester.scrollUntilVisible(find.byKey(const Key('season_place_p1')), 200);
    expect(find.text(S.seasonUnverified), findsNothing);
    expect(find.text('${S.seasonSource}: Cục Du lịch Quốc gia Việt Nam'), findsOneWidget);
    expect(find.descendant(of: find.byKey(const Key('season_source')), matching: find.byIcon(Icons.verified_outlined)), findsOneWidget);
    expect(find.text(S.seasonPlaces), findsOneWidget);
    expect(find.byKey(const Key('season_place_p1')), findsOneWidget);
    await tester.scrollUntilVisible(find.byKey(const Key('report_season')), 200);
    expect(find.text(S.seasonReports), findsOneWidget);
    // the community block comes after the places
    expect(tester.getTopLeft(find.byKey(const Key('season_reports_block'))).dy,
        greaterThan(tester.getTopLeft(find.byKey(const Key('season_place_p1'))).dy));

    // a draft season keeps the note; a hazard season has no community block
    await _pumpDetail(tester, 's1');
    expect(find.text(S.seasonUnverified), findsOneWidget);
    expect(find.text(S.noSeasonPlaces), findsOneWidget);
    await _pumpDetail(tester, 'hazard');
    expect(find.text(S.hazardPlaces), findsOneWidget);
    expect(find.byKey(const Key('season_reports_block')), findsNothing);
  });

  testWidgets('hazard banner warns with the months', (tester) async {
    await tester.pumpWidget(MaterialApp(
      home: Scaffold(body: HazardBanner(season: SeasonSummary.fromJson({..._season(kind: 'hazard'), 'name': 'Mùa bão'}))),
    ));
    expect(find.text(S.hazardWarning('Mùa bão', 'Tháng 9 – 10')), findsOneWidget);
  });
}
