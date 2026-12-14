import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:shared_preferences/shared_preferences.dart';

import 'meeting.dart';

/// Всё, что сохраняется на устройстве: история и тема.
class Store extends ChangeNotifier {
  Store(this._prefs) {
    themeMode = ThemeMode.values.asNameMap()[_prefs.getString('theme')] ??
        ThemeMode.system;
    final raw = _prefs.getString('history');
    if (raw != null) {
      try {
        history = [
          for (final m in jsonDecode(raw) as List)
            Meeting.fromJson(m as Map<String, dynamic>),
        ];
      } catch (_) {
        // Не теряем повреждённые данные: откладываем копию.
        _prefs.setString('history_broken', raw);
      }
    }
    final currentId = _prefs.getString('current');
    current = history.where((m) => m.id == currentId).firstOrNull ??
        Meeting.create();
  }

  final SharedPreferences _prefs;
  List<Meeting> history = [];
  late Meeting current;
  late ThemeMode themeMode;

  /// Вызывается после любого изменения текущего расчёта.
  void changed() {
    history.removeWhere((m) => m.id == current.id);
    if (!current.isEmpty) history.add(current);
    history.sort((a, b) => b.created.compareTo(a.created));
    _save();
  }

  void open(Meeting meeting) {
    current = meeting;
    _save();
  }

  void startNew() => open(Meeting.create());

  void delete(Meeting meeting) {
    history.remove(meeting);
    if (meeting.id == current.id) current = Meeting.create();
    _save();
  }

  void setTheme(ThemeMode mode) {
    themeMode = mode;
    _prefs.setString('theme', mode.name);
    notifyListeners();
  }

  void _save() {
    _prefs.setString(
        'history', jsonEncode([for (final m in history) m.toJson()]));
    _prefs.setString('current', current.id);
    notifyListeners();
  }
}
