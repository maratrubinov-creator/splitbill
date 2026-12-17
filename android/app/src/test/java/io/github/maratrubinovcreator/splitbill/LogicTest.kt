// Проверки логики: расчёты и чеки. Данные выдуманные.
package io.github.maratrubinovcreator.splitbill

import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Assert.assertThrows
import org.junit.Test

class LogicTest {
    private fun json(total: Int, operation: Int = 1) =
        """[{"ticket":{"document":{"receipt":{"retailPlace":"Бар «Пример»","operationType":$operation,
        "totalSum":$total,"items":[
        {"name":"Пальчики","price":57200,"quantity":2,"sum":114400},
        {"name":"Яблоко 0,5","price":126200,"quantity":0.5,"sum":63100},
        {"name":"морс","price":30000,"quantity":1,"sum":30000}]}}}}]"""

    private val page = """<html><body><table><caption><ul><li>КАССОВЫЙ ЧЕК</li><li><b>Приход</b></li></ul></caption>
        <thead><tr><th>№</th><th>Название</th></tr></thead><tbody>
        <tr>
          <td>1</td>
          <td><span> Пальчики </span></td>
          <td class="summ">572.00</td><td>2.0</td><td class="summ">1,144.00</td>
        </tr>
        <tr><td colspan="2">НДС не облагается</td></tr>
        <tr><td>2</td><td><span>Яблоко 0,5</span></td>
          <td class="summ">1,262.00</td><td>0.5</td><td class="summ">631.00</td></tr>
        <tr><td colspan="2"><h1>ИТОГО:</h1></td><td colspan="3" class="summ"><h1>1,775.00</h1></td></tr>
        <tr><td colspan="5">Пользователь: ООО &quot;Пример&quot;</td><tr>
        <tr><td colspan="5">Место расчета: Бар «Пример»</td><tr>
        <tr><th colspan="5"</th><div></div></tr>
        </tbody></table></body></html>"""

    @Test
    fun calculations() {
        assertEquals(10000, split(10000, setOf(0, 1, 2)).values.sum())
        val even = Venue("Бар", 0, SplitMode.items, items = List(2) { Item("а", 100, setOf(0, 1, 2)) })
        assertEquals(listOf(67, 67, 66), shares(even).values.toList())
        val first = Venue("1", 0, SplitMode.items, items = listOf(
            Item("Сидр", 50000, setOf(1)), Item("Сидр", 60000, setOf(2)), Item("Сидр", 100000, setOf(0))))
        val second = Venue("2", 2, amount = 150000, present = setOf(0, 1, 2))
        assertEquals(
            listOf(Transfer(1, 0, 50000), Transfer(1, 2, 50000), Transfer(2, 0, 10000)),
            settleDirect(listOf(first, second)))
        assertEquals(150050, parseAmount("1 500,5"))
        assertNull(parseAmount("abc"))
        assertNull(parseAmount("-1"))
        assertEquals("1\u00A0500,50\u00A0₽", formatAmount(150050))
        assertEquals("0,05\u00A0₽", formatAmount(5))
        assertEquals("1\u00A0000\u00A0000,00\u00A0₽", formatAmount(100000000))
        assertEquals("1500,50", formatPlain(150050))
        assertEquals(150050, parseAmount(formatAmount(150050)))
        assertEquals(5, parseAmount("0,05 ₽"))
    }

    @Test
    fun reportByPerson() {
        val venues = listOf(
            Venue("Бар", 0, SplitMode.items, items = listOf(
                Item("Сидр", 50000, setOf(1)), Item("Пицца", 90000, setOf(0, 1, 2)))),
            Venue("Кафе", 0, amount = 100, present = setOf(0, 1)))
        assertEquals(
            listOf(VenuePart("Бар", listOf("Сидр" to 50000, "Пицца (${formatAmount(90000)} на 3)" to 30000)),
                VenuePart("Кафе", listOf("Чек поровну (${formatAmount(100)} на 2)" to 50))),
            personReport(venues, 1))
        assertEquals(emptyList<VenuePart>(), personReport(venues, 9))
    }

    @Test
    fun meetingSurvivesJson() {
        val meeting = Meeting("1", "2026-12-14T10:00:00.000", "Пятница", mapOf(0 to "Аня"),
            listOf(Venue("Кафе", 0, SplitMode.items, items = listOf(Item("Сидр", 500, setOf(0))))), 1)
        assertEquals(meeting, Meeting.fromJson(JSONObject(meeting.toJson().toString())))
        assertEquals("14.12.2026", meeting.date)
    }

    @Test
    fun receipts() {
        val fromJson = parseReceipts(json(207500)).single()
        assertEquals("Бар «Пример»", fromJson.place)
        assertEquals(listOf(Item("Пальчики × 2", 114400), Item("Яблоко 0,5", 63100), Item("Морс", 30000)),
            fromJson.items)
        val fromHtml = parseReceipts(page).single()
        assertEquals("Бар «Пример»", fromHtml.place)
        assertEquals(listOf(Item("Пальчики × 2", 114400), Item("Яблоко 0,5", 63100)), fromHtml.items)
        assertEquals(10000, parseReceipts(json(217500)).single().items.last().price)
        assertEquals(7500, parseReceipts(json(200000)).single().excess)
        for (bad in listOf("привет", "{", "[]", "<html></html>", json(207500, 2))) {
            assertThrows(ReceiptError::class.java) { parseReceipts(bad) }
        }
    }

    @Test
    fun hugeTotalsDoNotOverflow() {
        val items = List(3) { Item("a", 1_000_000_000, emptySet()) }
        assertEquals(Int.MAX_VALUE, itemsTotal(items))
        assertTrue(items.sumOf { it.price.toLong() } > MAX_TOTAL)
    }

    @Test
    fun tipIsSharedProportionally() {
        val venue = Venue("Бар", 0, SplitMode.items,
            items = listOf(Item("a", 30000, setOf(0)), Item("b", 10000, setOf(1))), adjust = 4000)
        assertEquals(44000, venue.total)
        assertEquals(mapOf(0 to 33000, 1 to 11000), shares(venue))
    }

    @Test
    fun adjustedSharesAlwaysAddUpToTotal() {
        for (adjust in listOf(1, 7, 100, -1, -333)) {
            val venue = Venue("x", 0, amount = 1000, present = setOf(0, 1, 2), adjust = adjust)
            assertEquals(venue.total, shares(venue).values.sum())
        }
    }

    @Test
    fun discountAndTipAppearInReport() {
        val tip = Venue("Бар", 0, amount = 10000, present = setOf(0, 1), adjust = 1000)
        val discount = Venue("Кафе", 0, amount = 10000, present = setOf(0, 1), adjust = -2000)
        assertEquals(5500, personReport(listOf(tip), 1).single().total)
        assertEquals("Чаевые и разница по чеку", personReport(listOf(tip), 1).single().lines.last().first)
        assertEquals(4000, personReport(listOf(discount), 1).single().total)
        assertEquals("Скидка", personReport(listOf(discount), 1).single().lines.last().first)
    }

    @Test
    fun paidTransfersAndShareText() {
        val meeting = Meeting(
            id = "1", created = "2026-12-14T10:00:00.000",
            people = mapOf(0 to "Саша", 1 to "Паша"),
            venues = listOf(Venue("Бар", 0, amount = 100000, present = setOf(0, 1))),
        )
        val transfer = settleDirect(meeting.venues).single()
        val text = shareText(meeting, "Саша", "+7 900 000-00-00")
        assertTrue(text.contains("• Паша → Саша: ${formatAmount(50000)}"))
        assertTrue(text.contains("Реквизиты для перевода (Саша): +7 900 000-00-00"))
        val done = meeting.togglePaid(transfer)
        assertTrue(done.isPaid(transfer))
        val doneText = shareText(done, "Саша", "+7 900 000-00-00")
        assertTrue(doneText.contains("✓ Паша → Саша"))
        assertTrue(doneText.contains("Все переводы сделаны"))
        assertTrue(!doneText.contains("Реквизиты"))
        assertTrue(!done.togglePaid(transfer).isPaid(transfer))
    }

    @Test
    fun qrReceiptGivesSumAndDate() {
        val qr = parseQr("t=20261214T1830&s=1775.50&fn=9999&i=1&fp=2&n=1")
        assertEquals(177550, qr.amount)
        assertEquals("Чек от 14.12.2026", qr.place)
        assertEquals("Чек по QR-коду", parseQr("s=10").place)
        assertTrue(runCatching { parseQr("hello") }.exceptionOrNull() is ReceiptError)
    }
}
