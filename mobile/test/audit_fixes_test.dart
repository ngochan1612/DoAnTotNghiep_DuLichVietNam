import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hive/hive.dart';
import 'package:material_ui/material_ui.dart';
import 'package:tourv_mobile/core/api/api_client.dart';
import 'package:tourv_mobile/core/api/api_exception.dart';
import 'package:tourv_mobile/core/l10n/strings_vi.dart';
import 'package:tourv_mobile/core/storage/local_store.dart';
import 'package:tourv_mobile/core/storage/token_storage.dart';
import 'package:tourv_mobile/core/theme/app_theme.dart';
import 'package:tourv_mobile/features/account/presentation/screens/account_screens.dart';
import 'package:tourv_mobile/features/auth/domain/auth_user.dart';
import 'package:tourv_mobile/features/auth/presentation/providers/auth_controller.dart';
import 'package:tourv_mobile/features/community/domain/community_models.dart';
import 'package:tourv_mobile/features/community/presentation/group_expenses_screen.dart';
import 'package:tourv_mobile/features/places/domain/place_models.dart';
import 'package:tourv_mobile/features/places/presentation/providers/places_providers.dart';
import 'package:tourv_mobile/features/safety/data/safety_repository.dart';
import 'package:tourv_mobile/features/safety/presentation/safety_timer_card.dart';
import 'package:tourv_mobile/features/safety/presentation/sos_controller.dart';
import 'package:tourv_mobile/features/safety/presentation/sos_offline_screens.dart';
import 'package:tourv_mobile/features/social/domain/social_models.dart';
import 'package:tourv_mobile/features/social/presentation/providers/social_providers.dart';

class _MemTokenStorage extends TokenStorage {
  AuthTokens? _tokens;
  int cleared = 0;

  _MemTokenStorage(this._tokens);

  @override
  Future<AuthTokens?> read() async => _tokens;

  @override
  Future<void> save(AuthTokens tokens) async => _tokens = tokens;

  @override
  Future<void> clear() async {
    _tokens = null;
    cleared++;
  }
}

class _CountingPaged extends PagedController<String> {
  _CountingPaged(this.completer);
  final Completer<PageResult<String>> completer;
  int calls = 0;

  @override
  Future<PageResult<String>> fetch(String? cursor) {
    calls++;
    return completer.future;
  }
}

class _FakeSafetyRepo extends SafetyRepository {
  _FakeSafetyRepo({this.startError, this.syncedPoints}) : super(Dio());
  int pings = 0;
  int startCalls = 0;
  ApiException? startError;
  final List<Map<String, dynamic>>? syncedPoints;

  @override
  Future<bool> ping() async {
    pings++;
    return true;
  }

  @override
  Future<SosEvent?> activeSos() async => null;

  @override
  Future<SosEvent> startSos({
    required double lat,
    required double lng,
    int? battery,
    required DateTime recordedAt,
    required bool isLastKnown,
    DateTime? startedAt,
  }) async {
    startCalls++;
    if (startError != null) throw startError!;
    final now = DateTime.now().toUtc();
    return SosEvent(
      id: 'sos-1',
      user: const UserSummary(id: 'u1', fullName: 'Lan'),
      status: 'active',
      startedAt: startedAt ?? now,
      expiresAt: (startedAt ?? now).add(const Duration(minutes: 60)),
      message: 'SOS',
      acknowledgedBy: const [],
      nextUpdateSeconds: 90,
    );
  }

  @override
  Future<SosEvent> syncLocations(String id, List<Map<String, dynamic>> points) async {
    syncedPoints?.addAll(points);
    final now = DateTime.now().toUtc();
    return SosEvent(
      id: id,
      user: const UserSummary(id: 'u1', fullName: 'Lan'),
      status: 'active',
      startedAt: now,
      expiresAt: now.add(const Duration(minutes: 60)),
      message: 'SOS',
      acknowledgedBy: const [],
      nextUpdateSeconds: 90,
    );
  }
}

class _FixedAuth extends AuthController {
  _FixedAuth(this._initial);
  final AuthState _initial;

  @override
  Future<AuthState> build() async => _initial;
}

class _FakeHttpAdapter implements HttpClientAdapter {
  _FakeHttpAdapter(this.handler);
  final Future<ResponseBody> Function(RequestOptions options, Stream<Uint8List>? requestStream) handler;

  @override
  Future<ResponseBody> fetch(RequestOptions options, Stream<Uint8List>? requestStream, Future<void>? cancelFuture) =>
      handler(options, requestStream);

  @override
  void close({bool force = false}) {}
}

void main() {
  group('Dio interceptor (Group C.1)', () {
    test('clears tokens and notifies sessionExpired when refresh returns 403 (admin-locked account)', () async {
      final adapter = _FakeHttpAdapter((options, _) async {
        if (options.path == '/api/v1/auth/refresh') {
          return ResponseBody.fromString(
            jsonEncode({'code': 'account_disabled', 'title': 'Tài khoản đã bị khóa.'}),
            403,
            headers: {Headers.contentTypeHeader: [Headers.jsonContentType]},
          );
        }
        return ResponseBody.fromString(
          jsonEncode({'code': 'session_expired'}),
          401,
          headers: {Headers.contentTypeHeader: [Headers.jsonContentType]},
        );
      });

      final storage = _MemTokenStorage(const AuthTokens(accessToken: 'old', refreshToken: 'r1'));
      var expiredCount = 0;
      final dio = createApiDio(storage, onSessionExpired: () => expiredCount++, baseUrl: 'http://test.local', adapter: adapter);

      await expectLater(dio.get('/api/v1/me'), throwsA(isA<DioException>()));
      expect(storage.cleared, 1);
      expect(await storage.read(), isNull);
      expect(expiredCount, 1);
    });

    test('clones FormData on 401 retry after refresh instead of crashing with finalized FormData', () async {
      var uploadAttempts = 0;
      final adapter = _FakeHttpAdapter((options, stream) async {
        if (stream != null) await stream.drain<void>();
        if (options.path == '/api/v1/auth/refresh') {
          return ResponseBody.fromString(
            jsonEncode({'accessToken': 'fresh-token', 'refreshToken': 'r2'}),
            200,
            headers: {Headers.contentTypeHeader: [Headers.jsonContentType]},
          );
        }
        if (options.path == '/api/v1/upload') {
          uploadAttempts++;
          if (options.headers['Authorization'] != 'Bearer fresh-token') {
            return ResponseBody.fromString('{}', 401, headers: {Headers.contentTypeHeader: [Headers.jsonContentType]});
          }
          return ResponseBody.fromString(
            jsonEncode({'url': '/media/ok.jpg'}),
            200,
            headers: {Headers.contentTypeHeader: [Headers.jsonContentType]},
          );
        }
        return ResponseBody.fromString('{}', 404);
      });

      final storage = _MemTokenStorage(const AuthTokens(accessToken: 'stale', refreshToken: 'r1'));
      final dio = createApiDio(storage, onSessionExpired: () {}, baseUrl: 'http://test.local', adapter: adapter);

      final form = FormData.fromMap({'note': 'hello', 'file': MultipartFile.fromBytes([1, 2, 3], filename: 'a.jpg')});
      final res = await dio.post<Map<String, dynamic>>('/api/v1/upload', data: form);
      expect(res.statusCode, 200);
      expect(res.data?['url'], '/media/ok.jpg');
      expect(uploadAttempts, 2);
    });
  });

  group('Pagination guard (Group C.2)', () {
    test('PagedController does not issue concurrent duplicate page-1 fetches while initial load is in flight', () async {
      final completer = Completer<PageResult<String>>();
      late _CountingPaged controller;
      final provider = NotifierProvider.autoDispose<_CountingPaged, PagedState<String>>(() {
        controller = _CountingPaged(completer);
        return controller;
      });
      final container = ProviderContainer();
      addTearDown(container.dispose);

      container.listen(provider, (_, _) {});
      // Trigger concurrent loadMore before page 1 resolves (simulating immediate ScrollNotification).
      final extra = container.read(provider.notifier).loadMore();
      await Future<void>.delayed(Duration.zero);
      completer.complete(const PageResult(['p1', 'p2'], 'c2'));
      await extra;
      await Future<void>.delayed(Duration.zero);

      expect(controller.calls, 1);
      expect(container.read(provider).items, ['p1', 'p2']);
    });
  });

  group('Dropdown & UI error states (Group C.3, C.4, C.5)', () {
    testWidgets('ExpenseFormSheet opens cleanly when editing an expense paid by a former member', (tester) async {
      const currentMember = UserSummary(id: 'u1', fullName: 'Trưởng Nhóm');
      const formerMember = UserSummary(id: 'u2', fullName: 'Cựu Thành Viên');
      final expense = GroupExpense(
        id: 'e1',
        title: 'Ăn trưa',
        amount: 200000,
        paidBy: formerMember,
        spentOn: DateTime(2026, 12, 10),
        isSettlement: false,
        shares: const [
          ExpenseShare(user: currentMember, amount: 100000),
          ExpenseShare(user: formerMember, amount: 100000),
        ],
        canEdit: true,
      );

      await tester.pumpWidget(ProviderScope(
        child: MaterialApp(
          theme: TourVTheme.light,
          home: Scaffold(body: ExpenseFormSheet(groupId: 'g1', members: const [currentMember], expense: expense)),
        ),
      ));
      expect(tester.takeException(), isNull);
      expect(find.text('Cựu Thành Viên'), findsWidgets);
    });

    testWidgets('SosConnection stops its 20s ping timer when Safety tab becomes inactive', (tester) async {
      final repo = _FakeSafetyRepo();
      final container = ProviderContainer(overrides: [
        safetyRepositoryProvider.overrideWithValue(repo),
      ]);
      addTearDown(container.dispose);

      final sub = container.listen(sosConnectionProvider, (_, _) {});
      await tester.pump();
      expect(repo.pings, 1);

      container.read(safetyTabActiveProvider.notifier).setActive(false);
      await tester.pump(const Duration(seconds: 65));
      expect(repo.pings, 1, reason: 'no periodic pings while Safety tab is inactive');
      sub.close();
    });

    testWidgets('PrivacyScreen shows error and retry button instead of infinite spinner on API failure', (tester) async {
      await tester.pumpWidget(ProviderScope(
        overrides: [
          myProfileProvider.overrideWith((_) => Future<MyProfile>.error(ApiException(S.networkError))),
        ],
        child: MaterialApp(theme: TourVTheme.light, home: const PrivacyScreen()),
      ));
      await tester.pumpAndSettle();

      expect(find.byType(CircularProgressIndicator), findsNothing);
      expect(find.text(S.networkError), findsOneWidget);
      expect(find.text(S.retry), findsOneWidget);
    });

    testWidgets('InterestsScreen preserves chip taps during onboarding even if myProfileProvider has no value', (tester) async {
      await tester.pumpWidget(ProviderScope(
        overrides: [
          myProfileProvider.overrideWith((_) => Future<MyProfile>.error(ApiException(S.networkError))),
          tagsProvider.overrideWith((_) async => const [
                PlaceTag(id: 1, name: 'Biển', code: 'sea'),
                PlaceTag(id: 2, name: 'Núi', code: 'mountain'),
                PlaceTag(id: 3, name: 'Ẩm thực', code: 'food'),
              ]),
        ],
        child: MaterialApp(theme: TourVTheme.light, home: const InterestsScreen(onboarding: true)),
      ));
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const Key('interest_1')));
      await tester.tap(find.byKey(const Key('interest_2')));
      await tester.tap(find.byKey(const Key('interest_3')));
      await tester.pump();

      expect(find.text(S.interestsSelected(3, 3)), findsOneWidget);
      final button = tester.widget<FilledButton>(find.byKey(const Key('save_interests')));
      expect(button.onPressed, isNotNull);
    });

    testWidgets('SafetyTimerCard shows overdue alert and hides Extend/Cancel when timer is overdue', (tester) async {
      final overdueTimer = SafetyTimer(
        id: 't1',
        note: 'Đi rừng',
        dueAt: DateTime.utc(2026, 12, 10, 5),
        status: 'overdue',
        reminded: true,
        alerted: true,
      );
      await tester.pumpWidget(ProviderScope(
        overrides: [
          activeSafetyTimerProvider.overrideWith((_) async => overdueTimer),
        ],
        child: MaterialApp(theme: TourVTheme.light, home: const Scaffold(body: SafetyTimerCard())),
      ));
      await tester.pumpAndSettle();

      expect(find.text(S.safetyTimerOverdue), findsOneWidget);
      expect(find.byKey(const Key('im_safe')), findsOneWidget);
      expect(find.text(S.extend30), findsNothing);
      expect(find.text(S.cancel), findsNothing);
    });
  });

  group('SOS Offline, Local Isolation & SMS fallback (Group B)', () {
    late Directory tempDir;

    setUp(() async {
      tempDir = await Directory.systemTemp.createTemp('tourv_hive_sos_');
      Hive.init(tempDir.path);
      await Hive.openBox<dynamic>(LocalStore.safety);
    });

    tearDown(() async {
      await Hive.close();
      if (await tempDir.exists()) await tempDir.delete(recursive: true);
    });

    test('LocalStore isolates SOS/contacts per account and clears completely on logout/account switch', () async {
      final box = LocalStore.box(LocalStore.safety);
      await LocalStore.ensureSafetyOwner('user-A');
      await box.put('contacts', [{'id': 'c1', 'name': 'Mẹ A', 'phoneNumber': '0901111111'}]);
      await box.put('pendingSos', {'startedAt': '2026-12-10T07:00:00Z', 'lat': 10.77, 'lng': 106.70, 'recordedAt': '2026-12-10T07:00:00Z'});
      await box.put('sosQueue', [{'lat': 10.78, 'lng': 106.71, 'recordedAt': '2026-12-10T07:02:00Z', 'isLastKnown': false}]);
      await box.put('lastFix', {'lat': 10.78, 'lng': 106.71, 'recordedAt': '2026-12-10T07:02:00Z', 'isLastKnown': false});

      // Same user retains offline SOS & contacts.
      await LocalStore.ensureSafetyOwner('user-A');
      expect(box.get('pendingSos'), isNotNull);
      expect(box.get('contacts'), isNotNull);

      // Switching to User B wipes User A's SOS data and contacts.
      await LocalStore.ensureSafetyOwner('user-B');
      expect(box.get('ownerId'), 'user-B');
      expect(box.get('contacts'), isNull);
      expect(box.get('pendingSos'), isNull);
      expect(box.get('sosQueue'), isNull);
      expect(box.get('lastFix'), isNull);

      // Explicit clear on logout / TK06 wipes everything including ownerId.
      await box.put('lastFix', {'lat': 11.0, 'lng': 107.0, 'recordedAt': '2026-12-10T08:00:00Z', 'isLastKnown': false});
      await LocalStore.clearSafetyUserData();
      expect(box.keys, isEmpty);
    });

    test('buildSosSmsUri uses %20 spaces (not +), Vietnam UTC+7 time, Google Maps link and battery', () {
      final uri = buildSosSmsUri(
        phones: ['0901111111', '0902222222'],
        name: 'Lan Hồ',
        startedAt: DateTime.utc(2026, 12, 10, 3, 15), // 10:15 UTC+7
        lat: 10.7725,
        lng: 106.6980,
        battery: 42,
      );
      expect(uri.scheme, 'sms');
      expect(uri.path, '0901111111,0902222222');
      expect(uri.query, isNot(contains('+')), reason: 'Android SMS apps show literal + when queryParameters is used');
      final decoded = Uri.decodeComponent(uri.query.substring('body='.length));
      expect(decoded, contains('Lan Hồ'));
      expect(decoded, contains('10:15 10/12/2026'));
      expect(decoded, contains('https://maps.google.com/?q=10.772500,106.698000'));
      expect(decoded, contains('42%'));
    });

    test('retryPending preserves offline queue on signed-out/401/503 and flushes on reconnect', () async {
      final box = LocalStore.box(LocalStore.safety);
      final started = DateTime.now().toUtc().subtract(const Duration(minutes: 5));
      await box.put('pendingSos', {
        'startedAt': started.toIso8601String(),
        'lat': 10.77,
        'lng': 106.70,
        'battery': 50,
        'recordedAt': started.toIso8601String(),
        'isLastKnown': false,
      });
      await box.put('sosQueue', [
        {'lat': 10.78, 'lng': 106.71, 'battery': 49, 'recordedAt': started.add(const Duration(minutes: 2)).toIso8601String(), 'isLastKnown': false},
      ]);

      // 1) Signed out: never calls API and never deletes pendingSos/sosQueue.
      final repoOut = _FakeSafetyRepo(startError: ApiException('Unauthorized', statusCode: 401));
      final cOut = ProviderContainer(overrides: [
        authControllerProvider.overrideWith(() => _FixedAuth(const AuthState.signedOut())),
        safetyRepositoryProvider.overrideWithValue(repoOut),
      ]);
      await cOut.read(authControllerProvider.future);
      cOut.read(sosControllerProvider);
      await cOut.read(sosControllerProvider.notifier).retryPending();
      expect(repoOut.startCalls, 0);
      expect(box.get('pendingSos'), isNotNull);
      expect(box.get('sosQueue'), isNotNull);
      cOut.dispose();

      // 2) Signed in but receives 401 or 503: preserves offline queue.
      const user = AuthUser(id: 'u1', email: 'lan@example.com', fullName: 'Lan');
      final repo401 = _FakeSafetyRepo(startError: ApiException('Session expired', statusCode: 401));
      final c401 = ProviderContainer(overrides: [
        authControllerProvider.overrideWith(() => _FixedAuth(const AuthState.signedIn(user))),
        safetyRepositoryProvider.overrideWithValue(repo401),
      ]);
      await c401.read(authControllerProvider.future);
      await c401.read(sosControllerProvider.notifier).retryPending();
      await Future<void>.delayed(Duration.zero);
      expect(box.get('pendingSos'), isNotNull);
      expect(box.get('sosQueue'), isNotNull);
      c401.dispose();

      // 3) Reconnected: sends pendingSos to server, syncs buffered points and clears local queue.
      final synced = <Map<String, dynamic>>[];
      final repoOk = _FakeSafetyRepo(syncedPoints: synced);
      final cOk = ProviderContainer(overrides: [
        authControllerProvider.overrideWith(() => _FixedAuth(const AuthState.signedIn(user))),
        safetyRepositoryProvider.overrideWithValue(repoOk),
      ]);
      await cOk.read(authControllerProvider.future);
      await cOk.read(sosControllerProvider.notifier).retryPending();
      await Future<void>.delayed(Duration.zero);
      expect(repoOk.startCalls, greaterThanOrEqualTo(1));
      expect(synced, hasLength(1));
      expect(box.get('pendingSos'), isNull);
      expect(box.get('sosQueue'), isNull);
      cOk.dispose();
    });
  });
}
