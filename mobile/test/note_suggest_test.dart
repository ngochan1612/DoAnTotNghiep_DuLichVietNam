import 'package:flutter_test/flutter_test.dart';
import 'package:tourv_mobile/features/ai/note_suggest.dart';

/// AI02 (chốt 12/12/2026): gợi ý tên địa điểm trong TourV khi đang gõ ô Ghi chú / Nơi cụ thể.
void main() {
  String? query(String text, {bool whole = false}) => noteFragmentAt(text, text.length, wholeField: whole)?.query;

  test('the place name starts after the day and the verb', () {
    expect(query('Ngày 2 đi Xẻo Quýt'), 'Xẻo Quýt');
    expect(query('ngay 2 di xeo quyt'), 'xeo quyt');
    expect(query('Ngày 1 đi Chợ Bến Thành, ngày 2 ghé Địa đạo'), 'Địa đạo');
    expect(query('12/12 tới Hồ Gươm'), 'Hồ Gươm');
    expect(query('ngày cuối thăm Bảo tàng'), 'Bảo tàng');
    expect(query('Ngày 1 đi Chợ Bến Thành rồi tới Dinh'), 'Dinh');
  });

  test('a name with an accented word that looks like a lead word is kept', () {
    // "Đền" (temple) is not "đến" (to): the name stays whole.
    expect(query('ngày 2 đi Đền Hùng'), 'Đền Hùng');
  });

  test('nothing to suggest under 3 letters or right after a lead word', () {
    expect(query('Ngày 2 đi Xẻ'), isNull);
    expect(query('Ngày 2 đi '), isNull);
    expect(query('Ngày 2'), isNull);
    expect(query(''), isNull);
  });

  test('the specific place field is one name', () {
    expect(query('Chợ Cao Lãnh', whole: true), 'Chợ Cao Lãnh');
    expect(query('  Mẫu Sơn', whole: true), 'Mẫu Sơn');
  });

  test('picking a suggestion replaces only what is being typed', () {
    const text = 'Ngày 1 đi Chợ Bến Thành, ngày 2 đi Xẻo Quýt';
    final fragment = noteFragmentAt(text, text.length)!;
    final r = applyNoteSuggestion(text, fragment, 'Xeo quyt relic site');
    expect(r.text, 'Ngày 1 đi Chợ Bến Thành, ngày 2 đi Xeo quyt relic site ');
    expect(r.cursor, r.text.length);

    // typing in the middle: the rest of the note stays
    const middle = 'ngày 1 đi xeo quyt, ngày 2 đi Sa Đéc';
    final at = middle.indexOf(',');
    final f = noteFragmentAt(middle, at)!;
    expect(f.query, 'xeo quyt');
    final m = applyNoteSuggestion(middle, f, 'Xeo quyt relic site');
    expect(m.text, 'ngày 1 đi Xeo quyt relic site, ngày 2 đi Sa Đéc');
    expect(m.cursor, 'ngày 1 đi Xeo quyt relic site'.length);
  });
}
