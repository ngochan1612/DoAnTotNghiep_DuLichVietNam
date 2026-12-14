import 'package:dio/dio.dart';

import '../l10n/strings_vi.dart';

/// Lỗi gọi API đã được chuyển sang thông báo tiếng Việt.
/// Backend trả lỗi dạng ProblemDetails: { title, status, code, errors: { field: [msg] } }.
class ApiException implements Exception {
  ApiException(this.message, {this.statusCode, this.code, this.fieldErrors = const {}});

  final String message;
  final int? statusCode;

  /// Mã lỗi tiếng Anh ổn định, ví dụ `email_not_confirmed`.
  final String? code;
  final Map<String, List<String>> fieldErrors;

  String? fieldError(String field) => fieldErrors[field]?.first;

  factory ApiException.fromDio(DioException e) {
    switch (e.type) {
      case DioExceptionType.connectionTimeout:
      case DioExceptionType.sendTimeout:
      case DioExceptionType.receiveTimeout:
        return ApiException(S.timeoutError);
      case DioExceptionType.connectionError:
        return ApiException(S.networkError);
      default:
        break;
    }
    final response = e.response;
    if (response == null) return ApiException(S.networkError);
    return ApiException.fromResponse(response.statusCode, response.data);
  }

  factory ApiException.fromResponse(int? status, Object? data) {
    if (data is Map) {
      final errors = <String, List<String>>{};
      final raw = data['errors'];
      if (raw is Map) {
        raw.forEach((k, v) {
          if (v is List) errors['$k'] = v.map((x) => '$x').toList();
        });
      }
      final title = data['title'];
      return ApiException(
        title is String && title.isNotEmpty ? title : S.unknownError,
        statusCode: status,
        code: data['code'] as String?,
        fieldErrors: errors,
      );
    }
    return ApiException(S.unknownError, statusCode: status);
  }

  @override
  String toString() => 'ApiException($statusCode, $code): $message';
}
