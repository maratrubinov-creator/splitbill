// Раздел «Расчёт».
package io.github.maratrubinovcreator.splitbill

import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.Spacer
import android.content.Context
import androidx.compose.ui.text.style.TextDecoration
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.material3.Checkbox
import androidx.compose.material3.AssistChip
import android.content.Intent
import android.net.Uri
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.Edit
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.FilledTonalIconButton
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.InputChip
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.SnackbarDuration
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.SnackbarResult
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.input.KeyboardCapitalization
import com.google.mlkit.vision.barcode.common.Barcode
import com.google.mlkit.vision.codescanner.GmsBarcodeScannerOptions
import com.google.mlkit.vision.codescanner.GmsBarcodeScanning
import androidx.compose.ui.unit.dp
import java.io.ByteArrayOutputStream
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

private fun readReceipt(context: Context, uri: Uri): String {
    val input = context.contentResolver.openInputStream(uri) ?: throw ReceiptError("Не удалось открыть файл")
    input.use {
        val out = ByteArrayOutputStream()
        val buffer = ByteArray(16 * 1024)
        while (true) {
            val count = it.read(buffer)
            if (count < 0) break
            out.write(buffer, 0, count)
            if (out.size() > 5_000_000) throw ReceiptError("Файл слишком большой для чека")
        }
        return out.toString("UTF-8")
    }
}

/** Заготовки заведений из чеков. */
fun receiptDrafts(meeting: Meeting, receipts: List<Receipt>): List<Draft> = receipts.map {
    val venue = Venue(it.place, meeting.people.keys.first(), SplitMode.items,
        present = meeting.people.keys, items = it.items)
    Draft(null, venue, imported = true, excess = it.excess)
}

@Composable
fun CalcScreen(
    store: Store,
    modifier: Modifier,
    snackbar: SnackbarHostState,
    say: (String) -> Unit,
    edit: (List<Draft>) -> Unit,
) {
    val meeting = store.current
    val people = meeting.people
    val scope = rememberCoroutineScope()
    val context = LocalContext.current
    var name by remember(meeting.id) { mutableStateOf("") }
    var renaming by remember { mutableStateOf<Int?>(null) }
    var titling by remember { mutableStateOf(false) }
    var byPeople by remember { mutableStateOf(true) }

    val picker = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) { uri ->
        if (uri == null) return@rememberLauncherForActivityResult
        scope.launch {
            try {
                val receipts = withContext(Dispatchers.IO) { parseReceipts(readReceipt(context, uri)) }
                edit(receiptDrafts(store.current, receipts))
            } catch (e: ReceiptError) {
                say(e.message!!)
            } catch (e: Exception) {
                say("Не удалось открыть файл")
            }
        }
    }

    fun startScanner() {
        val options = GmsBarcodeScannerOptions.Builder().setBarcodeFormats(Barcode.FORMAT_QR_CODE).build()
        GmsBarcodeScanning.getClient(context, options).startScan()
            .addOnSuccessListener { code ->
                try {
                    val qr = parseQr(code.rawValue.orEmpty())
                    val meeting = store.current
                    val venue = Venue(qr.place, meeting.people.keys.first(), SplitMode.equal,
                        amount = qr.amount, present = meeting.people.keys)
                    edit(listOf(Draft(null, venue, imported = true)))
                } catch (e: ReceiptError) {
                    say(e.message!!)
                }
            }
            .addOnFailureListener { say("Не удалось открыть сканер QR-кодов. Нужны сервисы Google Play") }
    }

    fun scanQr() {
        try {
            startScanner()
        } catch (e: Throwable) {
            say("Не удалось открыть сканер QR-кодов")
        }
    }

    fun isTaken(value: String, except: Int? = null) =
        people.any { it.key != except && it.value.equals(value, ignoreCase = true) }

    fun addNamed(raw: String) {
        val value = capitalize(raw.trim())
        if (value.isEmpty()) return
        if (isTaken(value)) return say("Участник с таким именем уже есть")
        store.update { it.copy(people = it.people + (it.nextId to value), nextId = it.nextId + 1) }
        store.rememberFriend(value)
    }

    fun addPerson() {
        addNamed(name)
        name = ""
    }

    fun removePerson(id: Int) {
        val used = meeting.venues.any { v ->
            v.payer == id ||
                (v.mode == SplitMode.equal && id in v.present) ||
                (v.mode == SplitMode.items && v.items.any { id in it.eaters })
        }
        if (used) return say("Сначала уберите этого человека из заведений")
        store.update { m ->
            m.copy(people = m.people - id, venues = m.venues.map { v ->
                v.copy(present = v.present - id, items = v.items.map { it.copy(eaters = it.eaters - id) })
            })
        }
    }

    fun deleteVenue(index: Int) {
        val id = meeting.id
        val venue = meeting.venues[index]
        store.update { m -> m.copy(venues = m.venues.filterIndexed { i, _ -> i != index }) }
        scope.launch {
            snackbar.currentSnackbarData?.dismiss()
            val result = snackbar.showSnackbar("«${venue.name}» удалено", "Отменить", duration = SnackbarDuration.Long)
            if (result == SnackbarResult.ActionPerformed) store.restoreVenue(id, index, venue)
        }
    }

    val titles = MaterialTheme.typography
    Column(modifier.fillMaxSize().statusBarsPadding()) {
        Row(Modifier.padding(start = 20.dp, end = 8.dp, top = 8.dp), verticalAlignment = Alignment.CenterVertically) {
            Text(if (meeting.isEmpty) "Кто кому должен" else meeting.name,
                style = titles.headlineSmall, modifier = Modifier.weight(1f).padding(vertical = 8.dp))
            if (!meeting.isEmpty) {
                IconButton({ titling = true }) { Icon(Icons.Filled.Edit, "Переименовать") }
                IconButton({ store.startNew() }) { Icon(Icons.Filled.Add, "Новый расчёт") }
            }
        }
        LazyColumn(
            Modifier.fillMaxSize().padding(horizontal = 16.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp),
        ) {
            item {
                Section {
                    Text("Участники", style = titles.titleLarge)
                    Row(verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                        Field(name, { name = it }, "Имя", Modifier.weight(1f),
                            capitalization = KeyboardCapitalization.Words, onDone = ::addPerson)
                        FilledTonalIconButton(::addPerson) { Icon(Icons.Filled.Add, "Добавить участника") }
                    }
                    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        for ((id, person) in people) {
                            InputChip(
                                selected = false,
                                onClick = { renaming = id },
                                label = { Text(person) },
                                trailingIcon = {
                                    Icon(Icons.Filled.Close, "Убрать: $person",
                                        Modifier.size(18.dp).clickable { removePerson(id) })
                                },
                            )
                        }
                    }
                    if (people.isNotEmpty()) Muted("Нажмите на имя, чтобы изменить его.")
                    val suggestions = store.friends.filter { f -> people.none { it.value.equals(f, ignoreCase = true) } }
                    if (suggestions.isNotEmpty()) {
                        Muted("Постоянные участники:")
                        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            for (friend in suggestions) {
                                AssistChip(onClick = { addNamed(friend) }, label = { Text("+ $friend") })
                            }
                        }
                    }
                }
            }
            item { Heading("Заведения") }
            itemsIndexed(meeting.venues) { index, venue ->
                Card(
                    onClick = { edit(listOf(Draft(index, venue))) },
                    shape = RoundedCornerShape(28.dp),
                    colors = CardDefaults.cardColors(containerColor = MaterialTheme.colorScheme.surfaceBright),
                ) {
                    Row(Modifier.padding(start = 20.dp, top = 12.dp, bottom = 12.dp, end = 8.dp),
                        verticalAlignment = Alignment.CenterVertically) {
                        Column(Modifier.weight(1f)) {
                            Text(venue.name, style = titles.titleMedium)
                            Muted("Платил(а): ${people[venue.payer]}")
                        }
                        Spacer(Modifier.width(8.dp))
                        AmountPill(venue.total, titles.titleMedium)
                        IconButton({ deleteVenue(index) }) { Icon(Icons.Filled.Delete, "Удалить заведение") }
                    }
                }
            }
            item {
                Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    BigButton(
                        if (people.size < 2) "Добавьте хотя бы двух участников" else "Добавить заведение",
                        enabled = people.size >= 2,
                    ) {
                        val venue = Venue("Заведение ${meeting.venues.size + 1}", people.keys.first(),
                            present = people.keys)
                        edit(listOf(Draft(null, venue)))
                    }
                    if (people.size >= 2) {
                        BigOutlinedButton("Загрузить чек из файла") { picker.launch(arrayOf("*/*")) }
                        Muted("JSON или HTML из приложения «Проверка чеков»")
                        BigOutlinedButton("Сканировать QR чека") { scanQr() }
                        Muted("Из QR берутся сумма и дата; позиции добавьте или загрузите файлом")
                    }
                }
            }
            if (meeting.venues.isNotEmpty()) {
                item { Heading("Итог") }
                item {
                    Section {
                        val transfers = settleDirect(meeting.venues)
                        if (transfers.isEmpty()) Text("Переводы не нужны")
                        for (t in transfers) {
                            TransferRow("${people[t.from]} → ${people[t.to]}", t.amount, meeting.isPaid(t)) {
                                store.update { it.togglePaid(t) }
                            }
                        }
                        if (transfers.isNotEmpty()) {
                            val left = transfers.filter { !meeting.isPaid(it) }
                            Muted(if (left.isEmpty()) "Все переводы сделаны"
                            else "Осталось перевести: ${formatAmount(left.sumOf { it.amount })}")
                            BigOutlinedButton("Поделиться итогом") {
                                shareTotals(context, shareText(meeting, store.myName, store.requisites))
                            }
                        }
                        HorizontalDivider(Modifier.padding(vertical = 8.dp))
                        Text("Кто сколько потратил", style = titles.titleMedium)
                        for ((id, person) in people) {
                            val paid = meeting.venues.filter { it.payer == id }.sumOf { it.total }
                            val own = meeting.venues.sumOf { shares(it)[id] ?: 0 }
                            Column(Modifier.fillMaxWidth().padding(top = 4.dp)) {
                                Text(person, style = titles.bodyLarge)
                                Muted("Заплатил(а) по чекам: ${formatAmount(paid)}")
                                Muted("Потратил(а) на себя: ${formatAmount(own)}")
                            }
                        }
                    }
                }
                item { Heading("Сводка по позициям") }
                item {
                    SingleChoiceSegmentedButtonRow(Modifier.fillMaxWidth()) {
                        listOf("По участникам", "По заведениям").forEachIndexed { i, title ->
                            SegmentedButton(
                                selected = byPeople == (i == 0),
                                onClick = { byPeople = i == 0 },
                                shape = SegmentedButtonDefaults.itemShape(i, 2),
                            ) { Text(title) }
                        }
                    }
                }
                if (byPeople) itemsIndexed(people.entries.toList()) { _, (id, person) ->
                    val report = personReport(meeting.venues, id)
                    Section {
                        AmountRow(person, report.sumOf { it.total }, titles.titleLarge)
                        if (report.isEmpty()) Muted("Ничего не отмечено")
                        for (part in report) {
                            HorizontalDivider(Modifier.padding(vertical = 4.dp))
                            AmountRow(part.venue, part.total, titles.titleMedium)
                            for ((label, value) in part.lines) AmountRow(label, value, titles.bodyMedium)
                        }
                    }
                } else itemsIndexed(meeting.venues) { _, venue ->
                    Section {
                        AmountRow("${venue.name} · платил(а) ${people[venue.payer]}", venue.total, titles.titleLarge)
                        for ((id, person) in people) {
                            val part = personReport(listOf(venue), id).firstOrNull() ?: continue
                            HorizontalDivider(Modifier.padding(vertical = 4.dp))
                            AmountRow(person, part.total, titles.titleMedium)
                            for ((label, value) in part.lines) AmountRow(label, value, titles.bodyMedium)
                        }
                    }
                }
            }
            item { Column(Modifier.padding(bottom = 4.dp)) {} }
        }
    }

    renaming?.let { id ->
        NameDialog("Имя участника", people[id].orEmpty(), { renaming = null }) { text ->
            val value = capitalize(text.trim())
            renaming = null
            if (value.isEmpty()) return@NameDialog
            if (isTaken(value, id)) say("Участник с таким именем уже есть")
            else store.update { it.copy(people = it.people + (id to value)) }
        }
    }
    if (titling) {
        NameDialog("Название расчёта", meeting.title, { titling = false }) { text ->
            titling = false
            store.update { it.copy(title = capitalize(text.trim())) }
        }
    }
}

private fun shareTotals(context: Context, text: String) {
    val send = Intent(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_TEXT, text)
    context.startActivity(Intent.createChooser(send, "Поделиться итогом").addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
}

/** Перевод с отметкой «сделан»: сделанные зачёркнуты. */
@Composable
private fun TransferRow(label: String, amount: Int, paid: Boolean, onToggle: () -> Unit) {
    val style = MaterialTheme.typography.titleMedium
    Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
        Text(label,
            style = style.copy(textDecoration = if (paid) TextDecoration.LineThrough else null),
            modifier = Modifier.weight(1f))
        AmountPill(amount, style)
        Checkbox(
            checked = paid,
            onCheckedChange = { onToggle() },
            modifier = Modifier.semantics { contentDescription = "Перевод сделан: $label" },
        )
    }
}

@Composable
fun NameDialog(heading: String, initial: String, onDismiss: () -> Unit, onSave: (String) -> Unit) {
    var value by remember { mutableStateOf(initial) }
    AlertDialog(
        onDismissRequest = onDismiss,
        title = { Text(heading) },
        text = { Field(value, { value = it }, heading, onDone = { onSave(value) }) },
        confirmButton = { TextButton({ onSave(value) }) { Text("Сохранить") } },
        dismissButton = { TextButton(onDismiss) { Text("Отмена") } },
    )
}
