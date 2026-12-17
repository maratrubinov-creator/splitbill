// Действия в интерфейсе на эмуляторе и снимки экранов.
package io.github.maratrubinovcreator.splitbill

import android.content.Context
import android.graphics.Bitmap
import androidx.compose.ui.test.hasScrollToNodeAction
import androidx.compose.ui.test.hasText
import androidx.compose.ui.test.junit4.createEmptyComposeRule
import androidx.compose.ui.test.onAllNodesWithContentDescription
import androidx.compose.ui.test.onAllNodesWithText
import androidx.compose.ui.test.onFirst
import androidx.compose.ui.test.onNodeWithContentDescription
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performScrollToNode
import androidx.test.core.app.ActivityScenario
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import java.io.File
import org.json.JSONArray
import org.junit.Assert.assertEquals
import org.junit.Before
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith

@RunWith(AndroidJUnit4::class)
class UiTest {
    @get:Rule
    val rule = createEmptyComposeRule()

    private val instrumentation = InstrumentationRegistry.getInstrumentation()
    private val context: Context = instrumentation.targetContext

    private fun prefs(name: String) = context.getSharedPreferences(name, Context.MODE_PRIVATE)

    /** Данные в том виде, в каком их оставила прежняя версия приложения. */
    @Before
    fun seed() {
        val meeting = Meeting("1", "2026-12-14T10:00:00.000", "", mapOf(0 to "Аня", 1 to "Борис", 2 to "Вера"),
            listOf(Venue("Бар", 0, SplitMode.items, items = listOf(
                Item("Сидр", 50000, setOf(1)), Item("Пицца", 90000, setOf(0, 1, 2))))), 3)
        prefs("splitbill").edit().clear().commit()
        prefs("FlutterSharedPreferences").edit().clear()
            .putString("flutter.history", JSONArray(listOf(meeting.toJson())).toString())
            .putString("flutter.current", "1")
            .putString("flutter.theme", "light")
            .commit()
    }

    private fun shot(name: String) {
        rule.waitForIdle()
        Thread.sleep(700)
        val folder = File(context.getExternalFilesDir(null), "shots").apply { mkdirs() }
        val bitmap = instrumentation.uiAutomation.takeScreenshot()
        File(folder, "$name.png").outputStream().use { bitmap.compress(Bitmap.CompressFormat.PNG, 100, it) }
    }

    @Test
    fun screensAndActions() {
        ActivityScenario.launch(MainActivity::class.java).use {
            rule.onNodeWithText("Платил(а): Аня").assertExists()
            rule.onAllNodesWithText(formatAmount(140000)).onFirst().assertExists()
            shot("1-calc")
            rule.onNodeWithContentDescription("Удалить заведение").performClick()
            rule.onNodeWithText("Отменить").performClick()
            rule.onNodeWithText("Платил(а): Аня").performClick()
            shot("2-venue")
            rule.onAllNodesWithContentDescription("Изменить позицию").onFirst().performClick()
            shot("3-item")
            rule.onNodeWithText("Отмена").performClick()
            rule.onNodeWithContentDescription("Назад").performClick()
            rule.onNodeWithText("Выйти без сохранения?").assertDoesNotExist()
            rule.onNodeWithText("История").performClick()
            shot("4-history")
            rule.onNodeWithText("Настройки").performClick()
            shot("5-settings")
            rule.onNode(hasScrollToNodeAction()).performScrollToNode(hasText("Тёмная"))
            rule.onNodeWithText("Тёмная").performClick()
            rule.onNodeWithText("Расчёт").performClick()
            shot("6-calc-dark")
            val list = rule.onNode(hasScrollToNodeAction())
            list.performScrollToNode(hasText("Пицца (${formatAmount(90000)} на 3)"))
            shot("6a-by-people")
            list.performScrollToNode(hasText("По заведениям"))
            rule.onNodeWithText("По заведениям").performClick()
            list.performScrollToNode(hasText("Бар · платил(а) Аня"))
            shot("6b-by-venues")
        }
        assertEquals("dark", prefs("splitbill").getString("theme", null))
        assertEquals(1, Store.open(context).current.venues.size)
    }

    @Test
    fun receiptImport() {
        val receipt = parseReceipts(
            """{"retailPlace":"Ресторан «Пример»","totalSum":177500,"items":[
               {"name":"Куриные пальчики","quantity":2,"sum":114400},
               {"name":"Яблоко в карамели 0,5","quantity":0.5,"sum":63100}]}""")
        val meeting = Store.open(context).current
        val draft = receiptDrafts(meeting, receipt).single()
        assertEquals(2, draft.venue.items.size)
        assertEquals(177500, draft.venue.total)
    }
}
