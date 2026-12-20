import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'core/l10n/strings_vi.dart';
import 'core/push/push_service.dart';
import 'core/storage/local_store.dart';
import 'core/router/app_router.dart';
import 'core/theme/app_theme.dart';
import 'core/theme/scroll_behavior.dart';

void main() {
  WidgetsFlutterBinding.ensureInitialized();
  runApp(const _Startup());
}

class _Startup extends StatefulWidget {
  const _Startup();

  @override
  State<_Startup> createState() => _StartupState();
}

class _StartupState extends State<_Startup> {
  late Future<void> _ready = _initialize();

  Future<void> _initialize() async {
    await LocalStore.init();
    await initFirebase();
  }

  @override
  Widget build(BuildContext context) => FutureBuilder<void>(
        future: _ready,
        builder: (context, result) {
          if (result.connectionState == ConnectionState.done && !result.hasError) {
            return const ProviderScope(child: TourVApp());
          }
          return MaterialApp(
            debugShowCheckedModeBanner: false,
            home: Scaffold(body: Center(child: result.hasError
                ? TextButton(onPressed: () => setState(() => _ready = _initialize()),
                    child: const Text('Không thể mở ứng dụng. Thử lại'))
                : const CircularProgressIndicator(semanticsLabel: 'Đang mở TourV'))),
          );
        },
      );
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
