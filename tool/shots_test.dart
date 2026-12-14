// ignore_for_file: invalid_use_of_visible_for_testing_member
// Снимки экранов для проверки интерфейса. Запуск: flutter test --update-goldens tool
import 'dart:convert';
import 'dart:io';

import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shared_preferences/shared_preferences.dart';
import 'package:splitbill/calc.dart';
import 'package:splitbill/main.dart';
import 'package:splitbill/meeting.dart';
import 'package:splitbill/receipt_file.dart';
import 'package:splitbill/store.dart';

Future<void> loadFonts() async {
  final dir =
      '${Platform.environment['FLUTTER_ROOT']}/bin/cache/artifacts/material_fonts';
  Future<void> load(String family, List<String> files) async {
    final loader = FontLoader(family);
    for (final f in files) {
      loader.addFont(Future.value(
          ByteData.sublistView(File('$dir/$f').readAsBytesSync())));
    }
    await loader.load();
  }

  await load('Roboto',
      ['Roboto-Regular.ttf', 'Roboto-Medium.ttf', 'Roboto-Bold.ttf']);
  await load('MaterialIcons', ['MaterialIcons-Regular.otf']);
}

void main() {
  setUpAll(loadFonts);

  for (final theme in ['light', 'dark']) {
    testWidgets('screens $theme', (tester) async {
      tester.view.physicalSize = const Size(1080, 2340);
      tester.view.devicePixelRatio = 2.75;
      addTearDown(tester.view.reset);
      tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(
          const MethodChannel('io.material.plugins/dynamic_color'),
          (_) async => null);

      final meeting = Meeting(id: '1', created: DateTime(2026, 12, 14));
      meeting.people.addAll({0: 'Аня', 1: 'Борис', 2: 'Вера', 3: 'Глеб'});
      meeting.nextId = 4;
      meeting.venues.addAll([
        Venue(name: 'Бар', payer: 0)
          ..mode = SplitMode.items
          ..items = [
            Item(name: 'Сидр', price: 50000, eaters: {1}),
            Item(name: 'Пицца', price: 90000, eaters: {0, 1, 2}),
          ],
        Venue(name: 'Кафе', payer: 2)
          ..amount = 150000
          ..present = {0, 1, 2, 3},
      ]);
      SharedPreferences.setMockInitialValues({
        'theme': theme,
        'current': '1',
        'history': jsonEncode([meeting.toJson()]),
      });
      final store = Store(await SharedPreferences.getInstance());
      await tester.pumpWidget(SplitApp(store: store));
      await tester.pumpAndSettle();

      Future<void> shot(String name) => expectLater(
          find.byType(MaterialApp), matchesGoldenFile('shots/$theme-$name.png'));
      Future<void> tap(Finder finder) async {
        await tester.tap(finder);
        await tester.pumpAndSettle();
      }

      await shot('1-calc');
      await tester.drag(find.byType(ListView), const Offset(0, -600));
      await tester.pumpAndSettle();
      await shot('2-calc-result');
      await tester.drag(find.byType(ListView), const Offset(0, 2000));
      await tester.pumpAndSettle();

      await tap(find.text('Бар: 1400'));
      await shot('3-venue');
      await tap(find.byTooltip('Изменить позицию').first);
      tester.view.viewInsets = const FakeViewPadding(bottom: 800);
      await tester.pumpAndSettle();
      await shot('4-item');
      tester.view.resetViewInsets();
      await tap(find.text('Отмена'));
      await tap(find.byType(BackButton));

      pickReceiptFile = () async => jsonEncode({
            'retailPlace': 'Ресторан «Пример»',
            'totalSum': 241300,
            'items': [
              {'name': 'Куриные пальчики', 'quantity': 2, 'sum': 114400},
              {'name': 'Лимонад малина и мята 0,5', 'quantity': 1, 'sum': 63800},
              {'name': 'Яблоко в карамели 0,5', 'quantity': 0.5, 'sum': 63100},
            ],
          });
      await tester.drag(find.byType(ListView), const Offset(0, -250));
      await tester.pumpAndSettle();
      await shot('7-receipt-button');
      await tap(find.text('Загрузить чек из файла'));
      await shot('8-receipt');
      await tap(find.byType(BackButton));
      await tap(find.text('Выйти'));

      await tap(find.text('История'));
      await shot('5-history');
      await tap(find.text('Настройки'));
      await shot('6-settings');
    });
  }
}
