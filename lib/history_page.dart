import 'package:material_ui/material_ui.dart';

import 'calc.dart';
import 'main.dart';
import 'meeting.dart';
import 'store.dart';

class HistoryPage extends StatelessWidget {
  const HistoryPage({super.key, required this.store, required this.onOpen});

  final Store store;
  final VoidCallback onOpen;

  Future<void> confirmDelete(BuildContext context, Meeting meeting) async {
    final yes = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text('Удалить расчёт?'),
        content: Text('«${meeting.name}» нельзя будет восстановить.'),
        actions: [
          TextButton(
              onPressed: () => Navigator.pop(context, false),
              child: const Text('Отмена')),
          TextButton(
              onPressed: () => Navigator.pop(context, true),
              child: const Text('Удалить')),
        ],
      ),
    );
    if (yes == true) store.delete(meeting);
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('История')),
      body: ListView(
        padding: pagePadding(context),
        children: [
          if (store.history.isEmpty)
            const Text('Здесь появятся ваши расчёты'),
          for (final m in store.history)
            Card(
              child: ListTile(
                contentPadding: const EdgeInsets.fromLTRB(20, 8, 8, 8),
                title: Text(m.name),
                subtitle: Text('${m.date} · сумма ${formatAmount(m.total)}\n'
                    '${m.people.values.join(', ')}'),
                trailing: IconButton(
                  tooltip: 'Удалить расчёт',
                  icon: const Icon(Icons.delete_outline),
                  onPressed: () => confirmDelete(context, m),
                ),
                onTap: () {
                  store.open(m);
                  onOpen();
                },
              ),
            ),
        ],
      ),
    );
  }
}
