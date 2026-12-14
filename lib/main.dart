import 'package:flutter/material.dart';

import 'calc.dart';

void main() => runApp(const SplitApp());

class SplitApp extends StatelessWidget {
  const SplitApp({super.key});

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
      title: 'Кто кому должен',
      theme: ThemeData(colorSchemeSeed: Colors.teal),
      home: const HomePage(),
    );
  }
}

class HomePage extends StatefulWidget {
  const HomePage({super.key});

  @override
  State<HomePage> createState() => _HomePageState();
}

class _HomePageState extends State<HomePage> {
  final Map<int, String> people = {};
  final List<Venue> venues = [];
  final nameField = TextEditingController();
  int nextId = 0;

  @override
  void dispose() {
    nameField.dispose();
    super.dispose();
  }

  void addPerson() {
    final name = capitalize(nameField.text.trim());
    if (name.isEmpty || people.containsValue(name)) return;
    setState(() => people[nextId++] = name);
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
    setState(() {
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
    setState(() {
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
      appBar: AppBar(title: const Text('Кто кому должен')),
      body: SafeArea(
        child: ListView(
          padding: const EdgeInsets.all(16),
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
                  onPressed: () => setState(() => venues.remove(v)),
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
      ),
    );
  }
}

class VenuePage extends StatefulWidget {
  const VenuePage({super.key, required this.people, required this.venue});

  final Map<int, String> people;
  final Venue venue;

  @override
  State<VenuePage> createState() => _VenuePageState();
}

class _VenuePageState extends State<VenuePage> {
  // Редактируем копию, чтобы выход назад ничего не менял.
  late final TextEditingController name;
  late final TextEditingController amount;
  late int payer;
  late SplitMode mode;
  late Set<int> present;
  late List<Item> items;

  @override
  void initState() {
    super.initState();
    final v = widget.venue;
    name = TextEditingController(text: v.name);
    amount = TextEditingController(
        text: v.amount == 0 ? '' : formatAmount(v.amount));
    payer = v.payer;
    mode = v.mode;
    present = {...v.present};
    items = [
      for (final i in v.items)
        Item(name: i.name, price: i.price, eaters: {...i.eaters}),
    ];
  }

  @override
  void dispose() {
    name.dispose();
    amount.dispose();
    super.dispose();
  }

  void warn(String text) => ScaffoldMessenger.of(context)
      .showSnackBar(SnackBar(content: Text(text)));

  void save() {
    final total = parseAmount(amount.text);
    if (mode == SplitMode.equal && total == null) {
      return warn('Введите сумму чека');
    }
    if (mode == SplitMode.equal && present.isEmpty) {
      return warn('Отметьте, кто присутствовал');
    }
    if (mode == SplitMode.items && items.isEmpty) {
      return warn('Добавьте хотя бы одну позицию');
    }
    if (mode == SplitMode.items && items.any((i) => i.eaters.isEmpty)) {
      return warn('У каждой позиции отметьте хотя бы одного человека');
    }
    final venue = Venue(name: capitalize(name.text.trim()), payer: payer)
      ..mode = mode
      ..amount = total ?? 0
      ..present = present
      ..items = items;
    Navigator.pop(context, venue);
  }

  Widget chips(Set<int> selected) {
    return Wrap(spacing: 8, children: [
      for (final p in widget.people.entries)
        FilterChip(
          label: Text(p.value),
          selected: selected.contains(p.key),
          onSelected: (on) => setState(
              () => on ? selected.add(p.key) : selected.remove(p.key)),
        ),
    ]);
  }

  Future<void> addItem() async {
    final item = await showDialog<Item>(
      context: context,
      builder: (_) => const ItemDialog(),
    );
    if (item == null || !mounted) return;
    setState(() => items.add(item));
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Заведение')),
      body: SafeArea(
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            TextField(
              controller: name,
              textCapitalization: TextCapitalization.sentences,
              decoration: const InputDecoration(labelText: 'Название'),
            ),
            const SizedBox(height: 16),
            const Text('Кто платил по чеку'),
            DropdownButton<int>(
              isExpanded: true,
              value: payer,
              items: [
                for (final p in widget.people.entries)
                  DropdownMenuItem(value: p.key, child: Text(p.value)),
              ],
              onChanged: (id) => setState(() => payer = id!),
            ),
            const SizedBox(height: 16),
            SegmentedButton<SplitMode>(
              segments: const [
                ButtonSegment(value: SplitMode.equal, label: Text('Поровну')),
                ButtonSegment(value: SplitMode.items, label: Text('По позициям')),
              ],
              selected: {mode},
              onSelectionChanged: (s) => setState(() => mode = s.first),
            ),
            const SizedBox(height: 16),
            if (mode == SplitMode.equal) ...[
              TextField(
                controller: amount,
                keyboardType:
                    const TextInputType.numberWithOptions(decimal: true),
                decoration: const InputDecoration(labelText: 'Сумма чека'),
              ),
              const SizedBox(height: 16),
              const Text('Кто присутствовал'),
              chips(present),
            ] else ...[
              for (final item in items)
                Card(
                  child: Padding(
                    padding: const EdgeInsets.all(12),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Row(children: [
                          Expanded(
                            child: Text(
                                '${item.name}: ${formatAmount(item.price)}'),
                          ),
                          IconButton(
                            icon: const Icon(Icons.delete),
                            onPressed: () => setState(() => items.remove(item)),
                          ),
                        ]),
                        chips(item.eaters),
                      ],
                    ),
                  ),
                ),
              OutlinedButton(
                  onPressed: addItem, child: const Text('Добавить позицию')),
            ],
            const SizedBox(height: 24),
            FilledButton(onPressed: save, child: const Text('Сохранить')),
          ],
        ),
      ),
    );
  }
}

class ItemDialog extends StatefulWidget {
  const ItemDialog({super.key});

  @override
  State<ItemDialog> createState() => _ItemDialogState();
}

class _ItemDialogState extends State<ItemDialog> {
  final name = TextEditingController();
  final price = TextEditingController();
  String? error;

  @override
  void dispose() {
    name.dispose();
    price.dispose();
    super.dispose();
  }

  void submit() {
    final value = parseAmount(price.text);
    if (value == null) {
      setState(() => error = 'Введите число больше нуля');
      return;
    }
    final title = capitalize(name.text.trim());
    Navigator.pop(
      context,
      Item(
          name: title.isEmpty ? 'Позиция' : title,
          price: value,
          eaters: <int>{}),
    );
  }

  @override
  Widget build(BuildContext context) {
    return AlertDialog(
      title: const Text('Позиция чека'),
      content: Column(mainAxisSize: MainAxisSize.min, children: [
        TextField(
          controller: name,
          autofocus: true,
          textCapitalization: TextCapitalization.sentences,
          decoration: const InputDecoration(labelText: 'Название'),
        ),
        TextField(
          controller: price,
          keyboardType: const TextInputType.numberWithOptions(decimal: true),
          decoration: InputDecoration(labelText: 'Цена', errorText: error),
          onSubmitted: (_) => submit(),
        ),
      ]),
      actions: [
        TextButton(
            onPressed: () => Navigator.pop(context),
            child: const Text('Отмена')),
        TextButton(onPressed: submit, child: const Text('Добавить')),
      ],
    );
  }
}
