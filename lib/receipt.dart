// Разбор электронного чека ФНС из файла JSON или HTML.
import 'dart:convert';

import 'package:html/parser.dart' as html;

import 'calc.dart';

class Receipt {
  Receipt(this.place, this.items, this.excess);

  final String place;

  /// Позиции с суммами в сотых долях.
  final List<({String name, int price})> items;

  /// На сколько сумма позиций больше итога чека; обычно 0.
  final int excess;
}

class ReceiptError implements Exception {
  ReceiptError(this.message);

  final String message;
}

typedef _Line = ({String name, num quantity, int sum});

/// Все чеки продажи из файла. В JSON их может быть несколько.
List<Receipt> parseReceipts(String text) {
  final body = text.replaceFirst('﻿', '').trim();
  final result = <Receipt>[];
  if (body.startsWith('{') || body.startsWith('[')) {
    try {
      _walk(jsonDecode(body), result);
    } on FormatException {
      throw ReceiptError('Файл JSON повреждён');
    }
  } else if (body.startsWith('<')) {
    _fromHtml(body, result);
  }
  if (result.isEmpty) {
    throw ReceiptError('В файле не нашлось чека. Нужен файл JSON или HTML');
  }
  return result;
}

void _walk(Object? node, List<Receipt> result) {
  if (node is List) {
    for (final child in node) {
      _walk(child, result);
    }
  } else if (node is Map) {
    final items = node['items'];
    final total = node['totalSum'];
    if (items is! List || total is! num) {
      for (final child in node.values) {
        _walk(child, result);
      }
      return;
    }
    // 1 означает продажу; возвраты не добавляем.
    if ((node['operationType'] ?? 1) != 1) return;
    _add(
      result,
      '${node['retailPlace'] ?? node['user'] ?? ''}',
      [
        for (final i in items)
          if (i is Map && i['sum'] is num)
            (
              name: '${i['name'] ?? ''}',
              quantity: i['quantity'] is num ? i['quantity'] as num : 1,
              sum: (i['sum'] as num).round(),
            ),
      ],
      total.round(),
    );
  }
}

/// "1,144.00" -> 114400.
int? _money(String text) {
  final value = double.tryParse(text.replaceAll(RegExp(r'[\s,]'), ''));
  return value == null ? null : (value * 100).round();
}

void _fromHtml(String body, List<Receipt> result) {
  final page = html.parse(body);
  final caption = page.querySelector('caption')?.text ?? '';
  if (caption.contains('Возврат')) return;

  final lines = <_Line>[];
  int? total;
  var place = '';
  var owner = '';
  for (final row in page.querySelectorAll('tr')) {
    final cells = [
      for (final c in row.children)
        if (c.localName == 'td') c.text.trim(),
    ];
    if (cells.isEmpty) continue;
    if (cells.length == 5 && int.tryParse(cells[0]) != null) {
      final sum = _money(cells[4]);
      if (sum != null) {
        lines.add((
          name: cells[1],
          quantity: double.tryParse(cells[3]) ?? 1,
          sum: sum,
        ));
      }
    } else if (cells.first.startsWith('ИТОГО')) {
      total = _money(cells.last);
    } else if (cells.first.startsWith('Место расчета:')) {
      place = cells.first.substring('Место расчета:'.length);
    } else if (cells.first.startsWith('Пользователь:')) {
      owner = cells.first.substring('Пользователь:'.length);
    }
  }
  _add(result, place.trim().isEmpty ? owner : place, lines,
      total ?? lines.fold(0, (sum, l) => sum + l.sum));
}

void _add(List<Receipt> result, String place, List<_Line> lines, int total) {
  final items = <({String name, int price})>[];
  for (final line in lines) {
    if (line.sum <= 0) continue;
    var name = capitalize(line.name.trim());
    if (name.isEmpty) name = 'Позиция';
    final q = line.quantity;
    if (q > 1 && q == q.roundToDouble()) name = '$name × ${q.round()}';
    items.add((name: name, price: line.sum));
  }
  if (items.isEmpty) return;
  final sum = items.fold(0, (s, i) => s + i.price);
  if (total > sum) {
    items.add((name: 'Разница до итога чека', price: total - sum));
  }
  final title = place.trim();
  result.add(Receipt(title.isEmpty ? 'Чек' : capitalize(title), items,
      sum > total ? sum - total : 0));
}
