// Разделы «История» и «Настройки».
package io.github.maratrubinovcreator.splitbill

import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.net.Uri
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
