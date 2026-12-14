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
      builder: (_) =>
          TitleDialog(heading: 'Название расчёта', initial: meeting.title),
    );
    if (title == null || !mounted) return;
    update(() => meeting.title = capitalize(title.trim()));
  }

  @override
  void dispose() {
    nameField.dispose();
    super.dispose();
  }

  void say(String text) => ScaffoldMessenger.of(context)
      .showSnackBar(SnackBar(content: Text(text)));

  bool isTaken(String name, [int? except]) => people.entries.any(
      (p) => p.key != except && p.value.toLowerCase() == name.toLowerCase());

  Future<void> renamePerson(int id) async {
    final text = await showDialog<String>(
      context: context,
      builder: (_) =>
          TitleDialog(heading: 'Имя участника', initial: people[id]!),
    );
    if (text == null || !mounted) return;
    final name = capitalize(text.trim());
    if (name.isEmpty) return;
    if (isTaken(name, id)) return say('Участник с таким именем уже есть');
    update(() => people[id] = name);
  }

  void deleteVenue(Venue venue) {
    final from = meeting;
    final store = widget.store;
    final index = venues.indexOf(venue);
    update(() => venues.remove(venue));
    ScaffoldMessenger.of(context)
      ..hideCurrentSnackBar()
      ..showSnackBar(SnackBar(
        content: Text('«${venue.name}» удалено'),
        duration: const Duration(seconds: 6),
        persist: false,
        action: SnackBarAction(
          label: 'Отменить',
          onPressed: () => store.restoreVenue(from, index, venue),
        ),
      ));
  }

  void addPerson() {
    final name = capitalize(nameField.text.trim());
    if (name.isEmpty) return;
    if (isTaken(name)) return say('Участник с таким именем уже есть');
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

  int paidBy(int id) => venues
      .where((v) => v.payer == id)
      .fold(0, (sum, v) => sum + v.total);

  int shareOf(int id) =>
      venues.fold(0, (sum, v) => sum + (shares(v)[id] ?? 0));

  Widget section(List<Widget> children) => Card(
        child: Padding(
          padding: const EdgeInsets.all(20),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: children,
          ),
        ),
      );

  Widget heading(String text) => Padding(
        padding: const EdgeInsets.fromLTRB(4, 12, 4, 12),
        child: Text(text, style: Theme.of(context).textTheme.titleLarge),
      );

  /// Строка «подпись — сумма».
  Widget amountRow(String label, int value, TextStyle? style) => Padding(
        padding: const EdgeInsets.symmetric(vertical: 6),
        child: Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Expanded(child: Text(label, style: style)),
            const SizedBox(width: 12),
            Text(formatAmount(value), style: style),
          ],
        ),
      );

  @override
  Widget build(BuildContext context) {
    final transfers = settleDirect(venues);
    final titles = Theme.of(context).textTheme;
    final muted = titles.bodyMedium
        ?.copyWith(color: Theme.of(context).colorScheme.onSurfaceVariant);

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
          section([
            Text('Участники', style: titles.titleLarge),
            const SizedBox(height: 16),
            Row(children: [
              Expanded(
                child: TextField(
                  controller: nameField,
                  textCapitalization: TextCapitalization.words,
                  decoration: const InputDecoration(labelText: 'Имя'),
                  onSubmitted: (_) => addPerson(),
                ),
              ),
              const SizedBox(width: 12),
              IconButton.filledTonal(
                tooltip: 'Добавить участника',
                onPressed: addPerson,
                icon: const Icon(Icons.add),
              ),
            ]),
            if (people.isNotEmpty) ...[
              const SizedBox(height: 16),
              Wrap(spacing: 8, runSpacing: 0, children: [
                for (final p in people.entries)
                  InputChip(
                    label: Text(p.value),
                    tooltip: 'Переименовать',
                    onPressed: () => renamePerson(p.key),
                    onDeleted: () => removePerson(p.key),
                  ),
              ]),
            ],
          ]),
          heading('Заведения'),
          for (final v in venues)
            Card(
              clipBehavior: Clip.antiAlias,
              child: ListTile(
                contentPadding: const EdgeInsets.fromLTRB(20, 8, 8, 8),
                title: Text('${v.name}: ${formatAmount(v.total)}'),
                subtitle: Text('Платил(а): ${people[v.payer]}'),
                onTap: () => openVenue(v),
                trailing: IconButton(
                  tooltip: 'Удалить заведение',
                  icon: const Icon(Icons.delete_outline),
                  onPressed: () => deleteVenue(v),
                ),
              ),
            ),
          FilledButton(
            onPressed: people.length < 2 ? null : () => openVenue(),
            child: Text(people.length < 2
                ? 'Добавьте хотя бы двух участников'
                : 'Добавить заведение'),
          ),
          if (venues.isNotEmpty) ...[
            const SizedBox(height: 12),
            heading('Итог'),
            section([
              if (transfers.isEmpty) const Text('Переводы не нужны'),
              for (final t in transfers)
                amountRow('${people[t.from]} → ${people[t.to]}', t.amount,
                    titles.titleMedium),
              const Divider(height: 32),
              Text('Кто сколько потратил', style: titles.titleMedium),
              for (final p in people.entries)
                Padding(
                  padding: const EdgeInsets.only(top: 12),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(p.value, style: titles.bodyLarge),
                      Text('Заплатил(а) по чекам: ${formatAmount(paidBy(p.key))}',
                          style: muted),
                      Text('Потратил(а) на себя: ${formatAmount(shareOf(p.key))}',
                          style: muted),
                    ],
                  ),
                ),
            ]),
            heading('Сводка по позициям'),
            for (final v in venues)
              section([
                Text('${v.name} · платил(а) ${people[v.payer]}',
                    style: titles.titleMedium),
                const SizedBox(height: 8),
                if (v.mode == SplitMode.equal) ...[
                  amountRow('Чек поровну', v.total, titles.bodyLarge),
                  Text(shareList(shares(v)), style: muted),
                ] else
                  for (final (i, part) in itemShares(v).indexed) ...[
                    amountRow(v.items[i].name, v.items[i].price,
                        titles.bodyLarge),
                    Text(shareList(part), style: muted),
                    const SizedBox(height: 4),
                  ],
              ]),
          ],
        ],
      ),
    );
  }
}

class TitleDialog extends StatefulWidget {
  const TitleDialog(
      {super.key, required this.heading, required this.initial});

  final String heading;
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
      title: Text(widget.heading),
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
