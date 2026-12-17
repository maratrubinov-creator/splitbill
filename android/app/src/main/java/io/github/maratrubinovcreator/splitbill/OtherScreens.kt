// Разделы «История» и «Настройки».
package io.github.maratrubinovcreator.splitbill

import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.activity.result.contract.ActivityResultContracts
import androidx.activity.compose.rememberLauncherForActivityResult
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.SegmentedButton
import androidx.compose.material3.SegmentedButtonDefaults
import androidx.compose.material3.SingleChoiceSegmentedButtonRow
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

@Composable
private fun Page(title: String, modifier: Modifier, content: androidx.compose.foundation.lazy.LazyListScope.() -> Unit) {
    Column(modifier.fillMaxSize().statusBarsPadding()) {
        Text(title, style = MaterialTheme.typography.headlineSmall,
            modifier = Modifier.padding(horizontal = 20.dp, vertical = 16.dp))
        LazyColumn(
            Modifier.fillMaxSize().padding(horizontal = 16.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp),
            content = content,
        )
    }
}

@Composable
fun HistoryScreen(store: Store, modifier: Modifier, onOpen: () -> Unit) {
    var deleting by remember { mutableStateOf<Meeting?>(null) }
    Page("История", modifier) {
        if (store.history.isEmpty()) item { Text("Здесь появятся ваши расчёты") }
        items(store.history) { meeting ->
            Card(
                onClick = {
                    store.open(meeting)
                    onOpen()
                },
                shape = RoundedCornerShape(28.dp),
                colors = CardDefaults.cardColors(containerColor = MaterialTheme.colorScheme.surfaceBright),
            ) {
                Row(Modifier.padding(start = 20.dp, top = 12.dp, bottom = 12.dp, end = 8.dp),
                    verticalAlignment = Alignment.CenterVertically) {
                    Column(Modifier.weight(1f)) {
                        Text(meeting.name, style = MaterialTheme.typography.titleMedium)
                        Muted("${meeting.date} · сумма ${formatAmount(meeting.total)}")
                        Muted(meeting.people.values.joinToString(", "))
                    }
                    IconButton({ deleting = meeting }) { Icon(Icons.Filled.Delete, "Удалить расчёт") }
                }
            }
        }
    }
    deleting?.let { meeting ->
        Confirm("Удалить расчёт?", "«${meeting.name}» нельзя будет восстановить.", "Удалить", "Отмена",
            onYes = {
                store.delete(meeting)
                deleting = null
            },
            onNo = { deleting = null })
    }
}

@Composable
fun SettingsScreen(store: Store, modifier: Modifier, update: Update?, found: (Update?) -> Unit, say: (String) -> Unit) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    var status by remember { mutableStateOf(update?.let { "Доступна сборка ${it.build}" }.orEmpty()) }
    var busy by remember { mutableStateOf(false) }

    val exporter = rememberLauncherForActivityResult(ActivityResultContracts.CreateDocument("application/json")) { uri ->
        if (uri == null) return@rememberLauncherForActivityResult
        scope.launch {
            val ok = withContext(Dispatchers.IO) {
                runCatching {
                    context.contentResolver.openOutputStream(uri, "wt")!!.use { it.write(store.exportJson().toByteArray()) }
                }.isSuccess
            }
            say(if (ok) "История сохранена в файл" else "Не удалось сохранить файл")
        }
    }
    val importer = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) { uri ->
        if (uri == null) return@rememberLauncherForActivityResult
        scope.launch {
            try {
                val text = withContext(Dispatchers.IO) {
                    context.contentResolver.openInputStream(uri)!!.use { input ->
                        val out = java.io.ByteArrayOutputStream()
                        val buffer = ByteArray(16 * 1024)
                        while (true) {
                            val count = input.read(buffer)
                            if (count < 0) break
                            out.write(buffer, 0, count)
                            if (out.size() > 20_000_000) throw IllegalArgumentException("large")
                        }
                        out.toString("UTF-8")
                    }
                }
                val added = store.importJson(text)
                say(if (added == 0) "Новых расчётов в файле нет" else "Добавлено расчётов: $added")
            } catch (e: Exception) {
                say("Не удалось прочитать файл: это не копия истории «Кто кому должен»")
            }
        }
    }

    fun check() {
        busy = true
        status = "Проверяю…"
        scope.launch {
            try {
                val result = withContext(Dispatchers.IO) { checkUpdate() }
                status = if (result == null) "У вас последняя версия" else "Доступна сборка ${result.build}"
                found(result)
            } catch (e: UpdateError) {
                status = e.message!!
            } catch (e: Exception) {
                status = "Не удалось проверить обновления"
            }
            busy = false
        }
    }

    Page("Настройки", modifier) {
        store.backup?.let { backup ->
            item {
                Section {
                    Text("Часть истории не прочиталась")
                    BigOutlinedButton("Скопировать резервную копию") {
                        val clipboard = context.getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
                        clipboard.setPrimaryClip(ClipData.newPlainText("splitbill", backup))
                        say("Копия в буфере обмена")
                    }
                }
            }
        }
        item {
            val crash = remember { context.getSharedPreferences("splitbill", Context.MODE_PRIVATE).getString("last_crash", null) }
            if (crash != null) Section {
                Text("Последний сбой", style = MaterialTheme.typography.titleLarge)
                Muted(crash.lineSequence().take(6).joinToString("\n"))
                BigOutlinedButton("Скопировать сведения о сбое") {
                    val clipboard = context.getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
                    clipboard.setPrimaryClip(ClipData.newPlainText("splitbill", crash))
                    say("Скопировано")
                }
            }
        }
        item {
            Section {
                Text("Мои реквизиты", style = MaterialTheme.typography.titleLarge)
                Field(store.myName, { store.setMyDetails(it, store.requisites) }, "Моё имя",
                    capitalization = KeyboardCapitalization.Words)
                Field(store.requisites, { store.setMyDetails(store.myName, it) }, "Телефон или карта для переводов")
                Muted("Добавляются в итог, который вы отправляете друзьям. Хранятся только на этом устройстве.")
            }
        }
        item {
            Section {
                Text("Постоянные участники", style = MaterialTheme.typography.titleLarge)
                if (store.friends.isEmpty()) Muted("Список пополняется сам, когда вы добавляете участников в расчёт.")
                for (friend in store.friends) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Text(friend, Modifier.weight(1f))
                        IconButton({ store.forgetFriend(friend) }) { Icon(Icons.Filled.Delete, "Убрать из списка: $friend") }
                    }
                }
            }
        }
        item {
            Section {
                Text("Резервная копия", style = MaterialTheme.typography.titleLarge)
                Muted("Вся история и список постоянных участников одним файлом: для переноса на другой телефон или компьютер.")
                BigOutlinedButton("Сохранить историю в файл") { exporter.launch("splitbill-history.json") }
                BigOutlinedButton("Загрузить историю из файла") { importer.launch(arrayOf("*/*")) }
            }
        }
        item {
            Section {
                Text("Тема", style = MaterialTheme.typography.titleLarge)
                SingleChoiceSegmentedButtonRow(Modifier.fillMaxWidth()) {
                    listOf("Система", "Светлая", "Тёмная").forEachIndexed { i, title ->
                        SegmentedButton(
                            selected = store.theme.ordinal == i,
                            onClick = { store.chooseTheme(ThemeMode.entries[i]) },
                            shape = SegmentedButtonDefaults.itemShape(i, 3),
                            icon = {},
                        ) { Text(title) }
                    }
                }
            }
        }
        item {
            Section {
                Text("Обновление", style = MaterialTheme.typography.titleLarge)
                Text("Установлена сборка ${BuildConfig.BUILD}")
                if (status.isNotEmpty()) Text(status)
                if (update == null) {
                    BigButton("Проверить обновления", enabled = !busy, onClick = ::check)
                } else {
                    BigButton("Установить обновление", enabled = !busy) {
                        busy = true
                        status = "Скачиваю…"
                        scope.launch {
                            try {
                                val file = withContext(Dispatchers.IO) {
                                    downloadUpdate(context, update) { percent ->
                                        scope.launch { status = "Скачиваю: $percent%" }
                                    }
                                }
                                status = if (installUpdate(context, file)) {
                                    "Подтвердите установку в окне системы"
                                } else {
                                    "Разрешите установку для «Кто кому должен» и нажмите кнопку ещё раз"
                                }
                            } catch (e: UpdateError) {
                                status = e.message!!
                            } catch (e: Exception) {
                                status = "Не удалось установить обновление"
                            }
                            busy = false
                        }
                    }
                }
            }
        }
    }
}
