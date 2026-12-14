import 'dart:convert';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/l10n/strings_vi.dart';
import '../../core/storage/local_store.dart';
import '../../core/theme/app_theme.dart';
import '../../core/utils/format.dart';
import '../auth/presentation/providers/auth_controller.dart';
import 'ai_screens.dart';

/// AI02: lịch sử lịch trình AI. Mỗi mục là một lượt "hỏi – đáp": yêu cầu người dùng gửi và bản nháp AI trả về
/// (kèm các chỉnh sửa sau đó). Chỉ lưu trên máy, theo từng tài khoản, như lịch sử của trợ lý du lịch (CB01).
class DraftRequest {
  const DraftRequest({
    required this.provinceId,
    required this.provinceName,
    required this.start,
    required this.end,
    this.purpose,
    this.budget,
    this.peopleCount = 1,
    this.destination,
    this.note,
  });
  final int provinceId;
  final String provinceName;
  final DateTime start;
  final DateTime end;
  /// null = Kết hợp.
  final String? purpose;
  final int? budget;
  /// Số người tham gia (1–20); lượt cũ chưa có thì là 1.
  final int peopleCount;
  final String? destination;
  final String? note;

  int get days => end.difference(start).inDays + 1;

  Map<String, dynamic> toJson() => {
        'provinceId': provinceId,
        'provinceName': provinceName,
        'start': isoDate(start),
        'end': isoDate(end),
        'purpose': ?purpose,
        'budget': ?budget,
        'peopleCount': peopleCount,
        'destination': ?destination,
        'note': ?note,
      };

  factory DraftRequest.fromJson(Map<String, dynamic> j) => DraftRequest(
        provinceId: (j['provinceId'] as num).toInt(),
        provinceName: j['provinceName'] as String? ?? '',
        start: DateTime.parse(j['start'] as String),
        end: DateTime.parse(j['end'] as String),
        purpose: j['purpose'] as String?,
        budget: (j['budget'] as num?)?.toInt(),
        peopleCount: (j['peopleCount'] as num?)?.toInt() ?? 1,
        destination: j['destination'] as String?,
        note: j['note'] as String?,
      );
}

class DraftHistoryEntry {
  const DraftHistoryEntry({required this.id, required this.createdAt, required this.request, required this.draftJson, this.itineraryId});
  final String id;
  final DateTime createdAt;
  final DraftRequest request;
  /// Bản nháp theo đúng dạng JSON của API (đã gồm các chỉnh sửa của người dùng).
  final Map<String, dynamic> draftJson;
  /// Id lịch trình khi bản nháp đã được lưu.
  final String? itineraryId;

  /// Mỗi lần gọi trả một bản nháp mới (bản nháp có thể bị sửa trên màn hình).
  ItineraryDraft get draft => ItineraryDraft.fromJson(draftJson);

  DraftHistoryEntry copyWith({Map<String, dynamic>? draftJson, String? itineraryId}) => DraftHistoryEntry(
      id: id, createdAt: createdAt, request: request, draftJson: draftJson ?? this.draftJson, itineraryId: itineraryId ?? this.itineraryId);

  Map<String, dynamic> toJson() => {
        'id': id,
        'createdAt': createdAt.toUtc().toIso8601String(),
        'request': request.toJson(),
        'draft': draftJson,
        'itineraryId': ?itineraryId,
      };

  factory DraftHistoryEntry.fromJson(Map<String, dynamic> j) => DraftHistoryEntry(
        id: j['id'] as String,
        createdAt: DateTime.parse(j['createdAt'] as String),
        request: DraftRequest.fromJson(Map<String, dynamic>.from(j['request'] as Map)),
        draftJson: Map<String, dynamic>.from(j['draft'] as Map),
        itineraryId: j['itineraryId'] as String?,
      );
}

/// Nơi lưu lịch sử (Hive trên máy; bộ nhớ tạm trong test). Một chuỗi JSON cho mỗi tài khoản.
abstract class DraftHistoryStore {
  String? read(String userId);
  Future<void> write(String userId, String? json);
}

class HiveDraftHistoryStore implements DraftHistoryStore {
  @override
  String? read(String userId) => LocalStore.box(LocalStore.aiDrafts).get(userId) as String?;

  @override
  Future<void> write(String userId, String? json) {
    final box = LocalStore.box(LocalStore.aiDrafts);
    return json == null ? box.delete(userId) : box.put(userId, json);
  }
}

class MemoryDraftHistoryStore implements DraftHistoryStore {
  final data = <String, String>{};
  @override
  String? read(String userId) => data[userId];
  @override
  Future<void> write(String userId, String? json) async => json == null ? data.remove(userId) : data[userId] = json;
}

final draftHistoryStoreProvider = Provider<DraftHistoryStore>((ref) => HiveDraftHistoryStore());

final draftHistoryProvider = NotifierProvider<DraftHistoryController, List<DraftHistoryEntry>>(DraftHistoryController.new);

/// Mới nhất trước, tối đa [maxEntries] mục cho mỗi tài khoản.
class DraftHistoryController extends Notifier<List<DraftHistoryEntry>> {
  static const maxEntries = 20;

  String? get _userId => ref.read(authControllerProvider).value?.user?.id;

  @override
  List<DraftHistoryEntry> build() {
    final userId = ref.watch(authControllerProvider.select((a) => a.value?.user?.id));
    if (userId == null) return const [];
    final raw = ref.read(draftHistoryStoreProvider).read(userId);
    if (raw == null) return const [];
    try {
      return [for (final e in jsonDecode(raw) as List) DraftHistoryEntry.fromJson(Map<String, dynamic>.from(e as Map))];
    } catch (_) {
      return const []; // dữ liệu hỏng: bỏ qua, lần lưu sau ghi đè
    }
  }

  Future<void> _persist(List<DraftHistoryEntry> entries) async {
    state = entries;
    final userId = _userId;
    if (userId == null) return;
    await ref.read(draftHistoryStoreProvider).write(userId, entries.isEmpty ? null : jsonEncode([for (final e in entries) e.toJson()]));
  }

  /// Thêm một lượt hỏi – đáp, trả về id của mục.
  Future<String> add(DraftRequest request, ItineraryDraft draft) async {
    final now = DateTime.now();
    final id = now.microsecondsSinceEpoch.toString();
    final entry = DraftHistoryEntry(id: id, createdAt: now, request: request, draftJson: draft.toJson());
    await _persist([entry, ...state].take(maxEntries).toList());
    return id;
  }

  /// Ghi lại bản nháp sau khi người dùng sửa, hoặc đánh dấu đã lưu thành lịch trình.
  Future<void> update(String id, ItineraryDraft draft, {String? itineraryId}) async {
    if (!state.any((e) => e.id == id)) return;
    await _persist([
      for (final e in state) e.id == id ? e.copyWith(draftJson: draft.toJson(), itineraryId: itineraryId) : e,
    ]);
  }

  Future<void> remove(String id) => _persist([for (final e in state) if (e.id != id) e]);

  Future<void> clear() => _persist(const []);
}

/// Lịch sử lịch trình AI dạng hội thoại: yêu cầu của bạn (bên phải) và bản nháp AI trả về (bên trái).
/// Bấm vào câu trả lời để mở lại bản nháp trên màn hình Lịch trình AI.
class DraftHistoryScreen extends ConsumerWidget {
  const DraftHistoryScreen({super.key});

  Future<void> _clear(BuildContext context, WidgetRef ref) async {
    final ok = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        content: const Text(S.aiHistoryClearConfirm),
        actions: [
          TextButton(onPressed: () => Navigator.pop(context, false), child: const Text(S.cancel)),
          TextButton(
            style: TextButton.styleFrom(foregroundColor: TourVColors.danger),
            onPressed: () => Navigator.pop(context, true),
            child: const Text(S.aiHistoryClear),
          ),
        ],
      ),
    );
    if (ok == true) await ref.read(draftHistoryProvider.notifier).clear();
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final entries = ref.watch(draftHistoryProvider);
    final theme = Theme.of(context);
    return Scaffold(
      appBar: AppBar(title: const Text(S.aiHistoryTitle), actions: [
        if (entries.isNotEmpty)
          IconButton(
            key: const Key('ai_history_clear'),
            tooltip: S.aiHistoryClear,
            icon: const Icon(Icons.delete_sweep_outlined),
            onPressed: () => _clear(context, ref),
          ),
      ]),
      body: entries.isEmpty
          ? const Center(child: Padding(padding: EdgeInsets.all(32), child: Text(S.aiHistoryEmpty, textAlign: TextAlign.center)))
          : ListView(
              padding: const EdgeInsets.fromLTRB(12, 8, 12, 24),
              children: [
                Text(S.aiHistoryOnDevice(DraftHistoryController.maxEntries), style: theme.textTheme.labelSmall, textAlign: TextAlign.center),
                const SizedBox(height: 8),
                // Cũ nhất ở trên, mới nhất ở dưới như một cuộc trò chuyện.
                for (final e in entries.reversed) _Turn(entry: e),
              ],
            ),
    );
  }
}

String purposeLabel(String? purpose) => switch (purpose) {
      'sightseeing' => S.purposeSightseeing,
      'food' => S.purposeFood,
      'nature' => S.purposeNature,
      'culture' => S.purposeCulture,
      _ => S.purposeMixed,
    };

/// Tóm tắt yêu cầu, ví dụ "Lâm Đồng · 3 ngày (11/12 – 13/12) · Thiên nhiên · Ngân sách 2.000.000 đ".
String requestSummary(DraftRequest r) => [
      r.provinceName,
      S.aiHistoryDays(r.days, formatDay(r.start).substring(0, 5), formatDay(r.end).substring(0, 5)),
      purposeLabel(r.purpose),
      if (r.peopleCount > 1) S.peopleCountValue(r.peopleCount),
      if (r.budget != null) '${S.budget} ${formatVnd(r.budget!)}',
      if (r.destination != null) '${S.specificPlace}: ${r.destination}',
    ].join(' · ');

class _Turn extends ConsumerWidget {
  const _Turn({required this.entry});
  final DraftHistoryEntry entry;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final theme = Theme.of(context);
    final draft = entry.draft;
    final places = draft.days.fold<int>(0, (n, d) => n + d.items.length);
    final km = draft.days.fold<double>(0, (n, d) => n + d.km);
    final local = entry.createdAt.toLocal();
    return Padding(
      key: Key('ai_history_${entry.id}'),
      padding: const EdgeInsets.only(bottom: 16),
      child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        Center(
          child: Text('${formatDay(local)} ${local.hour.toString().padLeft(2, '0')}:${local.minute.toString().padLeft(2, '0')}',
              style: theme.textTheme.labelSmall),
        ),
        const SizedBox(height: 4),
        // Yêu cầu của người dùng
        Align(
          alignment: Alignment.centerRight,
          child: ConstrainedBox(
            constraints: const BoxConstraints(maxWidth: 320),
            child: DecoratedBox(
              decoration: BoxDecoration(color: TourVColors.primary, borderRadius: BorderRadius.circular(14)),
              child: Padding(
                padding: const EdgeInsets.all(10),
                child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text(requestSummary(entry.request), style: const TextStyle(color: Colors.white)),
                  if (entry.request.note != null)
                    Padding(
                      padding: const EdgeInsets.only(top: 4),
                      child: Text('${S.aiNote}: ${entry.request.note}', style: const TextStyle(color: Colors.white70)),
                    ),
                ]),
              ),
            ),
          ),
        ),
        const SizedBox(height: 6),
        // Câu trả lời của AI
        Align(
          alignment: Alignment.centerLeft,
          child: ConstrainedBox(
            constraints: const BoxConstraints(maxWidth: 340),
            child: Card(
              margin: EdgeInsets.zero,
              clipBehavior: Clip.antiAlias,
              child: InkWell(
                key: Key('ai_history_open_${entry.id}'),
                onTap: () => Navigator.of(context).pop(entry),
                child: Padding(
                  padding: const EdgeInsets.fromLTRB(12, 10, 4, 6),
                  child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                    Row(children: [
                      const Icon(Icons.auto_awesome, size: 18, color: TourVColors.primary),
                      const SizedBox(width: 6),
                      Expanded(child: Text(draft.title, style: theme.textTheme.titleSmall)),
                      PopupMenuButton<String>(
                        key: Key('ai_history_menu_${entry.id}'),
                        onSelected: (v) => ref.read(draftHistoryProvider.notifier).remove(entry.id),
                        itemBuilder: (_) => const [PopupMenuItem(value: 'delete', child: Text(S.aiHistoryDelete))],
                      ),
                    ]),
                    Text(S.aiHistoryReply(places, km.toStringAsFixed(1)), style: theme.textTheme.bodySmall),
                    if (draft.summary != null)
                      Padding(
                        padding: const EdgeInsets.only(top: 4),
                        child: Text(draft.summary!, maxLines: 3, overflow: TextOverflow.ellipsis),
                      ),
                    for (final d in draft.days)
                      Padding(
                        padding: const EdgeInsets.only(top: 4),
                        child: Text('${S.dayLabel(d.day)}: ${d.items.map((i) => i.name).join(', ')}',
                            maxLines: 2, overflow: TextOverflow.ellipsis, style: theme.textTheme.bodySmall),
                      ),
                    const SizedBox(height: 6),
                    Wrap(spacing: 8, crossAxisAlignment: WrapCrossAlignment.center, children: [
                      Text(S.aiHistoryReopen, style: theme.textTheme.labelMedium?.copyWith(color: TourVColors.primary)),
                      if (entry.itineraryId != null)
                        ActionChip(
                          key: Key('ai_history_saved_${entry.id}'),
                          avatar: const Icon(Icons.check_circle_outline, size: 16),
                          label: const Text(S.aiHistorySaved),
                          onPressed: () => context.push('/itineraries/${entry.itineraryId}'),
                        ),
                    ]),
                  ]),
                ),
              ),
            ),
          ),
        ),
      ]),
    );
  }
}
