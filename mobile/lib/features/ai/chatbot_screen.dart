import 'package:dio/dio.dart';
import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../core/api/api_client.dart';
import '../../core/api/api_exception.dart';
import '../../core/l10n/strings_vi.dart';
import '../../core/theme/app_theme.dart';
import '../auth/presentation/providers/auth_controller.dart';

/// Địa điểm có trong TourV được trợ lý nhắc tới (bấm để mở chi tiết).
class ChatPlace {
  const ChatPlace({required this.id, required this.name, required this.categoryName, this.provinceName});
  final String id;
  final String name;
  final String categoryName;
  final String? provinceName;
  factory ChatPlace.fromJson(Map<String, dynamic> j) => ChatPlace(
      id: j['id'] as String, name: j['name'] as String, categoryName: j['categoryName'] as String? ?? '', provinceName: j['provinceName'] as String?);
}

class ChatMessage {
  const ChatMessage({required this.fromUser, required this.text, this.places = const []});
  final bool fromUser;
  final String text;
  final List<ChatPlace> places;
  Map<String, dynamic> toJson() => {'role': fromUser ? 'user' : 'assistant', 'content': text};
}

class ChatReply {
  const ChatReply({required this.answer, required this.places});
  final String answer;
  final List<ChatPlace> places;
  factory ChatReply.fromJson(Map<String, dynamic> j) => ChatReply(
        answer: j['answer'] as String? ?? '',
        places: (j['places'] as List? ?? const []).map((e) => ChatPlace.fromJson(Map<String, dynamic>.from(e as Map))).toList(),
      );
}

final chatRepositoryProvider = Provider<ChatRepository>((ref) => ChatRepository(ref.watch(dioProvider)));

class ChatRepository {
  ChatRepository(this._dio);
  final Dio _dio;

  /// CB01: gửi 10 tin gần nhất (lịch sử chỉ giữ trên máy). Llama có thể mất vài chục giây.
  Future<ChatReply> ask(List<ChatMessage> conversation) async {
    try {
      final last = conversation.length > 10 ? conversation.sublist(conversation.length - 10) : conversation;
      final r = await _dio.post('/api/v1/ai/chat',
          data: {'messages': [for (final m in last) m.toJson()]},
          options: Options(receiveTimeout: const Duration(minutes: 3), sendTimeout: const Duration(seconds: 30)));
      return ChatReply.fromJson(Map<String, dynamic>.from(r.data as Map));
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }
}

class ChatState {
  const ChatState({this.messages = const [], this.sending = false, this.error});
  final List<ChatMessage> messages;
  final bool sending;
  final String? error;
}

/// Cuộc trò chuyện chỉ nằm trong bộ nhớ của app (không lưu lên máy chủ), mất khi đóng app hoặc bấm "Cuộc trò chuyện mới".
final chatControllerProvider = NotifierProvider<ChatController, ChatState>(ChatController.new);

class ChatController extends Notifier<ChatState> {
  @override
  ChatState build() {
    ref.watch(authControllerProvider.select((a) => a.value?.user?.id));
    return const ChatState();
  }

  Future<bool> send(String text) async {
    final question = text.trim();
    if (question.isEmpty || state.sending) return false;
    final conversation = [...state.messages, ChatMessage(fromUser: true, text: question)];
    state = ChatState(messages: conversation, sending: true);
    try {
      final reply = await ref.read(chatRepositoryProvider).ask(conversation);
      if (!ref.mounted) return false;
      state = ChatState(messages: [...conversation, ChatMessage(fromUser: false, text: reply.answer, places: reply.places)]);
      return true;
    } on ApiException catch (e) {
      if (!ref.mounted) return false;
      // Remove the failed turn from sent history; the screen puts it back into the input box for easy retry.
      state = ChatState(messages: state.messages.sublist(0, state.messages.length - 1), error: e.message);
      return false;
    }
  }

  void clear() => state = const ChatState();
}

/// CB01: trợ lý tư vấn du lịch, chỉ gợi ý địa điểm có trong TourV.
class ChatbotScreen extends ConsumerStatefulWidget {
  const ChatbotScreen({super.key, this.initialQuestion});

  /// Câu hỏi điền sẵn (ví dụ từ menu ⋯ của bài viết); người dùng sửa rồi tự bấm gửi.
  final String? initialQuestion;
  @override
  ConsumerState<ChatbotScreen> createState() => _ChatbotScreenState();
}

class _ChatbotScreenState extends ConsumerState<ChatbotScreen> {
  late final _input = TextEditingController(text: widget.initialQuestion?.trim() ?? '');

  @override
  void dispose() {
    _input.dispose();
    super.dispose();
  }

  Future<void> _send([String? preset]) async {
    final text = (preset ?? _input.text).trim();
    if (text.isEmpty) return;
    if (preset == null) _input.clear();
    final ok = await ref.read(chatControllerProvider.notifier).send(text);
    if (!ok && mounted && _input.text.trim().isEmpty) {
      _input.text = text;
      _input.selection = TextSelection.collapsed(offset: text.length);
    }
  }

  @override
  Widget build(BuildContext context) {
    final chat = ref.watch(chatControllerProvider);
    ref.listen(chatControllerProvider.select((s) => s.error), (_, error) {
      if (error != null) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(error)));
    });
    final items = chat.messages.reversed.toList();
    return Scaffold(
      appBar: AppBar(
        title: const Text(S.chatbot),
        actions: [
          if (chat.messages.isNotEmpty)
            IconButton(
              tooltip: S.chatNew,
              onPressed: chat.sending ? null : () => ref.read(chatControllerProvider.notifier).clear(),
              icon: const Icon(Icons.add_comment_outlined),
            ),
        ],
      ),
      body: Column(children: [
        Expanded(
          child: chat.messages.isEmpty
              ? _Welcome(onAsk: _send)
              : ListView.builder(
                  reverse: true,
                  padding: const EdgeInsets.all(12),
                  itemCount: items.length + (chat.sending ? 1 : 0),
                  itemBuilder: (context, i) {
                    if (chat.sending && i == 0) return const ChatBubble(message: ChatMessage(fromUser: false, text: S.chatThinking), pending: true);
                    return ChatBubble(message: items[chat.sending ? i - 1 : i]);
                  },
                ),
        ),
        SafeArea(
          top: false,
          child: Padding(
            padding: const EdgeInsets.fromLTRB(12, 4, 8, 8),
            child: Row(children: [
              Expanded(
                child: TextField(
                  key: const Key('chat_input'),
                  controller: _input,
                  minLines: 1,
                  maxLines: 4,
                  maxLength: 1000,
                  textInputAction: TextInputAction.send,
                  onSubmitted: (_) => _send(),
                  decoration: const InputDecoration(hintText: S.chatHint, counterText: ''),
                ),
              ),
              IconButton.filled(
                key: const Key('chat_send'),
                tooltip: S.send,
                onPressed: chat.sending ? null : _send,
                icon: const Icon(Icons.send),
              ),
            ]),
          ),
        ),
      ]),
    );
  }
}

class _Welcome extends StatelessWidget {
  const _Welcome({required this.onAsk});
  final void Function(String) onAsk;

  @override
  Widget build(BuildContext context) => ListView(padding: const EdgeInsets.all(24), children: [
        const Icon(Icons.support_agent, size: 56, color: TourVColors.primary),
        const SizedBox(height: 12),
        Text(S.chatWelcome, textAlign: TextAlign.center, style: Theme.of(context).textTheme.titleMedium),
        const SizedBox(height: 8),
        Text(S.chatPrivacy, textAlign: TextAlign.center, style: Theme.of(context).textTheme.bodySmall),
        const SizedBox(height: 16),
        Wrap(spacing: 8, runSpacing: 8, alignment: WrapAlignment.center, children: [
          for (final q in S.chatExamples) ActionChip(label: Text(q), onPressed: () => onAsk(q)),
        ]),
      ]);
}

/// Một tin nhắn; tin của trợ lý kèm các địa điểm TourV được nhắc tới.
class ChatBubble extends StatelessWidget {
  const ChatBubble({super.key, required this.message, this.pending = false});
  final ChatMessage message;
  final bool pending;

  @override
  Widget build(BuildContext context) {
    final mine = message.fromUser;
    return Align(
      alignment: mine ? Alignment.centerRight : Alignment.centerLeft,
      child: ConstrainedBox(
        constraints: BoxConstraints(maxWidth: MediaQuery.sizeOf(context).width * 0.85),
        child: Container(
          margin: const EdgeInsets.symmetric(vertical: 4),
          padding: const EdgeInsets.all(12),
          decoration: BoxDecoration(
            color: mine ? TourVColors.primary : TourVColors.field,
            borderRadius: BorderRadius.circular(16),
          ),
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, mainAxisSize: MainAxisSize.min, children: [
            if (pending)
              const Row(mainAxisSize: MainAxisSize.min, children: [
                SizedBox(width: 14, height: 14, child: CircularProgressIndicator(strokeWidth: 2)),
                SizedBox(width: 8),
                Text(S.chatThinking),
              ])
            else
              Text(message.text, style: TextStyle(color: mine ? Colors.white : null)),
            if (message.places.isNotEmpty) ...[
              const SizedBox(height: 8),
              Wrap(spacing: 6, runSpacing: 6, children: [
                for (final p in message.places)
                  ActionChip(
                    avatar: const Icon(Icons.place, size: 16, color: TourVColors.primary),
                    label: Text(p.name),
                    onPressed: () => context.push('/places/${p.id}'),
                  ),
              ]),
            ],
          ]),
        ),
      ),
    );
  }
}
