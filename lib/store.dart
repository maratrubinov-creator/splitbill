import 'dart:convert';

import 'package:material_ui/material_ui.dart';
import 'package:shared_preferences/shared_preferences.dart';

import 'calc.dart';
import 'meeting.dart';

/// Всё, что сохраняется на устройстве: история и тема.
class Store extends ChangeNotifier {
  Store(this._prefs) {
    themeMode = ThemeMode.values.asNameMap()[_prefs.getString('theme')] ??
        ThemeMode.system;
    final raw = _prefs.getString('history');
    if (raw != null) _load(raw);
    final currentId = _prefs.getString('current');
    current = history.where((m) => m.id == currentId).firstOrNull ??
        Meeting.create();
  }

  final SharedPreferences _prefs;
  List<Meeting> history = [];
  late Meeting current;
  late ThemeMode themeMode;

  /// Копия истории, часть которой не удалось прочитать.
  String? get backup => _prefs.getString('history_broken');

  void _load(String raw) {
    var broken = false;
    try {
      for (final m in jsonDecode(raw) as List) {
        try {
          history.add(Meeting.fromJson(m as Map<String, dynamic>));
        } catch (_) {
          broken = true; // остальные расчёты всё равно читаем
        }
      }
    } catch (_) {
      broken = true;
    }
    if (broken && backup == null) _prefs.setString('history_broken', raw);
  }

  /// Вызывается после любого изменения расчёта (по умолчанию текущего).
  void changed([Meeting? meeting]) {
    final changedOne = meeting ?? current;
    history.removeWhere((m) => m.id == changedOne.id);
    if (!changedOne.isEmpty) history.add(changedOne);
    history.sort((a, b) => b.created.compareTo(a.created));
    _save();
  }

  /// Возвращает удалённое заведение, если его участники ещё на месте.
  void restoreVenue(Meeting meeting, int index, Venue venue) {
    if (meeting != current && !history.contains(meeting)) return;
    final used = {
      venue.payer,
      if (venue.mode == SplitMode.equal) ...venue.present,
      if (venue.mode == SplitMode.items)
        for (final item in venue.items) ...item.eaters,
    };
    if (!used.every(meeting.people.containsKey)) return;
    meeting.venues.insert(index.clamp(0, meeting.venues.length), venue);
    changed(meeting);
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
