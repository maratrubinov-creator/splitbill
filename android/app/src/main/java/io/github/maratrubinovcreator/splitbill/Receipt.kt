// Разбор электронного чека ФНС из файла JSON или HTML.
package io.github.maratrubinovcreator.splitbill

import kotlin.math.roundToLong
import org.json.JSONArray
import org.json.JSONObject
import org.json.JSONTokener

/** [excess] — на сколько сумма позиций больше итога чека; обычно 0. */
data class Receipt(val place: String, val items: List<Item>, val excess: Int)

class ReceiptError(message: String) : Exception(message)

private data class Line(val name: String, val quantity: Double, val sum: Long)

/** Все чеки продажи из файла. В JSON их может быть несколько. */
fun parseReceipts(text: String): List<Receipt> {
    val body = text.removePrefix("﻿").trim()
    val result = mutableListOf<Receipt>()
    try {
        if (body.startsWith("{") || body.startsWith("[")) walk(JSONTokener(body).nextValue(), result, 0)
        else if (body.startsWith("<")) fromHtml(body, result)
    } catch (e: ReceiptError) {
        throw e
    } catch (e: Exception) {
        throw ReceiptError("Файл чека повреждён")
    }
    if (result.isEmpty()) throw ReceiptError("В файле не нашлось чека. Нужен файл JSON или HTML")
    return result
}

private fun walk(node: Any?, result: MutableList<Receipt>, depth: Int) {
    if (depth > 30) return
    if (node is JSONArray) {
        for (i in 0 until node.length()) walk(node.opt(i), result, depth + 1)
        return
    }
    if (node !is JSONObject) return
    val items = node.opt("items") as? JSONArray
    val total = node.opt("totalSum") as? Number
    if (items == null || total == null) {
        for (key in node.keys()) walk(node.opt(key), result, depth + 1)
        return
    }
    // 1 означает продажу; возвраты не добавляем.
    if (node.optInt("operationType", 1) != 1) return
    val lines = (0 until items.length()).mapNotNull { n ->
        val item = items.optJSONObject(n) ?: return@mapNotNull null
        val sum = item.opt("sum") as? Number ?: return@mapNotNull null
        Line(item.optString("name"), item.optDouble("quantity", 1.0), sum.toDouble().roundToLong())
    }
    val place = node.optString("retailPlace").ifEmpty { node.optString("user") }
    add(result, place, lines, total.toDouble().roundToLong())
}

private fun decode(text: String): String =
    Regex("&(#x[0-9a-fA-F]+|#\\d+|[a-z]+);").replace(text) { match ->
        val code = match.groupValues[1]
        when {
            code.startsWith("#x") -> code.drop(2).toInt(16).toChar().toString()
            code.startsWith("#") -> code.drop(1).toInt().toChar().toString()
            else -> mapOf("amp" to "&", "lt" to "<", "gt" to ">", "quot" to "\"", "apos" to "'",
                "nbsp" to " ", "laquo" to "«", "raquo" to "»")[code] ?: match.value
        }
    }

private fun plain(html: String) =
    decode(html.replace(Regex("<[^>]*>"), "")).replace(' ', ' ').trim()

/** "1,144.00" -> 114400. */
private fun money(text: String): Long? =
    text.replace(Regex("[\\s,]"), "").toDoubleOrNull()?.let { (it * 100).roundToLong() }

private fun fromHtml(source: String, result: MutableList<Receipt>) {
    val options = setOf(RegexOption.IGNORE_CASE, RegexOption.DOT_MATCHES_ALL)
    val body = source.replace(Regex("<(script|style)\\b.*?</\\1>", options), "")
    val caption = Regex("<caption\\b.*?</caption>", options).find(body)?.value ?: ""
    if ("Возврат" in caption) return

    val cell = Regex("<td\\b[^>]*>(.*?)</td>", options)
    val lines = mutableListOf<Line>()
    var total: Long? = null
    var place = ""
    var owner = ""
    for (row in body.split(Regex("<tr\\b", RegexOption.IGNORE_CASE)).drop(1)) {
        val cells = cell.findAll(row).map { plain(it.groupValues[1]) }.toList()
        val first = cells.firstOrNull() ?: continue
        if (cells.size == 5 && first.toIntOrNull() != null) {
            money(cells[4])?.let { lines.add(Line(cells[1], cells[3].toDoubleOrNull() ?: 1.0, it)) }
        } else if (first.startsWith("ИТОГО")) {
            total = money(cells.last())
        } else if (first.startsWith("Место расчета:")) {
            place = first.removePrefix("Место расчета:")
        } else if (first.startsWith("Пользователь:")) {
            owner = first.removePrefix("Пользователь:")
        }
    }
    add(result, place.ifBlank { owner }, lines, total ?: lines.sumOf { it.sum })
}

private fun add(result: MutableList<Receipt>, place: String, lines: List<Line>, total: Long) {
    val limit = 1_000_000_000L
    val items = mutableListOf<Item>()
    var sum = 0L
    for (line in lines) {
        if (line.sum <= 0) continue
        sum += line.sum
        if (line.sum > limit || sum > limit) throw ReceiptError("Слишком большие суммы в чеке")
        var name = capitalize(line.name.trim()).ifEmpty { "Позиция" }
        val q = line.quantity
        if (q > 1 && q == Math.rint(q)) name = "$name × ${q.toLong()}"
        items.add(Item(name, line.sum.toInt()))
    }
    if (items.isEmpty()) return
    if (total > sum && total <= limit) items.add(Item("Разница до итога чека", (total - sum).toInt()))
    val title = capitalize(place.trim()).ifEmpty { "Чек" }
    result.add(Receipt(title, items, if (sum > total) (sum - total).toInt() else 0))
}

/** Что есть в QR-коде кассового чека: дата и итоговая сумма (позиций там нет). */
data class QrReceipt(val place: String, val amount: Int)

/** Разбирает строку QR-кода чека вида «t=20261214T1830&s=1775.00&fn=…&i=…&fp=…&n=1». */
fun parseQr(text: String): QrReceipt {
    val fields = text.trim().split('&').mapNotNull {
        val at = it.indexOf('=')
        if (at <= 0) null else it.substring(0, at).trim().lowercase() to it.substring(at + 1).trim()
    }.toMap()
    val amount = fields["s"]?.let { parseAmount(it) }
        ?: throw ReceiptError("В QR-коде нет суммы чека: это не QR кассового чека")
    if (amount > MAX_TOTAL) throw ReceiptError("Сумма чека слишком большая")
    val date = fields["t"]?.let { Regex("^(\\d{4})-?(\\d{2})-?(\\d{2})").find(it) }
        ?.let { "${it.groupValues[3]}.${it.groupValues[2]}.${it.groupValues[1]}" }
    return QrReceipt(if (date == null) "Чек по QR-коду" else "Чек от $date", amount)
}
