import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'core/l10n/strings_vi.dart';
import 'core/push/push_service.dart';
import 'core/storage/local_store.dart';
import 'core/router/app_router.dart';
import 'core/theme/app_theme.dart';
import 'core/theme/scroll_behavior.dart';

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  // Lưu cục bộ (Hive): danh bạ khẩn cấp offline (AT03) và SOS chờ gửi khi mất mạng (AT02).
  await LocalStore.init();
  // Thông báo đẩy FCM (XH07, AT02): chỉ khi có android/app/google-services.json.
  await initFirebase();
  runApp(const ProviderScope(child: TourVApp()));
}

class TourVApp extends ConsumerWidget {
  const TourVApp({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    ref.watch(pushRegistrationProvider); // đăng ký token FCM sau khi đăng nhập
    return MaterialApp.router(
      title: S.appName,
      debugShowCheckedModeBanner: false,
      theme: TourVTheme.light,
      // Thanh trượt kéo được ở mép phải của mọi danh sách dọc.
      scrollBehavior: const TourVScrollBehavior(),
      routerConfig: ref.watch(routerProvider),
      locale: const Locale('vi'),
      supportedLocales: const [Locale('vi')],
      localizationsDelegates: GlobalMaterialLocalizations.delegates,
    );
  }
}
