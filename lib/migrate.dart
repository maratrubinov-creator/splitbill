import 'dart:convert';
import 'dart:io';

import 'package:shared_preferences/shared_preferences.dart';

/// Переносит данные Windows-версий до смены идентификатора приложения.
Future<void> migrateWindows(SharedPreferences prefs, String? appData) async {
  if (appData == null || prefs.getString('history') != null) return;
  final slash = Platform.pathSeparator;
  final old = File(
      [appData, 'com.example', 'splitbill', 'shared_preferences.json']
          .join(slash));
  try {
    if (!old.existsSync()) return;
    final data = jsonDecode(old.readAsStringSync()) as Map<String, dynamic>;
    for (final key in ['history', 'current', 'theme']) {
      final value = data['flutter.$key'];
      if (value is String) await prefs.setString(key, value);
    }
  } catch (_) {
    // Старый файл не читается: начинаем с пустой истории, файл не трогаем.
  }
}
