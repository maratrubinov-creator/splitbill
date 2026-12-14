import 'calc.dart';

/// Один расчёт: участники и заведения.
class Meeting {
  Meeting({required this.id, required this.created, this.title = ''});

  factory Meeting.create() {
    final now = DateTime.now();
    return Meeting(id: '${now.microsecondsSinceEpoch}', created: now);
  }

  final String id;
  final DateTime created;
  String title;
  final Map<int, String> people = {};
  final List<Venue> venues = [];
  int nextId = 0;

  bool get isEmpty => people.isEmpty && venues.isEmpty;

  String get date {
    String two(int n) => n.toString().padLeft(2, '0');
    return '${two(created.day)}.${two(created.month)}.${created.year}';
  }

  String get name => title.isEmpty ? 'Расчёт от $date' : title;

  int get total => venues.fold(0, (sum, v) => sum + v.total);

  Map<String, dynamic> toJson() => {
        'id': id,
        'created': created.toIso8601String(),
        'title': title,
        'nextId': nextId,
        'people': {for (final p in people.entries) '${p.key}': p.value},
        'venues': [
          for (final v in venues)
            {
              'name': v.name,
              'payer': v.payer,
              'mode': v.mode.name,
              'amount': v.amount,
              'present': v.present.toList(),
              'items': [
                for (final i in v.items)
                  {
                    'name': i.name,
                    'price': i.price,
                    'eaters': i.eaters.toList(),
                  },
              ],
            },
        ],
      };

  static Meeting fromJson(Map<String, dynamic> json) {
    final meeting = Meeting(
      id: json['id'] as String,
      created: DateTime.parse(json['created'] as String),
      title: json['title'] as String,
    )..nextId = json['nextId'] as int;
    (json['people'] as Map<String, dynamic>).forEach(
        (key, value) => meeting.people[int.parse(key)] = value as String);
    for (final v in json['venues'] as List) {
      meeting.venues.add(
        Venue(name: v['name'] as String, payer: v['payer'] as int)
          ..mode = SplitMode.values.byName(v['mode'] as String)
          ..amount = v['amount'] as int
          ..present = Set<int>.from(v['present'] as List)
          ..items = [
            for (final i in v['items'] as List)
              Item(
                name: i['name'] as String,
                price: i['price'] as int,
                eaters: Set<int>.from(i['eaters'] as List),
              ),
          ],
      );
    }
    return meeting;
  }
}
