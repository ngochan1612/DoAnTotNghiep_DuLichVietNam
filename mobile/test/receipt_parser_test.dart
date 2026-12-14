import 'package:flutter_test/flutter_test.dart';
import 'package:tourv_mobile/features/places/domain/receipt_parser.dart';

void main() {
  group('ReceiptParser.amounts', () {
    test('reads Vietnamese thousand separators and skips dates, times and phone numbers', () {
      expect(ReceiptParser.amounts('Phở bò 2 x 45.000 90.000'), [45000, 90000]);
      expect(ReceiptParser.amounts('Tổng: 1,245,000 đ'), [1245000]);
      expect(ReceiptParser.amounts('Cà phê 35 000'), [35000]);
      expect(ReceiptParser.amounts('120000đ'), [120000]);
      expect(ReceiptParser.amounts('Total 250.000,00'), [250000]);
      expect(ReceiptParser.amounts('06/12/2026 14:35 ĐT 0901234567'), isEmpty);
      expect(ReceiptParser.amounts('Bàn 12 SL 2'), isEmpty, reason: 'below 1 000 đ is not a price');
    });
  });

  group('ReceiptParser.total', () {
    test('the amount to pay wins over the subtotal and the cash given', () {
      final lines = [
        'QUÁN PHỞ HÀ NỘI',
        'ĐT: 0901234567',
        'Phở bò 2 x 45.000 90.000',
        'Trà đá 2 x 5.000 10.000',
        'Tổng tiền hàng 100.000',
        'Giảm giá 10.000',
        'Khách phải trả 90.000',
        'Tiền khách đưa 200.000',
        'Tiền thối 110.000',
      ];
      expect(ReceiptParser.total(lines), 90000);
    });

    test('the amount may sit on the line under its label', () {
      expect(ReceiptParser.total(['TỔNG CỘNG', '245.000 VND', 'Cảm ơn quý khách']), 245000);
    });

    test('labels are matched without accents and as whole words', () {
      expect(ReceiptParser.total(['Tong cong: 75,000']), 75000);
      // "tổng" inside another word does not count; falls back to the biggest amount
      expect(ReceiptParser.total(['Tongkho 12.000', 'Cơm gà 55.000']), 55000);
    });

    test('without any label the biggest amount is used, never a phone number', () {
      expect(ReceiptParser.total(['Hotline 1900 6000', 'Vé người lớn 150.000', 'Vé trẻ em 75.000']), 150000);
    });

    test('nothing readable gives null', () {
      expect(ReceiptParser.total(['Cảm ơn quý khách', 'Hẹn gặp lại']), isNull);
      expect(ReceiptParser.total(const []), isNull);
    });

    test('real Vietnamese total lines containing VAT, discount, cash or SL are not skipped', () {
      expect(ReceiptParser.total(['Tổng thanh toán (đã gồm VAT): 220.000']), 220000);
      expect(ReceiptParser.total(['Tổng cộng sau giảm giá: 180.000']), 180000);
      expect(ReceiptParser.total(['Thanh toán tiền mặt: 150.000']), 150000);
      expect(ReceiptParser.total(['Tổng tiền (SL 3): 120.000']), 120000);
      // Pure tax/discount totals must still be rejected in favour of the real payable total.
      expect(ReceiptParser.total(['Tổng giảm giá: 20.000', 'Tổng VAT: 15.000', 'Phải trả: 165.000']), 165000);
    });

    test('formatted phones, ISO dates, bank accounts and mixed separators are not misread as totals', () {
      expect(ReceiptParser.amounts('ĐT: 0901 234 567 · 0901.234.567 · +84 90 123 456'), isEmpty);
      expect(ReceiptParser.amounts('Ngày: 2026-12-10 14:35:20'), isEmpty);
      expect(ReceiptParser.amounts('12.345 678'), [12345], reason: 'mixed dot and space separators must not merge');
      expect(ReceiptParser.amounts('50.0006'), [50000], reason: 'ML Kit Latin misread of glued đ after .000');
      expect(ReceiptParser.total(['STK: 1903 1234 5678', 'Ma GD: 84729103', 'Bún bò 65.000']), 65000);
    });
  });

  test('rows join a label and its amount printed on the same line of the receipt', () {
    final rows = ReceiptParser.rows(const [
      OcrLine('90.000', left: 300, top: 402, bottom: 422),
      OcrLine('Phở bò', left: 10, top: 300, bottom: 320),
      OcrLine('Tổng cộng', left: 10, top: 400, bottom: 420),
      OcrLine('90.000', left: 300, top: 301, bottom: 321),
    ]);
    expect(rows, ['Phở bò 90.000', 'Tổng cộng 90.000']);
    expect(ReceiptParser.total(rows), 90000);

    // Slightly tilted receipt (~13 px shift on 20 px line height) still joins label and price.
    final tilted = ReceiptParser.rows(const [
      OcrLine('Tổng cộng', left: 10, top: 200, bottom: 220),
      OcrLine('150.000', left: 300, top: 213, bottom: 233),
    ]);
    expect(tilted, ['Tổng cộng 150.000']);
    expect(ReceiptParser.total(tilted), 150000);
  });
}
