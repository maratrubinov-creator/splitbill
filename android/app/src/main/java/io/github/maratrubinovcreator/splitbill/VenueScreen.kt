// Экран одного заведения.
package io.github.maratrubinovcreator.splitbill

import androidx.activity.compose.BackHandler
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowBack
import androidx.compose.material.icons.filled.ArrowDropDown
import androidx.compose.material.icons.filled.Check
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.Edit
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChip
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Scaffold
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBar
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.launch

/** [done] получает сохранённое заведение или null, если пользователь вышел без сохранения. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun VenueScreen(people: Map<Int, String>, draft: Draft, others: Long, done: (Venue?) -> Unit) {
    // Редактируем копию, чтобы выход назад ничего не менял.
    var venue by remember(draft) { mutableStateOf(draft.venue) }
    val initialAmount = remember(draft) { if (draft.venue.amount == 0) "" else formatPlain(draft.venue.amount) }
    var amount by remember(draft) { mutableStateOf(initialAmount) }
    var leaving by remember(draft) { mutableStateOf(false) }
    var editing by remember(draft) { mutableStateOf<Int?>(null) } // -1 — новая позиция
    val snackbar = remember { SnackbarHostState() }
    val scope = rememberCoroutineScope()
    val changed = draft.imported || venue != draft.venue || amount != initialAmount
    val leave = { if (changed) leaving = true else done(null) }
    BackHandler { leave() }

    fun warn(text: String) {
        scope.launch {
            snackbar.currentSnackbarData?.dismiss()
            snackbar.showSnackbar(text)
        }
    }

    fun save() {
        // Если есть позиции (например, из чека), сумма чека равна их итогу и не меняется.
        val total = if (venue.items.isNotEmpty()) venue.items.sumOf { it.price.toLong() } else parseAmount(amount)?.toLong()
        val equal = venue.mode == SplitMode.equal
        when {
            equal && total == null -> warn("Введите сумму чека")
            others + (total ?: 0) > MAX_TOTAL -> warn("Сумма всего расчёта не может быть больше 10\u00A0000\u00A0000\u00A0₽")
            equal && venue.present.isEmpty() -> warn("Отметьте, кто присутствовал")
            !equal && venue.items.isEmpty() -> warn("Добавьте хотя бы одну позицию")
            !equal && venue.items.any { it.eaters.isEmpty() } ->
                warn("У каждой позиции отметьте хотя бы одного человека")
            else -> done(venue.copy(
                name = capitalize(venue.name.trim()).ifEmpty { "Заведение" },
                amount = total?.toInt() ?: 0,
            ))
        }
    }

    fun setItem(index: Int, item: Item) {
        venue = venue.copy(items = venue.items.toMutableList().also { it[index] = item })
    }

    Scaffold(
        containerColor = MaterialTheme.colorScheme.surfaceContainer,
        snackbarHost = { SnackbarHost(snackbar) },
        topBar = {
            TopAppBar(
                title = { Text("Заведение") },
                navigationIcon = { IconButton(leave) { Icon(Icons.AutoMirrored.Filled.ArrowBack, "Назад") } },
                colors = TopAppBarDefaults.topAppBarColors(
                    containerColor = MaterialTheme.colorScheme.surfaceContainer),
            )
        },
    ) { padding ->
        LazyColumn(
            Modifier.fillMaxSize().padding(padding).imePadding().padding(horizontal = 16.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp),
        ) {
            item { Field(venue.name, { venue = venue.copy(name = it) }, "Название") }
            item { PayerField(people, venue.payer) { venue = venue.copy(payer = it) } }
            item {
                SingleChoiceSegmentedButtonRow(Modifier.fillMaxWidth()) {
                    listOf(SplitMode.equal to "Поровну", SplitMode.items to "По позициям")
                        .forEachIndexed { i, (mode, title) ->
                            SegmentedButton(
                                selected = venue.mode == mode,
                                onClick = {
                                    venue = venue.copy(mode = mode)
                                    // Из чека с позициями сумма известна: подставляем её.
                                    if (mode == SplitMode.equal && parseAmount(amount) == null && venue.items.isNotEmpty()) {
                                        amount = formatPlain(itemsTotal(venue.items))
                                    }
                                },
                                shape = SegmentedButtonDefaults.itemShape(i, 2),
                            ) { Text(title) }
                        }
                }
            }
            if (venue.mode == SplitMode.equal) {
                if (venue.items.isNotEmpty()) {
                    item {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Text("Сумма чека", style = MaterialTheme.typography.titleMedium, modifier = Modifier.weight(1f))
                            AmountPill(itemsTotal(venue.items), MaterialTheme.typography.titleMedium)
                        }
                        Muted("Взята из позиций чека и не меняется. Чтобы изменить, поправьте позиции.")
                    }
                } else {
                    item { Field(amount, { amount = it }, "Сумма чека", number = true) }
                }
                item { Text("Кто присутствовал") }
                item { Chips(people, venue.present) { venue = venue.copy(present = it) } }
            } else {
                if (venue.items.isNotEmpty()) {
                    item {
                        val all = venue.items.all { it.eaters.size == people.size }
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Text("Всего по позициям", style = MaterialTheme.typography.titleMedium, modifier = Modifier.weight(1f))
                            AmountPill(itemsTotal(venue.items), MaterialTheme.typography.titleMedium)
                        }
                        if (draft.excess > 0) {
                            Text("Это на ${formatAmount(draft.excess)} больше итога чека, проверьте цены.",
                                color = MaterialTheme.colorScheme.error)
                        }
                        TextButton({
                            val eaters = if (all) emptySet() else people.keys
                            venue = venue.copy(items = venue.items.map { it.copy(eaters = eaters) })
                        }) { Text(if (all) "Снять все отметки" else "Отметить всех во всех позициях") }
                    }
                }
                itemsIndexed(venue.items) { index, item ->
                    Section {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Text("${item.name}: ${formatAmount(item.price)}",
                                style = MaterialTheme.typography.titleMedium,
                                modifier = Modifier.weight(1f).clickable { editing = index }
                                    .padding(vertical = 12.dp))
                            IconButton({ editing = index }) { Icon(Icons.Filled.Edit, "Изменить позицию") }
                            IconButton({
                                venue = venue.copy(items = venue.items.filterIndexed { i, _ -> i != index })
                            }) { Icon(Icons.Filled.Delete, "Удалить позицию") }
                        }
                        Chips(people, item.eaters) { setItem(index, item.copy(eaters = it)) }
                    }
                }
                item { BigOutlinedButton("Добавить позицию") { editing = -1 } }
            }
            item { Box(Modifier.padding(top = 12.dp, bottom = 16.dp)) { BigButton("Сохранить", onClick = ::save) } }
        }
    }

    editing?.let { index ->
        val current = venue.items.getOrNull(index)
        ItemDialog(current, { editing = null }) { item ->
            if (current == null) venue = venue.copy(items = venue.items + item) else setItem(index, item)
            editing = null
        }
    }
    if (leaving) {
        Confirm(
            "Выйти без сохранения?",
            if (draft.imported) "Чек не будет добавлен в расчёт." else "Изменения в этом заведении пропадут.",
            "Выйти", "Остаться",
            onYes = { done(null) },
            onNo = { leaving = false },
        )
    }
}

@Composable
private fun PayerField(people: Map<Int, String>, payer: Int, choose: (Int) -> Unit) {
    var open by remember { mutableStateOf(false) }
    Box {
        Section(Modifier.clickable { open = true }) {
            Muted("Кто платил по чеку")
            Row {
                Text(people[payer].orEmpty(), Modifier.weight(1f), style = MaterialTheme.typography.titleMedium)
                Icon(Icons.Filled.ArrowDropDown, null)
            }
        }
        DropdownMenu(open, { open = false }) {
            for ((id, name) in people) {
                DropdownMenuItem({ Text(name) }, {
                    choose(id)
                    open = false
                })
            }
        }
    }
}

@Composable
private fun Chips(people: Map<Int, String>, selected: Set<Int>, change: (Set<Int>) -> Unit) {
    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        for ((id, name) in people) {
            val on = id in selected
            FilterChip(
                selected = on,
                onClick = { change(if (on) selected - id else selected + id) },
                label = { Text(name) },
                leadingIcon = if (on) {
                    { Icon(Icons.Filled.Check, null) }
                } else null,
            )
        }
    }
}

@Composable
private fun ItemDialog(initial: Item?, onDismiss: () -> Unit, onSave: (Item) -> Unit) {
    var name by remember { mutableStateOf(initial?.name.orEmpty()) }
    var price by remember { mutableStateOf(initial?.let { formatPlain(it.price) }.orEmpty()) }
    var error by remember { mutableStateOf<String?>(null) }
    fun submit() {
        val value = parseAmount(price)
        if (value == null) {
            error = "Введите число больше нуля"
            return
        }
        onSave(Item(capitalize(name.trim()).ifEmpty { "Позиция" }, value, initial?.eaters.orEmpty()))
    }
    AlertDialog(
        onDismissRequest = onDismiss,
        title = { Text("Позиция чека") },
        text = {
            androidx.compose.foundation.layout.Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
                Field(name, { name = it }, "Название")
                Field(price, { price = it }, "Цена", number = true, error = error, onDone = ::submit)
            }
        },
        confirmButton = { TextButton(::submit) { Text(if (initial == null) "Добавить" else "Сохранить") } },
        dismissButton = { TextButton(onDismiss) { Text("Отмена") } },
    )
}
