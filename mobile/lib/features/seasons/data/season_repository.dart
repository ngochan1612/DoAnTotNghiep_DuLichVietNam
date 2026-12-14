import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';
import '../../../core/api/api_exception.dart';
import '../../social/domain/social_models.dart' show UserSummary;

final seasonRepositoryProvider = Provider<SeasonRepository>((ref) => SeasonRepository(ref.watch(dioProvider)));

int _i(Object? v) => (v as num?)?.toInt() ?? 0;
double _d(Object? v) => (v as num?)?.toDouble() ?? 0;
List<Map<String, dynamic>> _list(Object? v) => (v as List? ?? const []).map((e) => Map<String, dynamic>.from(e as Map)).toList();
String _date(DateTime d) => '${d.year.toString().padLeft(4, '0')}-${d.month.toString().padLeft(2, '0')}-${d.day.toString().padLeft(2, '0')}';

/// Loại mùa (khớp SeasonKind ở máy chủ). hazard: mùa thiên tai, chỉ để cảnh báo (MU06).
enum SeasonKind { nature, flower, harvest, festival, food, hazard }

/// MU04: hiện trạng người đi báo về.
enum SeasonStatus { notYet, starting, peak, ending, over }

SeasonKind _kind(Object? v) => SeasonKind.values.asNameMap()[v] ?? SeasonKind.nature;
SeasonStatus? _status(Object? v) => v == null ? null : SeasonStatus.values.asNameMap()[v];

/// MU01: một mùa trong lịch (tháng 1-12, có thể vắt qua năm mới: 11..2).
class SeasonSummary {
  const SeasonSummary({
    required this.id,
    required this.name,
    required this.kind,
    required this.provinceId,
    required this.provinceName,
    required this.startMonth,
    required this.endMonth,
    required this.inSeason,
    required this.monthsUntilStart,
    this.coverImageUrl,
    required this.placeCount,
    required this.following,
    this.currentStatus,
  });
  final String id;
  final String name;
  final SeasonKind kind;
  final int provinceId;
  final String provinceName;
  final int startMonth;
  final int endMonth;
  final bool inSeason;
  final int monthsUntilStart;
  final String? coverImageUrl;
  final int placeCount;
  final bool following;
  final SeasonStatus? currentStatus;
  bool get isHazard => kind == SeasonKind.hazard;

  factory SeasonSummary.fromJson(Map<String, dynamic> j) => SeasonSummary(
        id: j['id'] as String,
        name: j['name'] as String? ?? '',
        kind: _kind(j['kind']),
        provinceId: _i(j['provinceId']),
        provinceName: j['provinceName'] as String? ?? '',
        startMonth: _i(j['startMonth']),
        endMonth: _i(j['endMonth']),
        inSeason: j['inSeason'] as bool? ?? false,
        monthsUntilStart: _i(j['monthsUntilStart']),
        coverImageUrl: j['coverImageUrl'] as String?,
        placeCount: _i(j['placeCount']),
        following: j['following'] as bool? ?? false,
        currentStatus: _status(j['currentStatus']),
      );
}

class SeasonPlace {
  const SeasonPlace({required this.id, required this.name, required this.categoryName, this.thumbnailUrl, required this.latitude, required this.longitude});
  final String id;
  final String name;
  final String categoryName;
  final String? thumbnailUrl;
  final double latitude;
  final double longitude;
  factory SeasonPlace.fromJson(Map<String, dynamic> j) => SeasonPlace(
      id: j['id'] as String, name: j['name'] as String? ?? '', categoryName: j['categoryName'] as String? ?? '',
      thumbnailUrl: j['thumbnailUrl'] as String?, latitude: _d(j['latitude']), longitude: _d(j['longitude']));
}

class SeasonReport {
  const SeasonReport({required this.id, required this.user, required this.status, this.note, this.imageUrl, required this.observedOn, required this.isMine});
  final String id;
  final UserSummary user;
  final SeasonStatus status;
  final String? note;
  final String? imageUrl;
  final DateTime observedOn;
  final bool isMine;
  factory SeasonReport.fromJson(Map<String, dynamic> j) => SeasonReport(
        id: j['id'] as String,
        user: UserSummary.fromJson(Map<String, dynamic>.from(j['user'] as Map)),
        status: _status(j['status']) ?? SeasonStatus.peak,
        note: j['note'] as String?,
        imageUrl: j['imageUrl'] as String?,
        observedOn: DateTime.parse(j['observedOn'] as String),
        isMine: j['isMine'] as bool? ?? false,
      );
}

/// MU03: chi tiết mùa.
class SeasonDetail {
  const SeasonDetail({
    required this.season,
    this.description,
    this.tips,
    this.sourceUrl,
    this.sourceNote,
    required this.verified,
    required this.places,
    required this.reports,
    required this.recentCounts,
    required this.followerCount,
  });
  final SeasonSummary season;
  final String? description;
  final String? tips;
  final String? sourceUrl;
  final String? sourceNote;
  final bool verified;
  final List<SeasonPlace> places;
  final List<SeasonReport> reports;
  final Map<SeasonStatus, int> recentCounts;
  final int followerCount;
  factory SeasonDetail.fromJson(Map<String, dynamic> j) => SeasonDetail(
        season: SeasonSummary.fromJson(Map<String, dynamic>.from(j['season'] as Map)),
        description: j['description'] as String?,
        tips: j['tips'] as String?,
        sourceUrl: j['sourceUrl'] as String?,
        sourceNote: j['sourceNote'] as String?,
        verified: j['verifiedAt'] != null,
        places: _list(j['places']).map(SeasonPlace.fromJson).toList(),
        reports: _list(j['reports']).map(SeasonReport.fromJson).toList(),
        recentCounts: {
          for (final e in Map<String, dynamic>.from(j['recentStatusCounts'] as Map? ?? const {}).entries)
            if (_status(e.key) != null) _status(e.key)!: _i(e.value),
        },
        followerCount: _i(j['followerCount']),
      );
}

/// MU02: một điểm trên bản đồ mùa.
class SeasonMapPoint {
  const SeasonMapPoint({required this.seasonId, required this.seasonName, required this.placeId, required this.placeName, required this.latitude, required this.longitude});
  final String seasonId;
  final String seasonName;
  final String placeId;
  final String placeName;
  final double latitude;
  final double longitude;
  factory SeasonMapPoint.fromJson(Map<String, dynamic> j) => SeasonMapPoint(
      seasonId: j['seasonId'] as String, seasonName: j['seasonName'] as String? ?? '', placeId: j['placeId'] as String,
      placeName: j['placeName'] as String? ?? '', latitude: _d(j['latitude']), longitude: _d(j['longitude']));
}

/// P2 phân hệ Mùa: lịch mùa, chi tiết, báo hiện trạng, theo dõi, bản đồ, cảnh báo thiên tai.
class SeasonRepository {
  SeasonRepository(this._dio);
  final Dio _dio;

  Future<List<SeasonSummary>> calendar({int? month, bool following = false}) async =>
      (await _getList('/api/v1/seasons', {'month': ?month, if (following) 'following': true})).map(SeasonSummary.fromJson).toList();
  Future<SeasonDetail> detail(String id) async => SeasonDetail.fromJson(await _get('/api/v1/seasons/$id'));
  Future<List<SeasonSummary>> ofPlace(String placeId) async =>
      (await _getList('/api/v1/places/$placeId/seasons')).map(SeasonSummary.fromJson).toList();
  Future<List<SeasonSummary>> itineraryHazards(String itineraryId) async =>
      (await _getList('/api/v1/itineraries/$itineraryId/hazards')).map(SeasonSummary.fromJson).toList();
  Future<List<SeasonMapPoint>> map({int? month}) async =>
      (await _getList('/api/v1/seasons/map', {'month': ?month})).map(SeasonMapPoint.fromJson).toList();

  Future<SeasonReport> report(String seasonId, {required SeasonStatus status, String? note, String? imageUrl, DateTime? observedOn}) async =>
      SeasonReport.fromJson(await _send(() => _dio.post('/api/v1/seasons/$seasonId/reports', data: {
            'status': status.name,
            'note': note,
            'imageUrl': imageUrl,
            'observedOn': observedOn == null ? null : _date(observedOn),
          })));
  Future<void> deleteReport(String reportId) => _send(() => _dio.delete('/api/v1/season-reports/$reportId'));
  Future<SeasonSummary> follow(String seasonId, {required bool follow}) async => SeasonSummary.fromJson(await _send(
      () => follow ? _dio.put('/api/v1/seasons/$seasonId/follow') : _dio.delete('/api/v1/seasons/$seasonId/follow')));

  Future<Map<String, dynamic>> _get(String path, [Map<String, dynamic>? query]) => _send(() => _dio.get(path, queryParameters: query));

  Future<List<Map<String, dynamic>>> _getList(String path, [Map<String, dynamic>? query]) async {
    try {
      final r = await _dio.get(path, queryParameters: query);
      return _list(r.data);
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }

  Future<Map<String, dynamic>> _send(Future<Response<dynamic>> Function() request) async {
    try {
      final r = await request();
      return r.data is Map ? Map<String, dynamic>.from(r.data as Map) : <String, dynamic>{};
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }
}
