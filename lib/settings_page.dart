import 'package:flutter/material.dart';

import 'main.dart';
import 'store.dart';
import 'update.dart';

class SettingsPage extends StatefulWidget {
  const SettingsPage({super.key, required this.store});

  final Store store;

  @override
  State<SettingsPage> createState() => _SettingsPageState();
}

class _SettingsPageState extends State<SettingsPage> {
  String status = '';
  Update? update;
  bool busy = false;

  Future<void> check() async {
    setState(() {
      busy = true;
      status = 'Проверяю…';
      update = null;
    });
    String text;
    Update? found;
    try {
      found = await checkUpdate();
      text = found == null
          ? 'У вас последняя версия'
          : 'Доступна сборка ${found.build}';
    } catch (_) {
      text = 'Не удалось проверить. Нужен интернет и открытый репозиторий.';
    }
    if (!mounted) return;
    setState(() {
      busy = false;
      status = text;
      update = found;
    });
  }

  @override
  Widget build(BuildContext context) {
    final titles = Theme.of(context).textTheme;
    return Scaffold(
      appBar: AppBar(title: const Text('Настройки')),
      body: ListView(
        padding: pagePadding(context),
        children: [
          Card(
            child: Padding(
              padding: const EdgeInsets.all(20),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  Text('Тема', style: titles.titleLarge),
                  const SizedBox(height: 12),
                  SegmentedButton<ThemeMode>(
                    showSelectedIcon: false,
                    segments: const [
                      ButtonSegment(
                          value: ThemeMode.system, label: Text('Система')),
                      ButtonSegment(
                          value: ThemeMode.light, label: Text('Светлая')),
                      ButtonSegment(
                          value: ThemeMode.dark, label: Text('Тёмная')),
                    ],
                    selected: {widget.store.themeMode},
                    onSelectionChanged: (s) => widget.store.setTheme(s.first),
                  ),
                ],
              ),
            ),
          ),
          Card(
            child: Padding(
              padding: const EdgeInsets.all(20),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  Text('Обновление', style: titles.titleLarge),
                  const SizedBox(height: 8),
                  const Text('Установлена сборка $currentBuild'),
                  if (status.isNotEmpty) Text(status),
                  const SizedBox(height: 12),
                  FilledButton(
                    onPressed: busy
                        ? null
                        : update == null
                            ? check
                            : () => download(update!),
                    child: Text(update == null
                        ? 'Проверить обновления'
                        : 'Скачать обновление'),
                  ),
                ],
              ),
            ),
          ),
        ],
      ),
    );
  }
}
