/// Số điện thoại tài khoản (không bắt buộc, riêng tư; chốt 04/12/2026). Giống quy tắc `VietnamPhone` ở backend:
/// chỉ nhận số di động Việt Nam 10 số bắt đầu 03, 05, 07, 08, 09; nhập kiểu 0xxxxxxxxx, +84xxxxxxxxx hoặc 84xxxxxxxxx,
/// cho phép dấu cách, chấm, gạch ngang. Trả về dạng 0xxxxxxxxx, hoặc null khi để trống hay không hợp lệ.
String? normalizeVietnamMobile(String? input) {
  final s = input?.trim() ?? '';
  if (s.isEmpty) return null;
  if (!RegExp(r'^[0-9 .+\-]+$').hasMatch(s)) return null;
  if (s.lastIndexOf('+') > 0) return null;
  var digits = s.replaceAll(RegExp(r'[^0-9]'), '');
  if (s.startsWith('+')) {
    if (!digits.startsWith('84')) return null;
    digits = '0${digits.substring(2)}';
  } else if (digits.length == 11 && digits.startsWith('84')) {
    digits = '0${digits.substring(2)}';
  }
  return RegExp(r'^0[35789][0-9]{8}$').hasMatch(digits) ? digits : null;
}

/// 0912345678 → "0912 345 678" để dễ đọc.
String formatVietnamMobile(String phone) =>
    phone.length == 10 ? '${phone.substring(0, 4)} ${phone.substring(4, 7)} ${phone.substring(7)}' : phone;
