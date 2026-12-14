import 'dart:io';
import 'dart:ui';

import 'package:dynamic_color/dynamic_color.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shared_preferences/shared_preferences.dart';

import 'calc_page.dart';
import 'history_page.dart';
import 'migrate.dart';
import 'settings_page.dart';
import 'store.dart';
import 'update.dart';

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  final prefs = await SharedPreferences.getInstance();
  if (Platform.isWindows) {
    await migrateWindows(prefs, Platform.environment['APPDATA']);
  }
  final store = Store(prefs);
  runApp(SplitApp(store: store));
}

ThemeData buildTheme(Color seed, Brightness brightness) {
  final scheme =
      ColorScheme.fromSeed(seedColor: seed, brightness: brightness);
  return ThemeData(
    colorScheme: scheme,
    scaffoldBackgroundColor: scheme.surfaceContainer,
    appBarTheme: AppBarTheme(backgroundColor: scheme.surfaceContainer),
    // Без заливки: иначе в тёмной теме невыбранные имена почти чёрные.
    chipTheme: const ChipThemeData(backgroundColor: Colors.transparent),
    cardTheme: CardThemeData(
      elevation: 0,
      color: scheme.surfaceBright,
      margin: const EdgeInsets.only(bottom: 12),
      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(28)),
    ),
    inputDecorationTheme: InputDecorationTheme(
      filled: true,
      border: UnderlineInputBorder(
        borderRadius: BorderRadius.circular(16),
        borderSide: BorderSide.none,
      ),
      contentPadding: const EdgeInsets.symmetric(horizontal: 16, vertical: 12),
    ),
    outlinedButtonTheme: OutlinedButtonThemeData(
      style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(56)),
    ),
    filledButtonTheme: FilledButtonThemeData(
      style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(56)),
    ),
  );
}

class SplitApp extends StatelessWidget {
  const SplitApp({super.key, required this.store});

  final Store store;

  @override
  Widget build(BuildContext context) {
    // Цвета берутся из системы: обои на Android, цвет акцента на Windows.
    return DynamicColorBuilder(
      builder: (light, dark) => ListenableBuilder(
        listenable: store,
        builder: (context, _) => MaterialApp(
          title: 'Кто кому должен',
          debugShowCheckedModeBanner: false,
          theme: buildTheme(light?.primary ?? Colors.teal, Brightness.light),
          darkTheme: buildTheme(dark?.primary ?? Colors.teal, Brightness.dark),
          themeMode: store.themeMode,
          home: Shell(store: store),
        ),
      ),
    );
  }
}

class Shell extends StatefulWidget {
  const Shell({super.key, required this.store});

  final Store store;

  @override
  State<Shell> createState() => _ShellState();
}

class _ShellState extends State<Shell> {
  int tab = 0;
  bool hasUpdate = false;

  @override
  void initState() {
    super.initState();
    if (currentBuild > 0) {
      checkUpdate().then((update) {
        if (mounted && update != null) setState(() => hasUpdate = true);
      }).catchError((_) {});
    }
  }

  @override
  Widget build(BuildContext context) {
    final store = widget.store;
    final colors = Theme.of(context).colorScheme;
    return Scaffold(
      extendBody: true,
      body: switch (tab) {
        0 => CalcPage(key: ValueKey(store.current.id), store: store),
        1 => HistoryPage(store: store, onOpen: () => setState(() => tab = 0)),
        _ => SettingsPage(store: store),
      },
      bottomNavigationBar: ClipRect(
        child: BackdropFilter(
          filter: ImageFilter.blur(sigmaX: 20, sigmaY: 20),
          child: NavigationBar(
            backgroundColor: colors.surface.withValues(alpha: 0.7),
            selectedIndex: tab,
            onDestinationSelected: (i) => setState(() => tab = i),
            destinations: [
              const NavigationDestination(
                icon: Icon(Icons.calculate_outlined),
                selectedIcon: Icon(Icons.calculate),
                label: 'Расчёт',
              ),
              const NavigationDestination(
                icon: Icon(Icons.history),
                label: 'История',
              ),
              NavigationDestination(
                icon: Badge(
                  isLabelVisible: hasUpdate,
                  child: const Icon(Icons.settings_outlined),
                ),
                selectedIcon: const Icon(Icons.settings),
                label: 'Настройки',
              ),
            ],
          ),
        ),
      ),
    );
  }
}

/// Отступы списка с учётом системных кнопок и нижней панели.
EdgeInsets pagePadding(BuildContext context) => EdgeInsets.fromLTRB(
    16, 8, 16, 16 + MediaQuery.paddingOf(context).bottom);
