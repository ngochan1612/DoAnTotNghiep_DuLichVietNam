import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';
import '../../../core/api/api_exception.dart';
import '../../../core/utils/format.dart';
import '../domain/community_models.dart';

final communityRepositoryProvider = Provider<CommunityRepository>((ref) => CommunityRepository(ref.watch(dioProvider)));

final userBadgesProvider = FutureProvider.autoDispose.family<UserBadges, String>(
  (ref, userId) => ref.watch(communityRepositoryProvider).badges(userId),
);

final leaderboardProvider = FutureProvider.autoDispose.family<Leaderboard, ({int? provinceId, bool allTime})>(
  (ref, q) => ref.watch(communityRepositoryProvider).leaderboard(provinceId: q.provinceId, allTime: q.allTime),
);

final groupExpensesProvider = FutureProvider.autoDispose.family<GroupExpenses, String>(
  (ref, groupId) => ref.watch(communityRepositoryProvider).expenses(groupId),
);

final tripRecapProvider = FutureProvider.autoDispose.family<TripRecap, String>(
  (ref, itineraryId) => ref.watch(communityRepositoryProvider).recap(itineraryId),
);

/// Huy hiệu, bảng xếp hạng, chi tiêu nhóm, tóm tắt chuyến đi. Widget không gọi trực tiếp, chỉ đi qua provider.
class CommunityRepository {
  CommunityRepository(this._dio);
  final Dio _dio;

  Future<UserBadges> badges(String userId) async => UserBadges.fromJson(await _send(() => _dio.get('/api/v1/users/$userId/badges')));

  Future<Leaderboard> leaderboard({int? provinceId, bool allTime = false}) async => Leaderboard.fromJson(await _send(
      () => _dio.get('/api/v1/leaderboard', queryParameters: {'provinceId': ?provinceId, 'period': allTime ? 'all' : 'month'})));

  Future<GroupExpenses> expenses(String groupId) async =>
      GroupExpenses.fromJson(await _send(() => _dio.get('/api/v1/groups/$groupId/expenses')));

  Map<String, dynamic> _expense(String title, int amount, String paidById, DateTime spentOn, String? note, List<String> participantIds) => {
        'title': title,
        'amount': amount,
        'paidById': paidById,
        'spentOn': isoDate(spentOn),
        'note': note,
        'participantIds': participantIds,
      };

  Future<GroupExpenses> addExpense(String groupId,
          {required String title, required int amount, required String paidById, required DateTime spentOn, String? note,
          required List<String> participantIds}) async =>
      GroupExpenses.fromJson(await _send(() =>
          _dio.post('/api/v1/groups/$groupId/expenses', data: _expense(title, amount, paidById, spentOn, note, participantIds))));

  Future<GroupExpenses> updateExpense(String groupId, String expenseId,
          {required String title, required int amount, required String paidById, required DateTime spentOn, String? note,
          required List<String> participantIds}) async =>
      GroupExpenses.fromJson(await _send(() => _dio.put('/api/v1/groups/$groupId/expenses/$expenseId',
          data: _expense(title, amount, paidById, spentOn, note, participantIds))));

  Future<GroupExpenses> deleteExpense(String groupId, String expenseId) async =>
      GroupExpenses.fromJson(await _send(() => _dio.delete('/api/v1/groups/$groupId/expenses/$expenseId')));

  /// Chỉ ghi sổ một lần trả nợ, không chuyển tiền.
  Future<GroupExpenses> settle(String groupId, {required String fromUserId, required String toUserId, required int amount}) async =>
      GroupExpenses.fromJson(await _send(() => _dio.post('/api/v1/groups/$groupId/expenses/settle',
          data: {'fromUserId': fromUserId, 'toUserId': toUserId, 'amount': amount})));

  Future<TripRecap> recap(String itineraryId) async =>
      TripRecap.fromJson(await _send(() => _dio.get('/api/v1/itineraries/$itineraryId/recap')));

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
