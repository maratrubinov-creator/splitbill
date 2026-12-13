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

  test('минимум переводов', () {
    final result = settle({0: 500, 1: 300, 2: -300, 3: -200, 4: -300});
    expect(result.length, 3);
  });
}
