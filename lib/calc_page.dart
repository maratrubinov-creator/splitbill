import 'package:flutter/material.dart';

import 'calc.dart';
import 'main.dart';
import 'meeting.dart';
import 'store.dart';
import 'venue_page.dart';

class CalcPage extends StatefulWidget {
  const CalcPage({super.key, required this.store});

  final Store store;

  @override
  State<CalcPage> createState() => _CalcPageState();
}

class _CalcPageState extends State<CalcPage> {
  final nameField = TextEditingController();

  Meeting get meeting => widget.store.current;
  Map<int, String> get people => meeting.people;
  List<Venue> get venues => meeting.venues;

  /// Меняет расчёт и сразу сохраняет его.
  void update(VoidCallback change) {
    setState(change);
    widget.store.changed();
  }

  Future<void> rename() async {
    final title = await showDialog<String>(
      context: context,
      builder: (_) => TitleDialog(initial: meeting.title),
    );
    if (title == null || !mounted) return;
    update(() => meeting.title = capitalize(title.trim()));
  }

  @override
  void dispose() {
    nameField.dispose();
    super.dispose();
  }

  void addPerson() {
    final name = capitalize(nameField.text.trim());
    if (name.isEmpty || people.containsValue(name)) return;
    update(() => people[meeting.nextId++] = name);
    nameField.clear();
  }

  bool isUsed(int id) => venues.any((v) =>
      v.payer == id ||
      (v.mode == SplitMode.equal && v.present.contains(id)) ||
      (v.mode == SplitMode.items && v.items.any((i) => i.eaters.contains(id))));

  void removePerson(int id) {
    if (isUsed(id)) {
      ScaffoldMessenger.of(context).showSnackBar(const SnackBar(
        content: Text('Сначала уберите этого человека из заведений'),
      ));
      return;
    }
    update(() {
      people.remove(id);
      for (final v in venues) {
        v.present.remove(id);
        for (final item in v.items) {
          item.eaters.remove(id);
        }
      }
    });
  }

  Future<void> openVenue([Venue? venue]) async {
    final edited = venue ??
        (Venue(name: 'Заведение ${venues.length + 1}', payer: people.keys.first)
          ..present = people.keys.toSet());
    final saved = await Navigator.push<Venue>(
      context,
      MaterialPageRoute(builder: (_) => VenuePage(people: people, venue: edited)),
    );
    if (saved == null || !mounted) return;
    update(() {
      if (venue == null) {
        venues.add(saved);
      } else {
        venues[venues.indexOf(venue)] = saved;
      }
    });
  }

  String shareList(Map<int, int> shares) => shares.entries
      .map((e) => '${people[e.key]} ${formatAmount(e.value)}')
      .join(', ');

  Widget summaryLine(String title, int price, Map<int, int> shares) =>
      ListTile(
        dense: true,
        title: Text('$title: ${formatAmount(price)}'),
        subtitle: Text(shareList(shares)),
      );

  int paidBy(int id) => venues
      .where((v) => v.payer == id)
      .fold(0, (sum, v) => sum + v.total);

  int shareOf(int id) =>
      venues.fold(0, (sum, v) => sum + (shares(v)[id] ?? 0));

  @override
  Widget build(BuildContext context) {
    final transfers = settleDirect(venues);
    final titles = Theme.of(context).textTheme;

    return Scaffold(
      appBar: AppBar(
        title: Text(meeting.isEmpty ? 'Кто кому должен' : meeting.name),
        actions: [
          if (!meeting.isEmpty) ...[
            IconButton(
              tooltip: 'Переименовать',
              icon: const Icon(Icons.edit_outlined),
              onPressed: rename,
            ),
            IconButton(
              tooltip: 'Новый расчёт',
              icon: const Icon(Icons.add_circle_outline),
              onPressed: widget.store.startNew,
            ),
          ],
        ],
      ),
      body: ListView(
          padding: pagePadding(context),
          children: [
            Text('Участники', style: titles.titleLarge),
            Row(children: [
              Expanded(
                child: TextField(
                  controller: nameField,
                  textCapitalization: TextCapitalization.words,
                  decoration: const InputDecoration(labelText: 'Имя'),
                  onSubmitted: (_) => addPerson(),
                ),
              ),
              IconButton(onPressed: addPerson, icon: const Icon(Icons.add)),
            ]),
            Wrap(spacing: 8, children: [
              for (final p in people.entries)
                InputChip(
                  label: Text(p.value),
                  onDeleted: () => removePerson(p.key),
                ),
            ]),
            const SizedBox(height: 24),
            Text('Заведения', style: titles.titleLarge),
            for (final v in venues)
              ListTile(
                title: Text('${v.name}: ${formatAmount(v.total)}'),
                subtitle: Text('Платил(а): ${people[v.payer]}'),
                onTap: () => openVenue(v),
                trailing: IconButton(
                  icon: const Icon(Icons.delete),
                  onPressed: () => update(() => venues.remove(v)),
                ),
              ),
            const SizedBox(height: 8),
            FilledButton(
              onPressed: people.length < 2 ? null : () => openVenue(),
              child: Text(people.length < 2
                  ? 'Добавьте хотя бы двух участников'
                  : 'Добавить заведение'),
            ),
            const SizedBox(height: 24),
            Text('Итог', style: titles.titleLarge),
            if (venues.isNotEmpty) ...[
              for (final p in people.entries)
                Text('${p.value}: заплачено ${formatAmount(paidBy(p.key))}, '
                    'своя доля ${formatAmount(shareOf(p.key))}'),
              const SizedBox(height: 8),
            ],
            if (transfers.isEmpty) const Text('Переводы не нужны'),
            for (final t in transfers)
              ListTile(
                title: Text('${people[t.from]} → ${people[t.to]}'),
                trailing: Text(formatAmount(t.amount), style: titles.titleMedium),
              ),
          if (venues.isNotEmpty) ...[
            const SizedBox(height: 24),
            Text('Сводка по позициям', style: titles.titleLarge),
            for (final v in venues) ...[
              const SizedBox(height: 8),
              Text('${v.name} (платил(а) ${people[v.payer]})',
                  style: titles.titleMedium),
              if (v.mode == SplitMode.equal)
                summaryLine('Чек поровну', v.total, shares(v))
              else
                for (final item in v.items)
                  summaryLine(item.name, item.price,
                      split(item.price, item.eaters)),
            ],
          ],
          ],
        ),
    );
  }
}

class TitleDialog extends StatefulWidget {
  const TitleDialog({super.key, required this.initial});

  final String initial;

  @override
  State<TitleDialog> createState() => _TitleDialogState();
}

class _TitleDialogState extends State<TitleDialog> {
  late final field = TextEditingController(text: widget.initial);

  @override
  void dispose() {
    field.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return AlertDialog(
      title: const Text('Название расчёта'),
      content: TextField(
        controller: field,
        autofocus: true,
        textCapitalization: TextCapitalization.sentences,
        onSubmitted: (value) => Navigator.pop(context, value),
      ),
      actions: [
        TextButton(
            onPressed: () => Navigator.pop(context),
            child: const Text('Отмена')),
        TextButton(
            onPressed: () => Navigator.pop(context, field.text),
            child: const Text('Сохранить')),
      ],
    );
  }
}
