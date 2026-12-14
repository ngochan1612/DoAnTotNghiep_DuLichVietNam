import 'package:flutter_test/flutter_test.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/features/safety/data/safety_repository.dart';

void main() {
  test('offline SOS SMS uses the same fixed template as the server (no AI)', () {
    // Same values as SosRulesTests on the backend.
    expect(
      S.sosSms('Lan Hồ', '10:15 22/11/2026', 11.9404, 108.4583, 42),
      '[TourV SOS] Lan Hồ cần trợ giúp khẩn cấp lúc 10:15 22/11/2026. '
      'Vị trí: https://maps.google.com/?q=11.940400,108.458300. Pin: 42%.',
    );
    expect(S.sosSms('Lan', '10:15 22/11/2026', 10, 106, null), endsWith('q=10.000000,106.000000.'));
  });

  test('location interval text', () {
    expect(S.sosNextUpdate(90), 'Cập nhật vị trí mỗi 1 phút');
    expect(S.sosNextUpdate(300), 'Cập nhật vị trí mỗi 5 phút');
  });

  test('SOS event from the API', () {
    final e = SosEvent.fromJson({
      'id': 's1',
      'user': {'id': 'u1', 'fullName': 'Vy'},
      'status': 'acknowledged',
      'startedAt': '2026-11-22T03:15:00Z',
      'expiresAt': '2026-11-22T04:15:00Z',
      'message': '[TourV SOS] ...',
      'lastLocation': {'latitude': 21.3, 'longitude': 104.4, 'batteryPercent': 12, 'recordedAt': '2026-11-22T03:15:00Z', 'isLastKnown': true},
      'acknowledgedBy': [
        {'id': 'u2', 'fullName': 'Xuân'},
      ],
      'nextUpdateSeconds': 300,
    });
    expect(e.isOpen, isTrue);
    expect(e.lastLocation!.isLastKnown, isTrue);
    expect(e.acknowledgedBy.single.fullName, 'Xuân');
    expect(S.sosStatus(e.status), 'Đã có người thấy');
  });

  test('hotline types keep the API order (112 first)', () {
    final list = [
      {'id': 1, 'name': 'Tổng đài khẩn cấp quốc gia', 'number': '112', 'type': 'national'},
      {'id': 9, 'name': 'Đường dây nóng du lịch', 'number': '0263 000', 'type': 'provinceTourism', 'provinceName': 'Lâm Đồng'},
    ].map(Hotline.fromJson).toList();
    expect(list.first.number, '112');
    expect(list.last.type, 'provinceTourism');
    expect(Hotline.fromJson(list.last.toJson()).provinceName, 'Lâm Đồng');
  });

  test('AT04: safety timer JSON and duration labels', () {
    final t = SafetyTimer.fromJson({
      'id': 't1', 'note': 'Leo núi', 'dueAt': '2026-12-01T10:00:00Z', 'status': 'overdue',
      'remindedAt': '2026-12-01T10:00:30Z', 'alertedAt': '2026-12-01T10:15:30Z', 'createdAt': '2026-12-01T08:00:00Z',
    });
    expect(t.status, 'overdue');
    expect(t.reminded, isTrue);
    expect(t.alerted, isTrue);
    expect(S.hoursLabel(30), '30 phút');
    expect(S.hoursLabel(120), '2 giờ');
    expect(S.hoursLabel(90), '1 giờ 30 phút');
  });
}
