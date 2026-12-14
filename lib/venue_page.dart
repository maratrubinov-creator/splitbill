import 'dart:convert';

import 'package:material_ui/material_ui.dart';

import 'calc.dart';

class VenuePage extends StatefulWidget {
  const VenuePage({
    super.key,
    required this.people,
    required this.venue,
    this.imported = false,
    this.excess = 0,
  });

  /// Заведение заполнено из чека и ещё не сохранено.
  final bool imported;

  /// На сколько сумма позиций чека больше его итога.
  final int excess;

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
    initial = snapshot();
    name.addListener(() => setState(() {}));
    amount.addListener(() => setState(() {}));
  }

  late final String initial;

  /// Всё введённое на экране одной строкой, чтобы заметить изменения.
  String snapshot() => jsonEncode([
        name.text,
        amount.text,
        payer,
        mode.name,
        present.toList()..sort(),
        [
          for (final i in items) [i.name, i.price, i.eaters.toList()..sort()],
        ],
      ]);

  Future<void> confirmLeave() async {
    final leave = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text('Выйти без сохранения?'),
        content: Text(widget.imported
            ? 'Чек не будет добавлен в расчёт.'
            : 'Изменения в этом заведении пропадут.'),
        actions: [
          TextButton(
              onPressed: () => Navigator.pop(context, false),
              child: const Text('Остаться')),
          TextButton(
              onPressed: () => Navigator.pop(context, true),
              child: const Text('Выйти')),
        ],
      ),
    );
    if (leave == true && mounted) Navigator.pop(context);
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
    return Wrap(spacing: 8, runSpacing: 0, children: [
      for (final p in widget.people.entries)
        FilterChip(
          label: Text(p.value),
          selected: selected.contains(p.key),
          onSelected: (on) => setState(
              () => on ? selected.add(p.key) : selected.remove(p.key)),
        ),
    ]);
  }

  bool get allMarked =>
      items.every((i) => i.eaters.length == widget.people.length);

  void toggleAll() {
    final mark = !allMarked;
    setState(() {
      for (final i in items) {
        i.eaters = mark ? widget.people.keys.toSet() : <int>{};
      }
    });
  }

  Future<void> addItem() async {
    final item = await showDialog<Item>(
      context: context,
      builder: (_) => const ItemDialog(),
    );
    if (item == null || !mounted) return;
    setState(() => items.add(item));
  }

  Future<void> editItem(Item current) async {
    final item = await showDialog<Item>(
      context: context,
      builder: (_) => ItemDialog(initial: current),
    );
    if (item == null || !mounted) return;
    setState(() => items[items.indexOf(current)] = item);
  }

  @override
  Widget build(BuildContext context) {
    return PopScope(
      canPop: !widget.imported && snapshot() == initial,
      onPopInvokedWithResult: (didPop, result) {
        if (!didPop) confirmLeave();
      },
      child: Scaffold(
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
            InputDecorator(
            decoration: const InputDecoration(labelText: 'Кто платил по чеку'),
            child: DropdownButtonHideUnderline(
              child: DropdownButton<int>(
                isExpanded: true,
                isDense: true,
                value: payer,
                items: [
                  for (final p in widget.people.entries)
                    DropdownMenuItem(value: p.key, child: Text(p.value)),
                ],
                onChanged: (id) => setState(() => payer = id!),
              ),
            ),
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
            if (items.isNotEmpty) ...[
              Text(
                'Всего по позициям: '
                '${formatAmount(items.fold(0, (s, i) => s + i.price))}',
                style: Theme.of(context).textTheme.titleMedium,
              ),
              if (widget.excess > 0)
                Text(
                  'Это на ${formatAmount(widget.excess)} больше итога чека, '
                  'проверьте цены.',
                  style:
                      TextStyle(color: Theme.of(context).colorScheme.error),
                ),
              Align(
                alignment: Alignment.centerLeft,
                child: TextButton(
                  onPressed: toggleAll,
                  child: Text(allMarked
                      ? 'Снять все отметки'
                      : 'Отметить всех во всех позициях'),
                ),
              ),
            ],
            for (final item in items)
              Card(
                child: Padding(
                  padding: const EdgeInsets.fromLTRB(20, 8, 8, 20),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Row(children: [
                        Expanded(
                          child: InkWell(
                            onTap: () => editItem(item),
                            child: Padding(
                              padding: const EdgeInsets.symmetric(vertical: 12),
                              child: Text(
                                '${item.name}: ${formatAmount(item.price)}',
                                style: Theme.of(context).textTheme.titleMedium,
                              ),
                            ),
                          ),
                        ),
                        IconButton(
                          tooltip: 'Изменить позицию',
                          icon: const Icon(Icons.edit_outlined),
                          onPressed: () => editItem(item),
                        ),
                        IconButton(
                          tooltip: 'Удалить позицию',
                          icon: const Icon(Icons.delete_outline),
                          onPressed: () => setState(() => items.remove(item)),
                        ),
                      ]),
                      const SizedBox(height: 4),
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
    ),
    );
  }
}

class ItemDialog extends StatefulWidget {
  const ItemDialog({super.key, this.initial});

  /// Позиция для изменения; null, если добавляется новая.
  final Item? initial;

  @override
  State<ItemDialog> createState() => _ItemDialogState();
}

class _ItemDialogState extends State<ItemDialog> {
  late final name = TextEditingController(text: widget.initial?.name);
  late final price = TextEditingController(
      text: widget.initial == null
          ? ''
          : formatAmount(widget.initial!.price));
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
          eaters: {...?widget.initial?.eaters}),
    );
  }

  @override
  Widget build(BuildContext context) {
    return AlertDialog(
      scrollable: true,
      title: const Text('Позиция чека'),
      content: Column(mainAxisSize: MainAxisSize.min, children: [
        TextField(
          controller: name,
          autofocus: true,
          textCapitalization: TextCapitalization.sentences,
          decoration: const InputDecoration(labelText: 'Название'),
        ),
        const SizedBox(height: 16),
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
        TextButton(
            onPressed: submit,
            child: Text(widget.initial == null ? 'Добавить' : 'Сохранить')),
      ],
    );
  }
}
