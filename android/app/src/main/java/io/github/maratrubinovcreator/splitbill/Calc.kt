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
    /** Разница между чеком и суммой позиций: чаевые или округление (плюс), скидка (минус). */
    val adjust: Int = 0,
) {
    /** Сумма по позициям или введённая сумма чека, без чаевых и скидок. */
    val base: Int get() = if (mode == SplitMode.equal) amount else itemsTotal(items)

    /** Сколько заплатил тот, кто платил по чеку. */
    val total: Int get() = (base + adjust).coerceAtLeast(0)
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
    val own = baseShares(venue)
    val lines = (if (venue.mode == SplitMode.equal) {
        listOfNotNull(own[id]?.let { label("Чек поровну", venue.base, venue.present.size) to it })
    } else {
        itemShares(venue).mapIndexedNotNull { i, part ->
            val item = venue.items[i]
            part[id]?.let { label(item.name, item.price, item.eaters.size) to it }
        }
    }).toMutableList()
    val extra = (shares(venue)[id] ?: 0) - (own[id] ?: 0)
    if (lines.isNotEmpty() && extra != 0) {
        lines.add((if (extra > 0) "Чаевые и разница по чеку" else "Скидка") to extra)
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

/** Доли людей по ценам позиций, без чаевых и скидок. */
fun baseShares(venue: Venue): Map<Int, Int> {
    if (venue.mode == SplitMode.equal) return split(venue.amount, venue.present)
    val result = sortedMapOf<Int, Int>()
    for (part in itemShares(venue)) {
        for ((id, value) in part) result[id] = (result[id] ?: 0) + value
    }
    return result
}

/** Доли людей в чеке одного заведения. Чаевые и скидка делятся пропорционально долям. */
fun shares(venue: Venue): Map<Int, Int> {
    val base = baseShares(venue)
    return if (venue.adjust == 0) base else scaleShares(base, venue.total)
}

/** Растягивает доли так, чтобы их сумма стала [target]. Остаток достаётся тем, у кого дробный хвост больше. */
fun scaleShares(base: Map<Int, Int>, target: Int): Map<Int, Int> {
    val sum = base.values.sumOf { it.toLong() }
    if (sum == 0L) return base
    val result = base.mapValues { (_, v) -> (v.toLong() * target / sum).toInt() }.toSortedMap()
    var rest = target - result.values.sum()
    val order = base.keys.sortedWith(
        compareByDescending<Int> { (base.getValue(it).toLong() * target) % sum }.thenBy { it })
    var i = 0
    while (rest > 0 && order.isNotEmpty()) {
        val id = order[i % order.size]
        result[id] = result.getValue(id) + 1
        rest--
        i++
    }
    return result
}

/** Текст итога для отправки в мессенджер. */
fun shareText(meeting: Meeting, myName: String, requisites: String): String {
    val people = meeting.people
    val transfers = settleDirect(meeting.venues)
    val left = transfers.filter { !meeting.isPaid(it) }
    val text = StringBuilder(meeting.name).append('\n')
    if (transfers.isEmpty()) text.append("Переводы не нужны\n")
    for (t in transfers) {
        val done = meeting.isPaid(t)
        text.append(if (done) "✓ " else "• ")
            .append(people[t.from]).append(" → ").append(people[t.to])
            .append(": ").append(formatAmount(t.amount))
            .append(if (done) " (переведено)" else "").append('\n')
    }
    if (transfers.isNotEmpty()) {
        text.append(if (left.isEmpty()) "Все переводы сделаны" else "Осталось перевести: ${formatAmount(left.sumOf { it.amount })}")
    }
    val me = myName.trim()
    val req = requisites.trim()
    if (req.isNotEmpty() && left.any { me.isEmpty() || people[it.to].equals(me, ignoreCase = true) }) {
        text.append("\nРеквизиты для перевода").append(if (me.isNotEmpty()) " ($me)" else "").append(": ").append(req)
    }
    return text.toString().trim()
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
