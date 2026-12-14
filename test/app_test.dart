// Действия в интерфейсе и перенос данных.
import 'dart:convert';
import 'dart:io';

import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shared_preferences/shared_preferences.dart';
import 'package:splitbill/calc.dart';
import 'package:splitbill/main.dart';
import 'package:splitbill/meeting.dart';
import 'package:splitbill/migrate.dart';
import 'package:splitbill/store.dart';

Meeting sample() {
  final meeting = Meeting(id: '1', created: DateTime(2026, 12, 14));
  meeting.people.addAll({0: 'Аня', 1: 'Борис'});
  meeting.nextId = 2;
  meeting.venues.add(Venue(name: 'Бар', payer: 0)
    ..mode = SplitMode.items
    ..items = [
      Item(name: 'Сидр', price: 500, eaters: {1})
    ]);
  return meeting;
}

Future<Store> start(WidgetTester tester) async {
  tester.view.physicalSize = const Size(1200, 4000);
  tester.view.devicePixelRatio = 2;
  addTearDown(tester.view.reset);
  tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(
      const MethodChannel('io.material.plugins/dynamic_color'),
      (_) async => null);
  SharedPreferences.setMockInitialValues({
    'current': '1',
    'history': jsonEncode([sample().toJson()]),
  });
  final store = Store(await SharedPreferences.getInstance());
  await tester.pumpWidget(SplitApp(store: store));
  await tester.pumpAndSettle();
  return store;
}

Future<void> tap(WidgetTester tester, Finder finder) async {
  await tester.tap(finder);
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('назад без изменений закрывает экран сразу', (tester) async {
    await start(tester);
    await tap(tester, find.text('Бар: 5'));
    await tap(tester, find.byType(BackButton));
    expect(find.text('Выйти без сохранения?'), findsNothing);
    expect(find.text('Участники'), findsOneWidget);
  });

  testWidgets('назад после изменений спрашивает', (tester) async {
    final store = await start(tester);
    await tap(tester, find.text('Бар: 5'));
    await tester.enterText(find.byType(TextField).first, 'Паб');
    await tester.pump();
    await tap(tester, find.byType(BackButton));
    expect(find.text('Выйти без сохранения?'), findsOneWidget);
    await tap(tester, find.text('Выйти'));
    expect(find.text('Участники'), findsOneWidget);
    expect(store.current.venues.single.name, 'Бар');
  });

  testWidgets('изменение позиции сохраняет отмеченных', (tester) async {
    final store = await start(tester);
    await tap(tester, find.text('Бар: 5'));
    await tap(tester, find.byTooltip('Изменить позицию'));
    await tester.enterText(find.byType(TextField).last, '1 500');
    await tap(tester, find.widgetWithText(TextButton, 'Сохранить'));
    await tap(tester, find.widgetWithText(FilledButton, 'Сохранить'));
    final item = store.current.venues.single.items.single;
    expect(item.price, 150000);
    expect(item.eaters, {1});
  });

  testWidgets('удалённое заведение можно вернуть', (tester) async {
    final store = await start(tester);
    await tap(tester, find.byTooltip('Удалить заведение'));
    expect(store.current.venues, isEmpty);
    await tap(tester, find.text('Отменить'));
    expect(store.current.venues.single.name, 'Бар');
  });

  testWidgets('участника можно переименовать', (tester) async {
    final store = await start(tester);
    await tap(tester, find.widgetWithText(InputChip, 'Борис'));
    await tester.enterText(find.byType(TextField).last, 'глеб');
    await tap(tester, find.widgetWithText(TextButton, 'Сохранить'));
    expect(store.current.people, {0: 'Аня', 1: 'Глеб'});
  });

  test('лишние копейки достаются разным людям', () {
    final venue = Venue(name: 'Бар', payer: 0)
      ..mode = SplitMode.items
      ..items = [
        Item(name: 'а', price: 100, eaters: {0, 1, 2}),
        Item(name: 'б', price: 100, eaters: {0, 1, 2}),
      ];
    expect(shares(venue), {0: 67, 1: 67, 2: 66});
  });

  test('повреждённый расчёт не прячет остальные', () async {
    SharedPreferences.setMockInitialValues({
      'history': jsonEncode([
        sample().toJson(),
        {'id': 'x'}
      ]),
    });
    final store = Store(await SharedPreferences.getInstance());
    expect(store.history.length, 1);
    expect(store.backup, isNotNull);
  });

  test('данные старой Windows-версии переносятся', () async {
    final dir = Directory.systemTemp.createTempSync();
    addTearDown(() => dir.deleteSync(recursive: true));
    final slash = Platform.pathSeparator;
    File([dir.path, 'com.example', 'splitbill', 'shared_preferences.json']
        .join(slash))
      ..createSync(recursive: true)
      ..writeAsStringSync(jsonEncode({
        'flutter.history': jsonEncode([sample().toJson()])
      }));
    SharedPreferences.setMockInitialValues({});
    final prefs = await SharedPreferences.getInstance();
    await migrateWindows(prefs, dir.path);
    expect(Store(prefs).history.single.people[1], 'Борис');
  });
}
