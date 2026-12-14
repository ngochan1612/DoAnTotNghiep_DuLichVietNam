import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api/api_client.dart';
import '../../../core/api/api_exception.dart';
import '../../social/domain/social_models.dart' show UserSummary;

// Cộng tác trong nhóm chuyến đi (chốt 13/12/2026): điểm hẹn, thảo luận nhóm, bình chọn nhanh, danh sách việc chung. Chỉ REST, kéo xuống để tải lại.

int _i(Object? v) => (v as num?)?.toInt() ?? 0;
List<Map<String, dynamic>> _maps(Object? v) => [for (final e in (v as List? ?? const [])) Map<String, dynamic>.from(e as Map)];
UserSummary _user(Object? v) => UserSummary.fromJson(Map<String, dynamic>.from(v as Map));

/// Điểm hẹn do trưởng nhóm ghim. [latitude]/[longitude] có khi điểm hẹn là một địa điểm trong TourV.
class GroupMeetup {
  const GroupMeetup({required this.title, required this.at, this.note, this.placeId, this.placeName, this.address, this.latitude, this.longitude});
  final String title;
  final DateTime at;
  final String? note;
  final String? placeId;
  final String? placeName;
  final String? address;
  final double? latitude;
  final double? longitude;

  bool get hasLocation => latitude != null && longitude != null;

  /// Chỉ đường bằng app Google Maps (không gọi API chỉ đường): có tọa độ thì đi tới tọa độ, không thì tìm theo tên điểm hẹn.
  Uri get directionsUri => hasLocation
      ? Uri.parse('https://www.google.com/maps/dir/?api=1&destination=$latitude,$longitude')
      : Uri.https('www.google.com', '/maps/search/', {'api': '1', 'query': title});

  static GroupMeetup? fromJson(Object? v) {
    if (v is! Map) return null;
    final j = Map<String, dynamic>.from(v);
    return GroupMeetup(
      title: j['title'] as String? ?? '',
      at: DateTime.parse(j['at'] as String).toLocal(),
      note: j['note'] as String?,
      placeId: j['placeId'] as String?,
      placeName: j['placeName'] as String?,
      address: j['address'] as String?,
      latitude: (j['latitude'] as num?)?.toDouble(),
      longitude: (j['longitude'] as num?)?.toDouble(),
    );
  }
}

class GroupPollOption {
  const GroupPollOption({required this.id, required this.text, required this.votes, required this.percent});
  final String id;
  final String text;
  final int votes;
  final int percent;
  factory GroupPollOption.fromJson(Map<String, dynamic> j) =>
      GroupPollOption(id: j['id'] as String, text: j['text'] as String? ?? '', votes: _i(j['votes']), percent: _i(j['percent']));
}

class GroupPoll {
  const GroupPoll({
    required this.id,
    required this.question,
    required this.createdBy,
    required this.isClosed,
    required this.totalVotes,
    this.myOptionId,
    required this.canManage,
    required this.options,
    required this.createdAt,
  });
  final String id;
  final String question;
  final UserSummary createdBy;
  final bool isClosed;
  final int totalVotes;
  final String? myOptionId;
  final bool canManage;
  final List<GroupPollOption> options;
  final DateTime createdAt;

  factory GroupPoll.fromJson(Map<String, dynamic> j) => GroupPoll(
        id: j['id'] as String,
        question: j['question'] as String? ?? '',
        createdBy: _user(j['createdBy']),
        isClosed: j['isClosed'] == true,
        totalVotes: _i(j['totalVotes']),
        myOptionId: j['myOptionId'] as String?,
        canManage: j['canManage'] == true,
        options: _maps(j['options']).map(GroupPollOption.fromJson).toList(),
        createdAt: DateTime.parse(j['createdAt'] as String).toLocal(),
      );
}

class ChecklistItem {
  const ChecklistItem({required this.id, required this.title, this.assignee, required this.isDone, required this.createdBy, required this.canEdit});
  final String id;
  final String title;
  final UserSummary? assignee;
  final bool isDone;
  final UserSummary createdBy;
  final bool canEdit;
  factory ChecklistItem.fromJson(Map<String, dynamic> j) => ChecklistItem(
        id: j['id'] as String,
        title: j['title'] as String? ?? '',
        assignee: j['assignee'] == null ? null : _user(j['assignee']),
        isDone: j['isDone'] == true,
        createdBy: _user(j['createdBy']),
        canEdit: j['canEdit'] == true,
      );
}

class GroupChecklist {
  const GroupChecklist({required this.groupId, required this.isLeader, required this.doneCount, required this.items});
  final String groupId;
  final bool isLeader;
  final int doneCount;
  final List<ChecklistItem> items;
  factory GroupChecklist.fromJson(Map<String, dynamic> j) => GroupChecklist(
        groupId: j['groupId'] as String? ?? '',
        isLeader: j['isLeader'] == true,
        doneCount: _i(j['doneCount']),
        items: _maps(j['items']).map(ChecklistItem.fromJson).toList(),
      );
}

/// Một tin thảo luận / ghi chú của nhóm (chốt 13/12/2026). Không realtime: kéo xuống để tải lại.
class GroupMessage {
  const GroupMessage({required this.id, required this.content, required this.author, required this.isPinned, required this.canDelete,
      required this.createdAt});
  final String id;
  final String content;
  final UserSummary author;
  final bool isPinned;
  final bool canDelete;
  final DateTime createdAt;
  factory GroupMessage.fromJson(Map<String, dynamic> j) => GroupMessage(
        id: j['id'] as String,
        content: j['content'] as String? ?? '',
        author: _user(j['author']),
        isPinned: j['isPinned'] == true,
        canDelete: j['canDelete'] == true,
        createdAt: DateTime.parse(j['createdAt'] as String).toLocal(),
      );
}

/// [pinned] chỉ có ở trang đầu; [nextCursor] null = hết tin cũ hơn.
class GroupMessagesPage {
  const GroupMessagesPage({required this.isLeader, required this.pinned, required this.items, this.nextCursor});
  final bool isLeader;
  final List<GroupMessage> pinned;
  final List<GroupMessage> items;
  final String? nextCursor;
  factory GroupMessagesPage.fromJson(Map<String, dynamic> j) => GroupMessagesPage(
        isLeader: j['isLeader'] == true,
        pinned: _maps(j['pinned']).map(GroupMessage.fromJson).toList(),
        items: _maps(j['items']).map(GroupMessage.fromJson).toList(),
        nextCursor: j['nextCursor'] as String?,
      );
}

final groupCollabRepositoryProvider = Provider<GroupCollabRepository>((ref) => GroupCollabRepository(ref.watch(dioProvider)));

final groupPollsProvider = FutureProvider.autoDispose.family<List<GroupPoll>, String>(
  (ref, groupId) => ref.watch(groupCollabRepositoryProvider).polls(groupId),
);

final groupChecklistProvider = FutureProvider.autoDispose.family<GroupChecklist, String>(
  (ref, groupId) => ref.watch(groupCollabRepositoryProvider).checklist(groupId),
);

/// Widget không gọi trực tiếp, chỉ đi qua provider/repository.
class GroupCollabRepository {
  GroupCollabRepository(this._dio);
  final Dio _dio;

  String _g(String groupId) => '/api/v1/groups/$groupId';

  Future<GroupMeetup?> setMeetup(String groupId, {required String title, required DateTime at, String? note, String? placeId}) async =>
      GroupMeetup.fromJson(await _send(() => _dio.put('${_g(groupId)}/meetup',
          data: {'title': title, 'at': at.toUtc().toIso8601String(), 'note': note, 'placeId': placeId})));

  Future<void> clearMeetup(String groupId) => _send(() => _dio.delete('${_g(groupId)}/meetup'));

  Future<GroupMessagesPage> messages(String groupId, {String? cursor}) async => GroupMessagesPage.fromJson(
      _map(await _send(() => _dio.get('${_g(groupId)}/messages', queryParameters: {'cursor': ?cursor, 'limit': 30}))));

  Future<GroupMessage> postMessage(String groupId, String content) async =>
      GroupMessage.fromJson(_map(await _send(() => _dio.post('${_g(groupId)}/messages', data: {'content': content}))));

  Future<GroupMessage> pinMessage(String groupId, String messageId, bool pinned) async => GroupMessage.fromJson(
      _map(await _send(() => _dio.put('${_g(groupId)}/messages/$messageId/pin', data: {'isPinned': pinned}))));

  Future<void> deleteMessage(String groupId, String messageId) => _send(() => _dio.delete('${_g(groupId)}/messages/$messageId'));

  Future<List<GroupPoll>> polls(String groupId) async {
    final data = await _send(() => _dio.get('${_g(groupId)}/polls'));
    return _maps(data).map(GroupPoll.fromJson).toList();
  }

  Future<GroupPoll> createPoll(String groupId, String question, List<String> options) async => GroupPoll.fromJson(
      _map(await _send(() => _dio.post('${_g(groupId)}/polls', data: {'question': question, 'options': options}))));

  Future<GroupPoll> vote(String groupId, String pollId, String optionId) async =>
      GroupPoll.fromJson(_map(await _send(() => _dio.post('${_g(groupId)}/polls/$pollId/vote', data: {'optionId': optionId}))));

  Future<GroupPoll> closePoll(String groupId, String pollId) async =>
      GroupPoll.fromJson(_map(await _send(() => _dio.post('${_g(groupId)}/polls/$pollId/close'))));

  Future<void> deletePoll(String groupId, String pollId) => _send(() => _dio.delete('${_g(groupId)}/polls/$pollId'));

  Future<GroupChecklist> checklist(String groupId) async => _list(await _send(() => _dio.get('${_g(groupId)}/checklist')));

  Future<GroupChecklist> addItem(String groupId, String title) async =>
      _list(await _send(() => _dio.post('${_g(groupId)}/checklist', data: {'title': title})));

  Future<GroupChecklist> renameItem(String groupId, String itemId, String title) async =>
      _list(await _send(() => _dio.put('${_g(groupId)}/checklist/$itemId', data: {'title': title})));

  /// [userId] null = trả lại việc (không ai nhận).
  Future<GroupChecklist> assign(String groupId, String itemId, String? userId) async =>
      _list(await _send(() => _dio.put('${_g(groupId)}/checklist/$itemId/assignee', data: {'userId': userId})));

  Future<GroupChecklist> setDone(String groupId, String itemId, bool done) async =>
      _list(await _send(() => _dio.put('${_g(groupId)}/checklist/$itemId/done', data: {'isDone': done})));

  Future<GroupChecklist> deleteItem(String groupId, String itemId) async =>
      _list(await _send(() => _dio.delete('${_g(groupId)}/checklist/$itemId')));

  GroupChecklist _list(Object? data) => GroupChecklist.fromJson(_map(data));
  Map<String, dynamic> _map(Object? data) => data is Map ? Map<String, dynamic>.from(data) : <String, dynamic>{};

  Future<Object?> _send(Future<Response<dynamic>> Function() request) async {
    try {
      return (await request()).data;
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }
}
