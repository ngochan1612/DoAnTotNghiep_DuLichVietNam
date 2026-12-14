/// AI02 (chốt 12/12/2026): khi gõ ô Ghi chú / Nơi cụ thể, app gợi ý tên địa điểm có trong TourV của tỉnh đã chọn
/// (vd gõ "Xẻo Quýt" → "Xeo quyt relic site"); bấm gợi ý thì thay cụm đang gõ bằng đúng tên trong TourV, để backend
/// nhận ra địa điểm và giữ đúng ngày. Phần này chỉ tách cụm đang gõ, thuần Dart để test.
library;

/// Cụm tên địa điểm đang gõ: vị trí [start]–[end] trong ô và chữ để tìm [query].
class NoteFragment {
  const NoteFragment(this.start, this.end, this.query);
  final int start;
  final int end;
  final String query;
}

/// Tìm ít nhất 3 chữ cái mới gợi ý.
const noteSuggestMinLength = 3;

/// Dấu ngắt câu/ý: cụm tên không vượt qua các dấu này.
final _separator = RegExp(r'[.,;:!?\n()]');

/// Từ đứng trước tên địa điểm ("ngày 2 đi ...", "sáng ghé ...", "rồi tới ..."): cụm tên bắt đầu sau từ cuối cùng
/// trong số này. Có cả dạng không dấu vì nhiều người gõ không dấu.
final _lead = RegExp(
  r'(^|\s)(ngày\s+(\d{1,2}|đầu|cuối|cuoi|dau)|ngay\s+(\d{1,2}|đầu|cuối|cuoi|dau)|\d{1,2}/\d{1,2}|đi|di|ghé|ghe|tới|toi|đến|thăm|tham|qua|và|va|rồi|roi|sau\s+đó|sau\s+do|sáng|sang|trưa|trua|chiều|chieu|tối|buổi|buoi|muốn|muon|ở|o)(?=\s|$)',
  caseSensitive: false,
  unicode: true,
);

/// Cụm đang gõ ngay trước con trỏ [cursor] trong [text], hoặc null khi quá ngắn.
/// [wholeField] = true cho ô Nơi cụ thể (cả ô là một tên).
NoteFragment? noteFragmentAt(String text, int cursor, {bool wholeField = false}) {
  if (cursor < 0 || cursor > text.length) cursor = text.length;
  var start = 0;
  if (!wholeField) {
    final before = text.substring(0, cursor);
    for (final m in _separator.allMatches(before)) {
      start = m.end;
    }
    final segment = before.substring(start);
    var leadEnd = 0;
    for (final m in _lead.allMatches(segment)) {
      leadEnd = m.end;
    }
    start += leadEnd;
  }
  // Bỏ khoảng trắng đầu; cụm phải kết thúc ở con trỏ (đang gõ dở).
  while (start < cursor && text[start].trim().isEmpty) {
    start++;
  }
  final query = text.substring(start, cursor).trim();
  final letters = query.runes.where((r) => String.fromCharCode(r).toLowerCase() != String.fromCharCode(r).toUpperCase());
  if (letters.length < noteSuggestMinLength) return null;
  return NoteFragment(start, cursor, query);
}

/// Thay cụm [fragment] bằng [name]; trả nội dung mới và vị trí con trỏ (sau tên, kèm một khoảng trắng nếu cần).
({String text, int cursor}) applyNoteSuggestion(String text, NoteFragment fragment, String name) {
  final after = text.substring(fragment.end);
  final space = after.isEmpty || !after.startsWith(RegExp(r'[\s.,;:!?)]')) ? ' ' : '';
  final result = '${text.substring(0, fragment.start)}$name$space$after';
  return (text: result, cursor: fragment.start + name.length + space.length);
}
