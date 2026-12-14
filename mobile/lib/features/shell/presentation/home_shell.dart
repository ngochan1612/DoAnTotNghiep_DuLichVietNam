import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/l10n/strings_vi.dart';
import '../../auth/presentation/providers/auth_controller.dart';
import '../../safety/presentation/sos_offline_screens.dart';
import '../../social/presentation/providers/social_providers.dart';

/// Khung chính với 5 tab. Lần đầu đăng nhập mà chưa chọn đủ sở thích (TK04) thì mở màn hình chọn sở thích.
class HomeShell extends ConsumerStatefulWidget {
  const HomeShell({super.key, required this.shell});

  final StatefulNavigationShell shell;

  @override
  ConsumerState<HomeShell> createState() => _HomeShellState();
}

class _HomeShellState extends ConsumerState<HomeShell> {
  static const _safetyTabIndex = 3;
  String? _checkedFor;
  AppLifecycleListener? _lifecycle;
  bool _foreground = true;

  @override
  void initState() {
    super.initState();
    _lifecycle = AppLifecycleListener(
      onResume: () {
        _foreground = true;
        _syncSafetyTab();
      },
      onInactive: () {
        _foreground = false;
        _syncSafetyTab();
      },
      onPause: () {
        _foreground = false;
        _syncSafetyTab();
      },
      onHide: () {
        _foreground = false;
        _syncSafetyTab();
      },
    );
    WidgetsBinding.instance.addPostFrameCallback((_) => _syncSafetyTab());
  }

  @override
  void didUpdateWidget(HomeShell oldWidget) {
    super.didUpdateWidget(oldWidget);
    WidgetsBinding.instance.addPostFrameCallback((_) => _syncSafetyTab());
  }

  @override
  void dispose() {
    _lifecycle?.dispose();
    super.dispose();
  }

  void _syncSafetyTab() {
    if (!mounted) return;
    ref.read(safetyTabActiveProvider.notifier).setActive(_foreground && widget.shell.currentIndex == _safetyTabIndex);
  }

  Future<void> _checkInterests(String userId) async {
    if (_checkedFor == userId) return;
    _checkedFor = userId;
    try {
      final me = await ref.read(myProfileProvider.future);
      if (me.needsInterests && mounted) context.push('/interests', extra: true);
    } catch (_) {
      // mất mạng: hỏi lại lần sau
      _checkedFor = null;
    }
  }

  @override
  Widget build(BuildContext context) {
    final userId = ref.watch(authControllerProvider.select((a) => a.value?.user?.id));
    if (userId != null) WidgetsBinding.instance.addPostFrameCallback((_) => _checkInterests(userId));
    final shell = widget.shell;
    WidgetsBinding.instance.addPostFrameCallback((_) => _syncSafetyTab());

    return Scaffold(
      body: shell,
      bottomNavigationBar: NavigationBar(
        selectedIndex: shell.currentIndex,
        onDestinationSelected: (i) {
          shell.goBranch(i, initialLocation: i == shell.currentIndex);
          ref.read(safetyTabActiveProvider.notifier).setActive(_foreground && i == _safetyTabIndex);
        },
        destinations: const [
          NavigationDestination(icon: Icon(Icons.dynamic_feed_outlined), selectedIcon: Icon(Icons.dynamic_feed), label: S.tabFeed),
          NavigationDestination(icon: Icon(Icons.map_outlined), selectedIcon: Icon(Icons.map), label: S.tabExplore),
          NavigationDestination(icon: Icon(Icons.menu_book_outlined), selectedIcon: Icon(Icons.menu_book), label: S.tabJournal),
          NavigationDestination(icon: Icon(Icons.health_and_safety_outlined), selectedIcon: Icon(Icons.health_and_safety), label: S.tabSafety),
          NavigationDestination(icon: Icon(Icons.person_outline), selectedIcon: Icon(Icons.person), label: S.tabProfile),
        ],
      ),
    );
  }
}
