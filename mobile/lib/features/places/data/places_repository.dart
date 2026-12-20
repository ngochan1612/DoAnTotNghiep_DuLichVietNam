import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';
import '../../../core/api/api_exception.dart';
import '../../../core/utils/format.dart';
import '../domain/insight_models.dart';
import '../domain/place_models.dart';

final placesRepositoryProvider = Provider<PlacesRepository>((ref) => PlacesRepository(ref.watch(dioProvider)));

/// Gọi API phân hệ Địa điểm. Widget không gọi trực tiếp, chỉ đi qua provider.
class PlacesRepository {
  PlacesRepository(this._dio);

  final Dio _dio;

  Future<Map<String, dynamic>> tripEstimate(Map<String, int> quantities) =>
      _get('/api/v1/prices/estimate', quantities);

  Future<List<Province>> provinces() async =>
      (await _getList('/api/v1/provinces')).map(Province.fromJson).toList();

  Future<List<PlaceTag>> tags() async => (await _getList('/api/v1/tags')).map(PlaceTag.fromJson).toList();

  Future<List<Category>> categories() async =>
      (await _getList('/api/v1/categories')).map(Category.fromJson).toList();

  Future<PlacePage> search(PlaceFilter filter, {int page = 1, int size = 20}) async =>
      PlacePage.fromJson(await _get('/api/v1/places', filter.toQuery(page: page, size: size)));

  Future<List<PlaceMarker>> map({
    required double minLat,
    required double minLng,
    required double maxLat,
    required double maxLng,
    String q = '',
    int? provinceId,
    int? categoryId,
    int limit = 500,
  }) async =>
      (await _getList('/api/v1/places/map', {
        'minLat': minLat,
        'minLng': minLng,
        'maxLat': maxLat,
        'maxLng': maxLng,
        if (q.trim().isNotEmpty) 'q': q.trim(),
        'provinceId': ?provinceId,
        'categoryId': ?categoryId,
        'limit': limit,
      }))
          .map(PlaceMarker.fromJson)
          .toList();

  Future<PlaceDetail> detail(String id) async => PlaceDetail.fromJson(await _get('/api/v1/places/$id'));

  /// Null khi chưa cấu hình thời tiết hoặc dịch vụ lỗi (503): màn hình hiện "Chưa có thông tin thời tiết."
  Future<Weather?> weather(String id) async {
    try {
      return Weather.fromJson(await _get('/api/v1/places/$id/weather'));
    } on ApiException catch (e) {
      if (e.statusCode == 503) return null;
      rethrow;
    }
  }

  Future<ReviewPage> reviews(String placeId, {String? cursor, int limit = 20}) async => ReviewPage.fromJson(
      await _get('/api/v1/places/$placeId/reviews', {'cursor': ?cursor, 'limit': limit}));

  Future<Review> saveMyReview(String placeId, {required int rating, String? content}) async =>
      Review.fromJson(await _send(() => _dio.put('/api/v1/places/$placeId/reviews/me',
          data: {'rating': rating, 'content': (content?.trim().isEmpty ?? true) ? null : content!.trim()})));

  Future<void> deleteMyReview(String placeId) => _send(() => _dio.delete('/api/v1/places/$placeId/reviews/me'));

  /// DD06: field = name | address | location | openingHours | category | closed | other.
  Future<void> reportInfo(String placeId, {required String field, String? details}) =>
      _send(() => _dio.post('/api/v1/places/$placeId/info-reports', data: {'field': field, 'details': details}));

  /// Null khi vị trí không thuộc tỉnh nào (người dùng tự chọn).
  Future<Province?> locateProvince(double lat, double lng) async {
    try {
      return Province.fromJson(await _get('/api/v1/provinces/locate', {'lat': lat, 'lng': lng}));
    } on ApiException catch (e) {
      if (e.statusCode == 404) return null;
      rethrow;
    }
  }

  Future<Proposal> propose({
    required String name,
    required int categoryId,
    required double latitude,
    required double longitude,
    int? provinceId,
    String? address,
    String? description,
    String? openingHoursText,
  }) async {
    String? clean(String? s) => (s == null || s.trim().isEmpty) ? null : s.trim();
    return Proposal.fromJson(await _send(() => _dio.post('/api/v1/places/proposals', data: {
          'name': name.trim(),
          'categoryId': categoryId,
          'latitude': latitude,
          'longitude': longitude,
          'provinceId': provinceId,
          'address': clean(address),
          'description': clean(description),
          'openingHoursText': clean(openingHoursText),
        })));
  }

  Future<List<Proposal>> myProposals() async =>
      (await _getList('/api/v1/places/proposals/mine')).map(Proposal.fromJson).toList();

  // ---- PR: bảng giá cộng đồng, TI: thời điểm lý tưởng
  Future<PriceBoard> prices(String placeId) async => PriceBoard.fromJson(await _get('/api/v1/places/$placeId/prices'));

  Future<PriceCheck> checkPrice(String placeId, {required String itemType, required int price}) async =>
      PriceCheck.fromJson(await _get('/api/v1/places/$placeId/prices/check', {'itemType': itemType, 'price': price}));

  /// Vị trí chỉ gửi khi người dùng đã bấm "Dùng vị trí hiện tại" và đang ở gần địa điểm.
  Future<PriceReportResult> reportPrice(
    String placeId, {
    required String itemType,
    required String itemName,
    required int price,
    required DateTime paidAt,
    double? lat,
    double? lng,
    String? receiptUrl,
    int? ocrPrice,
  }) async =>
      PriceReportResult.fromJson(await _send(() => _dio.post('/api/v1/places/$placeId/prices', data: {
            'itemType': itemType,
            'itemName': itemName,
            'price': price,
            'paidAt': isoDate(paidAt),
            'latitude': lat,
            'longitude': lng,
            'receiptImageUrl': receiptUrl,
            // Số OCR đọc được trên hóa đơn (trước khi người dùng sửa), chỉ để đo độ chính xác OCR.
            if (receiptUrl != null && ocrPrice != null) 'ocrPrice': ocrPrice,
          })));

  Future<PriceHotspots> hotspots({int? provinceId}) async =>
      PriceHotspots.fromJson(await _get('/api/v1/prices/hotspots', {'provinceId': ?provinceId}));

  Future<IdealTime> idealTime(String placeId) async => IdealTime.fromJson(await _get('/api/v1/places/$placeId/ideal-time'));

  Future<Map<String, dynamic>> _get(String path, [Map<String, dynamic>? query]) =>
      _send(() => _dio.get(path, queryParameters: query));

  Future<List<Map<String, dynamic>>> _getList(String path, [Map<String, dynamic>? query]) async {
    try {
      final r = await _dio.get(path, queryParameters: query);
      return (r.data as List).map((e) => Map<String, dynamic>.from(e as Map)).toList();
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }

  Future<Map<String, dynamic>> _send(Future<Response<dynamic>> Function() request) async {
    try {
      final r = await request();
      final data = r.data;
      return data is Map ? Map<String, dynamic>.from(data) : <String, dynamic>{};
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }
}
