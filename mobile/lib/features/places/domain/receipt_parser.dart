/// Đọc tổng tiền từ chữ nhận dạng được trên ảnh hóa đơn (chốt 06/12/2026).
/// OCR chạy trên máy (ML Kit), ảnh không gửi đi đâu ngoài việc tải hóa đơn lên như trước; số đọc được chỉ điền sẵn vào
/// ô Giá, người dùng phải kiểm tra lại. Phần này là Dart thuần để kiểm thử.
library;

/// Một dòng chữ OCR kèm vị trí trên ảnh (pixel).
class OcrLine {
  const OcrLine(this.text, {required this.left, required this.top, required this.bottom});
  final String text;
  final double left;
  final double top;
  final double bottom;
  double get centerY => (top + bottom) / 2;
  double get height => bottom - top;
}

class ReceiptParser {
  static const minAmount = 1000;
  static const maxAmount = 100000000;

  /// Ghép các dòng nằm cùng hàng (nhãn bên trái, số tiền bên phải thường bị ML Kit tách thành hai khối).
  /// So theo trung bình trục Y và phần chồng lấp chiều cao để ảnh chụp hơi nghiêng vẫn ghép đúng hàng.
  static List<String> rows(List<OcrLine> lines) {
    final sorted = [...lines]..sort((a, b) => a.centerY.compareTo(b.centerY));
    final rows = <List<OcrLine>>[];
    for (final l in sorted) {
      final last = rows.isEmpty ? null : rows.last;
      if (last != null) {
        final avgY = last.fold<double>(0, (s, x) => s + x.centerY) / last.length;
        final refH = last.fold<double>(l.height, (h, x) => x.height > h ? x.height : h);
        final overlapTop = last.fold<double>(l.top, (v, x) => x.top > v ? x.top : v);
        final overlapBottom = last.fold<double>(l.bottom, (v, x) => x.bottom < v ? x.bottom : v);
        final overlap = overlapBottom - overlapTop;
        final sameRow = (l.centerY - avgY).abs() <= refH * 0.7 || (refH > 0 && overlap >= refH * 0.35);
        if (sameRow) {
          last.add(l);
          continue;
        }
      }
      rows.add([l]);
    }
    return [
      for (final r in rows) (r..sort((a, b) => a.left.compareTo(b.left))).map((l) => l.text).join(' '),
    ];
  }

  // Từ khóa đã bỏ dấu, theo thứ tự ưu tiên: số khách phải trả cuối cùng trước, rồi tổng cộng.
  static const _finalKeys = ['can thanh toan', 'phai thanh toan', 'khach phai tra', 'phai tra', 'thanh toan', 'grand total', 'amount due'];
  static const _totalKeys = ['tong cong', 'tong tien', 'tong thanh toan', 'tong so tien', 'cong tien', 'total', 'tong'];
  // Dòng chắc chắn KHÔNG phải tổng tiền ngay cả khi chứa từ "tổng" hoặc "thanh toán".
  static const _hardSkipKeys = [
    'tien khach dua', 'khach dua', 'tien khach', 'tra lai', 'tien thua', 'tien thoi', 'change',
    'tong giam gia', 'tong chiet khau', 'tong thue', 'tong vat', 'tong tien thue', 'tong tien vat', 'tong so luong', 'tong sl',
    'mst', 'ma so thue', 'ma so', 'sdt', 'dien thoai', 'tel', 'hotline',
    'so hd', 'so hoa don', 'ma hd', 'ma don', 'ma gd', 'giao dich', 'ref',
    'stk', 'so tai khoan', 'tai khoan', 'wifi', 'wi-fi', 'mat khau', 'pass',
  ];
  // Dòng phụ (giảm giá, VAT, tiền mặt, số lượng): chỉ loại khi đứng một mình (không kèm nhãn tổng/thanh toán) hoặc ở bước fallback.
  static const _softSkipKeys = [
    'tien mat', 'cash', 'giam gia', 'chiet khau', 'discount', 'vat', 'thue', 'so luong', 'sl',
  ];

  // Chuẩn hóa lỗi ML Kit Latin hay đọc nhầm ký tự "đ" dính sát nhóm .000/,000 thành số 6 (vd 50.000đ -> 50.0006).
  static final _gluedDongMisread = RegExp(r'(?<![\d.,])(\d{1,3}(?:\.\d{3})+|(?:\d{1,3}(?:,\d{3})+))(?<=[.,]000)6(?![\d])');
  // Không cho trộn lẫn dấu chấm, dấu phẩy và dấu cách trong cùng một con số.
  static final _amount = RegExp(
    r'(?<![\d.,])(\d{1,3}(?:\.\d{3})+|\d{1,3}(?:,\d{3})+|\d{1,3}(?: \d{3})+|\d{4,9})(?:[.,]\d{1,2})?(?![\d])',
  );
  // Số điện thoại VN viết liền hoặc có dấu cách/chấm/gạch (0901 234 567, 0901.234.567, +84 901 234 567) và tổng đài 1800/1900.
  static final _phone = RegExp(r'(?<!\d)(?:(?:\+?84|0)(?:[\s.\-]?\d){8,10}|1[89]00[\s.\-]?\d{4})(?!\d)');
  // Ngày dd/mm/yyyy, yyyy-mm-dd, yyyy/mm/dd và giờ HH:mm(:ss).
  static final _date = RegExp(r'\b\d{4}[/-]\d{1,2}[/-]\d{1,2}\b|\b\d{1,2}[/-]\d{1,2}[/-]\d{2,4}\b|\b\d{1,2}:\d{2}(?::\d{2})?\b');

  /// Số tiền trong một dòng (bỏ ngày giờ, số điện thoại), giữ thứ tự trái sang phải.
  static List<int> amounts(String line) {
    final cleaned = line
        .replaceAll(_date, ' ')
        .replaceAll(_phone, ' ')
        .replaceAllMapped(_gluedDongMisread, (m) => m.group(1)!);
    return [
      for (final m in _amount.allMatches(cleaned))
        if (int.tryParse(m.group(1)!.replaceAll(RegExp(r'\D'), '')) case final v? when v >= minAmount && v <= maxAmount) v,
    ];
  }

  /// Tổng tiền của hóa đơn, null nếu không đọc được. [lines] theo thứ tự từ trên xuống (đã ghép hàng).
  static int? total(List<String> lines) {
    final plain = [for (final l in lines) _plain(l)];
    bool hardSkip(String line) => _hardSkipKeys.any((k) => _hasWord(line, k));
    bool anySkip(String line) => hardSkip(line) || _softSkipKeys.any((k) => _hasWord(line, k));

    int? pick(List<String> keys) {
      int? found;
      for (var i = 0; i < plain.length; i++) {
        final line = plain[i];
        if (!keys.any((k) => _hasWord(line, k)) || hardSkip(line)) continue;
        var values = amounts(lines[i]);
        // Số tiền có thể nằm ở dòng ngay dưới nhãn.
        if (values.isEmpty && i + 1 < lines.length && !anySkip(plain[i + 1])) values = amounts(lines[i + 1]);
        // Dòng tổng ở cuối hóa đơn: lấy lần xuất hiện cuối cùng, số cuối dòng (cột thành tiền).
        if (values.isNotEmpty) found = values.last;
      }
      return found;
    }

    final result = pick(_finalKeys) ?? pick(_totalKeys);
    if (result != null) return result;
    // Không có nhãn: số lớn nhất của các dòng không bị loại.
    final all = [
      for (var i = 0; i < lines.length; i++)
        if (!anySkip(plain[i])) ...amounts(lines[i]),
    ];
    return all.isEmpty ? null : all.reduce((a, b) => a > b ? a : b);
  }

  static bool _hasWord(String text, String key) => RegExp('(^|[^a-z0-9])${RegExp.escape(key)}(\$|[^a-z0-9])').hasMatch(text);

  static String _plain(String s) {
    const from = 'àáảãạăằắẳẵặâầấẩẫậèéẻẽẹêềếểễệìíỉĩịòóỏõọôồốổỗộơờớởỡợùúủũụưừứửữựỳýỷỹỵđ';
    const to = 'aaaaaaaaaaaaaaaaaeeeeeeeeeeeiiiiiooooooooooooooooouuuuuuuuuuuyyyyyd';
    final lower = s.toLowerCase();
    final b = StringBuffer();
    for (final ch in lower.split('')) {
      final i = from.indexOf(ch);
      b.write(i < 0 ? ch : to[i]);
    }
    return b.toString();
  }
}
