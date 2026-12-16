// Расчёты без интерфейса. Все суммы хранятся целым числом сотых долей,
// чтобы не было ошибок округления.
package io.github.maratrubinovcreator.splitbill

import kotlin.math.abs
import kotlin.math.roundToInt

enum class SplitMode { equal, items }

data class Item(val name: String, val price: Int, val eaters: Set<Int> = emptySet())

data class Venue(
    val name: String,
    val payer: Int,
    val mode: SplitMode = SplitMode.equal,
    val amount: Int = 0, // сумма чека при делении поровну
    val present: Set<Int> = emptySet(),
    val items: List<Item> = emptyList(),
) {
    val total: Int get() = if (mode == SplitMode.equal) amount else itemsTotal(items)
}

data class Transfer(val from: Int, val to: Int, val amount: Int)

/** Что досталось человеку в одном заведении: подписи с суммами и их итог. */
data class VenuePart(val venue: String, val lines: List<Pair<String, Int>>) {
    val total: Int get() = lines.sumOf { it.second }
}

/** Траты участника по заведениям; заведения без его долей пропускаются. */
fun personReport(venues: List<Venue>, id: Int): List<VenuePart> = venues.mapNotNull { venue ->
    fun label(name: String, price: Int, people: Int) =
        if (people > 1) "$name (${formatAmount(price)} на $people)" else name
    val lines = if (venue.mode == SplitMode.equal) {
        listOfNotNull(shares(venue)[id]?.let { label("Чек поровну", venue.total, venue.present.size) to it })
    } else {
        itemShares(venue).mapIndexedNotNull { i, part ->
            val item = venue.items[i]
            part[id]?.let { label(item.name, item.price, item.eaters.size) to it }
        }
    }
    if (lines.isEmpty()) null else VenuePart(venue.name, lines)
}

/** Делит сумму на людей. Остаток раздаётся по одной сотой, начиная с участника номер [start]. */
fun split(amount: Int, people: Set<Int>, start: Int = 0): Map<Int, Int> {
    if (people.isEmpty()) return emptyMap()
    val ids = people.sorted()
    val each = amount / ids.size
    val rest = amount % ids.size
    return ids.withIndex().associate { (i, id) ->
        id to each + if ((i - start).mod(ids.size) < rest) 1 else 0
    }
}

/** Доли по каждой позиции. Лишние сотые по очереди достаются разным людям. */
fun itemShares(venue: Venue): List<Map<Int, Int>> {
    var start = 0
    return venue.items.map { item ->
        val part = split(item.price, item.eaters, start)
        if (item.eaters.isNotEmpty()) start += item.price % item.eaters.size
        part
    }
}

/** Доли людей в чеке одного заведения. */
fun shares(venue: Venue): Map<Int, Int> {
    if (venue.mode == SplitMode.equal) return split(venue.amount, venue.present)
    val result = sortedMapOf<Int, Int>()
    for (part in itemShares(venue)) {
        for ((id, value) in part) result[id] = (result[id] ?: 0) + value
    }
    return result
}

/** Прямые долги: каждый должен тому, кто за него платил. Встречные долги пары вычитаются. */
fun settleDirect(venues: List<Venue>): List<Transfer> {
    // Ключ: пара (меньший id, больший id). Плюс: первый должен второму.
    val debts = mutableMapOf<Pair<Int, Int>, Int>()
    for (venue in venues) {
        for ((id, value) in shares(venue)) {
            val payer = venue.payer
            if (id == payer) continue
            val key = minOf(id, payer) to maxOf(id, payer)
            debts[key] = (debts[key] ?: 0) + if (id < payer) value else -value
        }
    }
    return debts.filterValues { it != 0 }.map { (pair, value) ->
        if (value > 0) Transfer(pair.first, pair.second, value)
        else Transfer(pair.second, pair.first, -value)
    }.sortedWith(compareBy({ it.from }, { it.to }))
}

/** "1500", "1500,5", "99.90" -> сотые доли. null, если это не число. */
fun parseAmount(text: String): Int? {
    val clean = text.replace(Regex("[\\s\\u00A0₽]"), "").replace(',', '.')
    if (!clean.matches(Regex("\\d*\\.?\\d+|\\d+\\."))) return null
    val value = clean.toDouble()
    if (value <= 0 || value > 1e7) return null
    return (value * 100).roundToInt().takeIf { it > 0 }
}

/** Предел суммы одного расчёта: 10 000 000 ₽ в копейках. Тогда все суммы гарантированно помещаются в Int. */
const val MAX_TOTAL = 1_000_000_000L

/** Сумма позиций без переполнения: слишком большое значение обрезается, а проверка при сохранении его отклонит. */
fun itemsTotal(items: List<Item>): Int = items.sumOf { it.price.toLong() }.coerceAtMost(Int.MAX_VALUE.toLong()).toInt()

fun capitalize(text: String): String = text.replaceFirstChar { it.uppercaseChar() }

/** Для показа: "1 144,50 ₽". Копейки видны всегда. */
fun formatAmount(cents: Int): String = formatPlain(cents, group = true) + "\u00A0₽"

/** Для полей ввода: "1144,50", без знака рубля и пробелов. */
fun formatPlain(cents: Int, group: Boolean = false): String {
    val sign = if (cents < 0) "-" else ""
    val value = abs(cents)
    var whole = (value / 100).toString()
    if (group) whole = whole.reversed().chunked(3).joinToString("\u00A0").reversed()
    return "$sign$whole,${(value % 100).toString().padStart(2, '0')}"
}
