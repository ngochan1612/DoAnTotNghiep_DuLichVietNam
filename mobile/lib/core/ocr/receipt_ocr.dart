import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:google_mlkit_text_recognition/google_mlkit_text_recognition.dart';

import '../../features/places/domain/receipt_parser.dart';

/// Đọc tổng tiền trên ảnh hóa đơn bằng ML Kit ngay trên điện thoại (không cần mạng, không gửi ảnh cho bên thứ ba).
/// Lỗi hoặc không đọc được thì trả null: người dùng vẫn tự nhập giá như cũ.
abstract class ReceiptOcr {
  Future<int?> readTotal(String imagePath);
}

final receiptOcrProvider = Provider<ReceiptOcr>((_) => MlKitReceiptOcr());

class MlKitReceiptOcr implements ReceiptOcr {
  @override
  Future<int?> readTotal(String imagePath) async {
    final recognizer = TextRecognizer(script: TextRecognitionScript.latin);
    try {
      final text = await recognizer.processImage(InputImage.fromFilePath(imagePath));
      final lines = [
        for (final block in text.blocks)
          for (final line in block.lines)
            OcrLine(line.text, left: line.boundingBox.left, top: line.boundingBox.top, bottom: line.boundingBox.bottom),
      ];
      return ReceiptParser.total(ReceiptParser.rows(lines));
    } catch (e) {
      debugPrint('OCR hóa đơn lỗi: $e');
      return null;
    } finally {
      await recognizer.close();
    }
  }
}
