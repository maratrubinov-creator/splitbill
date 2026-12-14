// Расчёты без интерфейса. Все суммы хранятся целым числом сотых долей,
// чтобы не было ошибок округления.

enum SplitMode { equal, items }

class Item {
  Item({required this.name, required this.price, required this.eaters});

  String name;
  int price;
  Set<int> eaters; // кто это ел или пил
}

class Venue {
  Venue({required this.name, required this.payer});

  String name;
  int payer;
  SplitMode mode = SplitMode.equal;
  int amount = 0; // сумма чека при делении поровну
  Set<int> present = {};
  List<Item> items = [];

  int get total => mode == SplitMode.equal
      ? amount
      : items.fold(0, (sum, item) => sum + item.price);
}

class Transfer {
  Transfer(this.from, this.to, this.amount);

  final int from;
  final int to;
  final int amount;
}

/// Делит сумму на людей. Остаток раздаётся по одной сотой.
Map<int, int> split(int amount, Set<int> people) {
  if (people.isEmpty) return {};
  final ids = people.toList()..sort();
  final base = amount ~/ ids.length;
  final rest = amount % ids.length;
  return {
    for (var i = 0; i < ids.length; i++) ids[i]: base + (i < rest ? 1 : 0),
  };
}

/// Плюс: человеку должны. Минус: должен он.
Map<int, int> balances(List<Venue> venues) {
  final result = <int, int>{};
  void add(int id, int value) => result[id] = (result[id] ?? 0) + value;

  for (final venue in venues) {
    add(venue.payer, venue.total);
    if (venue.mode == SplitMode.equal) {
      split(venue.amount, venue.present).forEach((id, v) => add(id, -v));
    } else {
      for (final item in venue.items) {
        split(item.price, item.eaters).forEach((id, v) => add(id, -v));
      }
    }
  }
  return result;
}

/// Доли людей в чеке одного заведения.
Map<int, int> shares(Venue venue) {
  if (venue.mode == SplitMode.equal) {
    return split(venue.amount, venue.present);
  }
  final result = <int, int>{};
  for (final item in venue.items) {
    split(item.price, item.eaters)
        .forEach((id, v) => result[id] = (result[id] ?? 0) + v);
  }
  return result;
}

/// Прямые долги: каждый должен тому, кто за него платил.
/// Встречные долги одной пары взаимно вычитаются.
List<Transfer> settleDirect(List<Venue> venues) {
  // Ключ: пара (меньший id, больший id). Плюс: первый должен второму.
  final debts = <(int, int), int>{};
  for (final venue in venues) {
    shares(venue).forEach((id, value) {
      final payer = venue.payer;
      if (id == payer) return;
      final key = id < payer ? (id, payer) : (payer, id);
      debts[key] = (debts[key] ?? 0) + (id < payer ? value : -value);
    });
  }
  return [
    for (final e in debts.entries)
      if (e.value > 0)
        Transfer(e.key.$1, e.key.$2, e.value)
      else if (e.value < 0)
        Transfer(e.key.$2, e.key.$1, -e.value),
  ]..sort((a, b) => a.from != b.from ? a.from - b.from : a.to - b.to);
}

/// Переводы, закрывающие все долги.
/// До 16 должников и получателей число переводов минимально.
List<Transfer> settle(Map<int, int> balance) {
  final ids = balance.keys.where((id) => balance[id] != 0).toList()..sort();
  final n = ids.length;
  if (n == 0) return [];
  if (n > 16) return _greedy(ids, balance);

  // Ищем, на сколько независимых групп с нулевой суммой делятся участники.
  final size = 1 << n;
  final sum = List<int>.filled(size, 0);
  final groups = List<int>.filled(size, 0);
  for (var mask = 1; mask < size; mask++) {
    var best = 0;
    for (var i = 0; i < n; i++) {
      final bit = 1 << i;
      if (mask & bit == 0) continue;
      sum[mask] = sum[mask ^ bit] + balance[ids[i]]!;
      if (groups[mask ^ bit] > best) best = groups[mask ^ bit];
    }
    groups[mask] = best + (sum[mask] == 0 ? 1 : 0);
  }

  final result = <Transfer>[];
  var group = <int>[];
  var mask = size - 1;
  while (mask != 0) {
    final need = groups[mask] - (sum[mask] == 0 ? 1 : 0);
    for (var i = 0; i < n; i++) {
      final bit = 1 << i;
      if (mask & bit != 0 && groups[mask ^ bit] == need) {
        group.add(ids[i]);
        mask ^= bit;
        break;
      }
    }
    if (sum[mask] == 0) {
      result.addAll(_greedy(group, balance));
      group = [];
    }
  }
  return result;
}

List<Transfer> _greedy(List<int> ids, Map<int, int> balance) {
  final left = {for (final id in ids) id: balance[id]!};
  final result = <Transfer>[];
  while (true) {
    int? debtor;
    int? creditor;
    for (final id in ids) {
      final v = left[id]!;
      if (v < 0 && (debtor == null || v < left[debtor]!)) debtor = id;
      if (v > 0 && (creditor == null || v > left[creditor]!)) creditor = id;
    }
    if (debtor == null || creditor == null) return result;
    final owe = -left[debtor]!;
    final get = left[creditor]!;
    final amount = owe < get ? owe : get;
    result.add(Transfer(debtor, creditor, amount));
    left[debtor] = left[debtor]! + amount;
    left[creditor] = left[creditor]! - amount;
  }
}

/// "1500", "1500,5", "99.90" -> сотые доли. null, если это не число.
int? parseAmount(String text) {
  final value = double.tryParse(text.trim().replaceAll(',', '.'));
  if (value == null || !value.isFinite || value <= 0 || value > 1e9) return null;
  final cents = (value * 100).round();
  return cents > 0 ? cents : null;
}

String formatAmount(int cents) {
  final sign = cents < 0 ? '-' : '';
  final abs = cents.abs();
  final rest = abs % 100;
  final whole = '$sign${abs ~/ 100}';
  return rest == 0 ? whole : '$whole,${rest.toString().padLeft(2, '0')}';
}
