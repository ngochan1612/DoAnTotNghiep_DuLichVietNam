import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';
import '../../../core/api/api_exception.dart';
import '../../social/domain/social_models.dart' show PageResult;

final journalRepositoryProvider = Provider<JournalRepository>((ref) => JournalRepository(ref.watch(dioProvider)));

int _i(Object? v) => (v as num?)?.toInt() ?? 0;
double _d(Object? v) => (v as num?)?.toDouble() ?? 0;
List<Map<String, dynamic>> _list(Object? v) =>
    (v as List? ?? const []).map((e) => Map<String, dynamic>.from(e as Map)).toList();

class JournalPlace {
  const JournalPlace({required this.id, required this.name, required this.categoryName, this.provinceName, this.thumbnailUrl,
      required this.latitude, required this.longitude});
  final String id;
  final String name;
  final String categoryName;
  final String? provinceName;
  final String? thumbnailUrl;
  final double latitude;
  final double longitude;
  factory JournalPlace.fromJson(Map<String, dynamic> j) => JournalPlace(
        id: j['id'] as String,
        name: j['name'] as String,
        categoryName: j['categoryName'] as String? ?? '',
        provinceName: j['provinceName'] as String?,
        thumbnailUrl: j['thumbnailUrl'] as String?,
        latitude: _d(j['latitude']),
        longitude: _d(j['longitude']),
      );
}

class CollectionSummary {
  const CollectionSummary({required this.id, required this.name, this.description, required this.placeCount, this.coverUrl});
  final String id;
  final String name;
  final String? description;
  final int placeCount;
  final String? coverUrl;
  factory CollectionSummary.fromJson(Map<String, dynamic> j) => CollectionSummary(
        id: j['id'] as String,
        name: j['name'] as String,
        description: j['description'] as String?,
        placeCount: _i(j['placeCount']),
        coverUrl: j['coverUrl'] as String?,
      );
}

class CollectionItem {
  const CollectionItem({required this.place, this.note});
  final JournalPlace place;
  final String? note;
  factory CollectionItem.fromJson(Map<String, dynamic> j) =>
      CollectionItem(place: JournalPlace.fromJson(Map<String, dynamic>.from(j['place'] as Map)), note: j['note'] as String?);
}

class CollectionDetail {
  const CollectionDetail({required this.id, required this.name, this.description, required this.items});
  final String id;
  final String name;
  final String? description;
  final List<CollectionItem> items;
  factory CollectionDetail.fromJson(Map<String, dynamic> j) => CollectionDetail(
        id: j['id'] as String,
        name: j['name'] as String,
        description: j['description'] as String?,
        items: _list(j['items']).map(CollectionItem.fromJson).toList(),
      );
}

class SavedIn {
  const SavedIn({required this.collectionId, required this.name, required this.contains});
  final String collectionId;
  final String name;
  final bool contains;
  factory SavedIn.fromJson(Map<String, dynamic> j) =>
      SavedIn(collectionId: j['collectionId'] as String, name: j['name'] as String, contains: j['contains'] as bool? ?? false);
}

class CheckInItem {
  const CheckInItem({required this.id, required this.place, required this.checkedInAt, required this.localDate, this.note, this.distanceMeters});
  final String id;
  final JournalPlace place;
  final DateTime checkedInAt;
  final DateTime localDate;
  final String? note;
  final double? distanceMeters;
  factory CheckInItem.fromJson(Map<String, dynamic> j) => CheckInItem(
        id: j['id'] as String,
        place: JournalPlace.fromJson(Map<String, dynamic>.from(j['place'] as Map)),
        checkedInAt: DateTime.parse(j['checkedInAt'] as String),
        localDate: DateTime.parse(j['localDate'] as String),
        note: j['note'] as String?,
        distanceMeters: (j['distanceMeters'] as num?)?.toDouble(),
      );
}

class FootprintPlace {
  const FootprintPlace({required this.placeId, required this.name, required this.latitude, required this.longitude, this.provinceName, required this.visits});
  final String placeId;
  final String name;
  final double latitude;
  final double longitude;
  final String? provinceName;
  final int visits;
  factory FootprintPlace.fromJson(Map<String, dynamic> j) => FootprintPlace(
        placeId: j['placeId'] as String,
        name: j['name'] as String,
        latitude: _d(j['latitude']),
        longitude: _d(j['longitude']),
        provinceName: j['provinceName'] as String?,
        visits: _i(j['visits']),
      );
}

class Footprints {
  const Footprints({required this.places, required this.provinces, required this.totalCheckIns});
  final List<FootprintPlace> places;
  final List<({String name, int visits, int places})> provinces;
  final int totalCheckIns;
  factory Footprints.fromJson(Map<String, dynamic> j) => Footprints(
        places: _list(j['places']).map(FootprintPlace.fromJson).toList(),
        provinces: [for (final p in _list(j['provinces'])) (name: p['name'] as String, visits: _i(p['visits']), places: _i(p['places']))],
        totalCheckIns: _i(j['totalCheckIns']),
      );
}

class JourneyStats {
  const JourneyStats({required this.year, this.month, required this.checkIns, required this.places, required this.provinces,
      required this.newPlaces, required this.counts, required this.byCategory, required this.topProvinces,
      required this.allTimePlaces, required this.allTimeProvinces});
  final int year;
  final int? month;
  final int checkIns;
  final int places;
  final int provinces;
  final int newPlaces;
  final List<int> counts;
  final List<({String name, int count})> byCategory;
  final List<({String name, int count})> topProvinces;
  final int allTimePlaces;
  final int allTimeProvinces;
  factory JourneyStats.fromJson(Map<String, dynamic> j) => JourneyStats(
        year: _i(j['year']),
        month: (j['month'] as num?)?.toInt(),
        checkIns: _i(j['checkIns']),
        places: _i(j['places']),
        provinces: _i(j['provinces']),
        newPlaces: _i(j['newPlaces']),
        counts: (j['counts'] as List? ?? const []).map(_i).toList(),
        byCategory: [for (final c in _list(j['byCategory'])) (name: c['name'] as String, count: _i(c['count']))],
        topProvinces: [for (final c in _list(j['topProvinces'])) (name: c['name'] as String, count: _i(c['count']))],
        allTimePlaces: _i(j['allTimePlaces']),
        allTimeProvinces: _i(j['allTimeProvinces']),
      );
}

/// API Sổ tay: bộ sưu tập (ST01), check-in (ST02), dấu chân + dòng thời gian (ST03), thống kê (ST04).
class JournalRepository {
  JournalRepository(this._dio);
  final Dio _dio;

  Future<List<CollectionSummary>> collections() async => (await _getList('/api/v1/collections')).map(CollectionSummary.fromJson).toList();
  Future<CollectionSummary> createCollection(String name) async =>
      CollectionSummary.fromJson(await _send(() => _dio.post('/api/v1/collections', data: {'name': name})));
  Future<void> deleteCollection(String id) => _send(() => _dio.delete('/api/v1/collections/$id'));
  Future<CollectionDetail> collection(String id) async => CollectionDetail.fromJson(await _send(() => _dio.get('/api/v1/collections/$id')));
  Future<void> savePlace(String collectionId, String placeId, String? note) =>
      _send(() => _dio.put('/api/v1/collections/$collectionId/places/$placeId', data: {'note': note}));
  Future<void> removePlace(String collectionId, String placeId) =>
      _send(() => _dio.delete('/api/v1/collections/$collectionId/places/$placeId'));
  Future<List<SavedIn>> savedIn(String placeId) async => (await _getList('/api/v1/places/$placeId/saved-in')).map(SavedIn.fromJson).toList();

  Future<CheckInItem> checkIn({required String placeId, required double lat, required double lng}) async => CheckInItem.fromJson(
      await _send(() => _dio.post('/api/v1/checkins', data: {'placeId': placeId, 'latitude': lat, 'longitude': lng})));
  Future<void> deleteCheckIn(String id) => _send(() => _dio.delete('/api/v1/checkins/$id'));
  Future<PageResult<CheckInItem>> timeline(String userId, {String? cursor}) async => PageResult.fromJson(
      await _send(() => _dio.get('/api/v1/users/$userId/checkins', queryParameters: {'cursor': ?cursor})), CheckInItem.fromJson);
  Future<Footprints> footprints(String userId) async => Footprints.fromJson(await _send(() => _dio.get('/api/v1/users/$userId/footprints')));
  Future<JourneyStats> stats(String userId, int year, {int? month}) async => JourneyStats.fromJson(
      await _send(() => _dio.get('/api/v1/users/$userId/stats', queryParameters: {'year': year, 'month': ?month})));

  Future<List<Map<String, dynamic>>> _getList(String path) async {
    try {
      final r = await _dio.get(path);
      return (r.data as List).map((e) => Map<String, dynamic>.from(e as Map)).toList();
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
