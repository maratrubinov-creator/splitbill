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

/// Делит сумму на людей. Остаток раздаётся по одной сотой,
/// начиная с участника номер [start].
Map<int, int> split(int amount, Set<int> people, [int start = 0]) {
  if (people.isEmpty) return {};
  final ids = people.toList()..sort();
  final base = amount ~/ ids.length;
  final rest = amount % ids.length;
  return {
    for (var i = 0; i < ids.length; i++) ids[i]: base + ((i - start) % ids.length < rest ? 1 : 0),
  };
}

/// Доли по каждой позиции. Лишние сотые по очереди достаются разным людям.
List<Map<int, int>> itemShares(Venue venue) {
  var start = 0;
  final result = <Map<int, int>>[];
  for (final item in venue.items) {
    result.add(split(item.price, item.eaters, start));
    if (item.eaters.isNotEmpty) start += item.price % item.eaters.length;
  }
  return result;
}

/// Доли людей в чеке одного заведения.
Map<int, int> shares(Venue venue) {
  if (venue.mode == SplitMode.equal) {
    return split(venue.amount, venue.present);
  }
  final result = <int, int>{};
  for (final part in itemShares(venue)) {
    part.forEach((id, v) => result[id] = (result[id] ?? 0) + v);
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

/// "1500", "1500,5", "99.90" -> сотые доли. null, если это не число.
int? parseAmount(String text) {
  final value = double.tryParse(
      text.replaceAll(RegExp(r'\s'), '').replaceAll(',', '.'));
  if (value == null || !value.isFinite || value <= 0 || value > 1e9) return null;
  final cents = (value * 100).round();
  return cents > 0 ? cents : null;
}

/// Первая буква заглавная: для клавиатур без автоматического регистра.
String capitalize(String text) =>
    text.isEmpty ? text : text[0].toUpperCase() + text.substring(1);

String formatAmount(int cents) {
  final sign = cents < 0 ? '-' : '';
  final abs = cents.abs();
  final rest = abs % 100;
  final whole = '$sign${abs ~/ 100}';
  return rest == 0 ? whole : '$whole,${rest.toString().padLeft(2, '0')}';
}
