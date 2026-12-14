import 'package:flutter_test/flutter_test.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/core/utils/vietnam_phone.dart';
import 'package:tourv_mobile/features/auth/presentation/widgets/auth_scaffold.dart';
import 'package:tourv_mobile/features/safety/data/safety_repository.dart';
import 'package:tourv_mobile/features/social/domain/social_models.dart';

/// Số điện thoại tài khoản (chốt 04/12/2026): không bắt buộc, chỉ số di động Việt Nam, đổi hoặc xóa trong Sửa hồ sơ.
void main() {
  test('Vietnamese mobile numbers are stored as 10 digits (same rule as the backend)', () {
    expect(normalizeVietnamMobile('0912 345 678'), '0912345678');
    expect(normalizeVietnamMobile('091.234.5678'), '0912345678');
    expect(normalizeVietnamMobile('+84 912 345 678'), '0912345678');
    expect(normalizeVietnamMobile('84912345678'), '0912345678');
    expect(normalizeVietnamMobile(' 0388888888 '), '0388888888');
  });

  test('anything else is rejected', () {
    for (final bad in ['12345', '09123456789', '0212345678', '0112345678', '+1 415 555 0100', '+840912345678', '09a2345678', '0912+345678']) {
      expect(normalizeVietnamMobile(bad), isNull, reason: bad);
    }
  });

  test('the field may stay empty, but a typed number must be valid', () {
    expect(AuthValidators.optionalPhone(null), isNull);
    expect(AuthValidators.optionalPhone('  '), isNull);
    expect(AuthValidators.optionalPhone('0912 345 678'), isNull);
    expect(AuthValidators.optionalPhone('0123'), S.phoneInvalid);
  });

  test('numbers are shown in groups', () {
    expect(formatVietnamMobile('0912345678'), '0912 345 678');
  });

  test('own profile carries the number, SOS gives it to the people alerted', () {
    final me = MyProfile.fromJson({
      'id': 'u1',
      'email': 'a@b.vn',
      'fullName': 'Vy',
      'interestTagIds': [1, 2, 3],
      'privacy': {'defaultPostVisibility': 'public', 'defaultCheckInVisibility': 'public', 'footprintVisibility': 'public', 'searchable': true},
      'hasPassword': true,
      'needsInterests': false,
      'phoneNumber': '0912345678',
    });
    expect(me.phoneNumber, '0912345678');

    final sos = SosEvent.fromJson({
      'id': 's1',
      'user': {'id': 'u1', 'fullName': 'Vy'},
      'status': 'active',
      'startedAt': '2026-12-04T03:15:00Z',
      'expiresAt': '2026-12-04T04:15:00Z',
      'message': '[TourV SOS] ...',
      'acknowledgedBy': const [],
      'nextUpdateSeconds': 90,
      'senderPhone': '0912345678',
    });
    expect(sos.senderPhone, '0912345678');
    expect(S.sosCallBack('Vy', formatVietnamMobile(sos.senderPhone!)), 'Gọi lại Vy (0912 345 678)');
  });
}
