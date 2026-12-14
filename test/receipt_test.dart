// Разбор чеков и их загрузка. Данные выдуманные, строение как у файлов ФНС.
import 'dart:convert';

import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shared_preferences/shared_preferences.dart';
import 'package:splitbill/calc.dart';
import 'package:splitbill/main.dart';
import 'package:splitbill/meeting.dart';
import 'package:splitbill/receipt.dart';
import 'package:splitbill/receipt_file.dart';
import 'package:splitbill/store.dart';

String json({int total = 207500, int operation = 1}) => jsonEncode([
      {
        'ticket': {
          'document': {
            'receipt': {
              'retailPlace': 'Бар «Пример»',
              'operationType': operation,
              'totalSum': total,
              'items': [
                {'name': 'Пальчики', 'price': 57200, 'quantity': 2, 'sum': 114400},
                {'name': 'Яблоко 0,5', 'price': 126200, 'quantity': 0.5, 'sum': 63100},
                {'name': 'морс', 'price': 30000, 'quantity': 1, 'sum': 30000},
              ],
            }
          }
        }
      }
    ]);

const page = '''
<html><body><table><caption><ul><li>КАССОВЫЙ ЧЕК</li><li><b>Приход</b></li></ul></caption>
<thead><tr><th>№</th><th>Название</th></tr></thead><tbody>
<tr>
  <td>1</td>
  <td><span> Пальчики </span></td>
  <td class="summ">572.00</td><td>2.0</td><td class="summ">1,144.00</td>
</tr>
<tr><td colspan="2">НДС не облагается</td></tr>
<tr><td>2</td><td><span>Яблоко 0,5</span></td>
  <td class="summ">1,262.00</td><td>0.5</td><td class="summ">631.00</td></tr>
<tr><td colspan="2"><h1>ИТОГО:</h1></td><td colspan="3" class="summ"><h1>1,775.00</h1></td></tr>
<tr><td colspan="5">Пользователь: ООО «Пример»</td><tr>
<tr><td colspan="5">Место расчета: Бар «Пример»</td><tr>
<tr><th colspan="5"</th><div></div></tr>
</tbody></table></body></html>''';

void main() {
  test('чек из JSON', () {
    final r = parseReceipts(json()).single;
    expect(r.place, 'Бар «Пример»');
    expect(r.items, [
      (name: 'Пальчики × 2', price: 114400),
      (name: 'Яблоко 0,5', price: 63100),
      (name: 'Морс', price: 30000),
    ]);
    expect(r.excess, 0);
  });

  test('чек из HTML', () {
    final r = parseReceipts(page).single;
    expect(r.place, 'Бар «Пример»');
    expect(r.items, [
      (name: 'Пальчики × 2', price: 114400),
      (name: 'Яблоко 0,5', price: 63100),
    ]);
    expect(r.excess, 0);
  });

  test('расхождение с итогом чека не теряется', () {
    expect(parseReceipts(json(total: 217500)).single.items.last,
        (name: 'Разница до итога чека', price: 10000));
    expect(parseReceipts(json(total: 200000)).single.excess, 7500);
  });

  test('не чек и возврат отклоняются', () {
    for (final text in ['привет', '{', '[]', '<html></html>', json(operation: 2)]) {
      expect(() => parseReceipts(text), throwsA(isA<ReceiptError>()));
    }
  });

  testWidgets('чек загружается в расчёт', (tester) async {
    tester.view.physicalSize = const Size(1200, 4000);
    tester.view.devicePixelRatio = 2;
    addTearDown(tester.view.reset);
    tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(
        const MethodChannel('io.material.plugins/dynamic_color'),
        (_) async => null);
    final original = pickReceiptFile;
    addTearDown(() => pickReceiptFile = original);
    pickReceiptFile = () async => json();

    final meeting = Meeting(id: '1', created: DateTime(2026, 12, 14));
    meeting.people.addAll({0: 'Аня', 1: 'Борис'});
    meeting.nextId = 2;
    SharedPreferences.setMockInitialValues({
      'current': '1',
      'history': jsonEncode([meeting.toJson()]),
    });
    final store = Store(await SharedPreferences.getInstance());
    await tester.pumpWidget(SplitApp(store: store));
    await tester.pumpAndSettle();
    Future<void> tap(Finder finder) async {
      await tester.tap(finder);
      await tester.pumpAndSettle();
    }

    await tap(find.text('Загрузить чек из файла'));
    await tap(find.byType(BackButton));
    expect(find.text('Выйти без сохранения?'), findsOneWidget);
    await tap(find.text('Остаться'));
    await tap(find.text('Отметить всех во всех позициях'));
    await tap(find.widgetWithText(FilledButton, 'Сохранить'));

    final venue = store.current.venues.single;
    expect(venue.name, 'Бар «Пример»');
    expect(venue.total, 207500);
    expect(shares(venue).values.reduce((a, b) => a + b), 207500);
  });
}
