import 'package:flutter_test/flutter_test.dart';
import 'package:splitbill/calc.dart';

void main() {
  test('пример: два заведения, трое', () {
    final cafe = Venue(name: 'Кафе', payer: 0)
      ..amount = 300000
      ..present = {0, 1, 2};
    final bar = Venue(name: 'Бар', payer: 1)
      ..amount = 150000
      ..present = {0, 1, 2};
    final result = settle(balances([cafe, bar]));
    expect(result.length, 1);
    expect(result.first.from, 2);
    expect(result.first.to, 0);
    expect(result.first.amount, 150000);
  });

  test('копейки не теряются', () {
    final shares = split(10000, {0, 1, 2});
    expect(shares.values.reduce((a, b) => a + b), 10000);
  });

  test('деление по позициям', () {
    final v = Venue(name: 'Кафе', payer: 0)
      ..mode = SplitMode.items
      ..items = [
        Item(name: 'Пицца', price: 90000, eaters: {0, 1, 2}),
        Item(name: 'Кофе', price: 20000, eaters: {1}),
      ];
    expect(balances([v]), {0: 80000, 1: -50000, 2: -30000});
  });

  test('прямые долги: случай с тремя участниками', () {
    final first = Venue(name: '1', payer: 0)
      ..mode = SplitMode.items
      ..items = [
        Item(name: 'Сидр', price: 50000, eaters: {1}),
        Item(name: 'Сидр', price: 60000, eaters: {2}),
        Item(name: 'Сидр', price: 100000, eaters: {0}),
      ];
    final second = Venue(name: '2', payer: 2)
      ..amount = 150000
      ..present = {0, 1, 2};
    final result = [
      for (final t in settleDirect([first, second])) (t.from, t.to, t.amount),
    ];
    expect(result, [(1, 0, 50000), (1, 2, 50000), (2, 0, 10000)]);
  });

  test('минимум переводов', () {
    final result = settle({0: 500, 1: 300, 2: -300, 3: -200, 4: -300});
    expect(result.length, 3);
  });
}
