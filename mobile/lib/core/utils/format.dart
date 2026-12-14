/// Định dạng số tiền VND kiểu Việt Nam: 50000 → "50.000 đ".
String formatVnd(num value) {
  final digits = value.round().abs().toString();
  final buf = StringBuffer();
  for (var i = 0; i < digits.length; i++) {
    if (i > 0 && (digits.length - i) % 3 == 0) buf.write('.');
    buf.write(digits[i]);
  }
  return '${value.round() < 0 ? '-' : ''}$buf đ';
}

String _two(int n) => n.toString().padLeft(2, '0');

/// Ngày dạng yyyy-MM-dd (kiểu DateOnly của backend).
String isoDate(DateTime d) => '${d.year.toString().padLeft(4, '0')}-${_two(d.month)}-${_two(d.day)}';

/// Ngày hiển thị: dd/MM/yyyy.
String formatDay(DateTime d) => '${_two(d.day)}/${_two(d.month)}/${d.year}';
