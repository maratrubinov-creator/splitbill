// Расчёт и его запись в JSON. Формат совпадает с прежними версиями.
package io.github.maratrubinovcreator.splitbill

import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import org.json.JSONArray
import org.json.JSONObject

data class Meeting(
    val id: String,
    val created: String,
    val title: String = "",
    val people: Map<Int, String> = emptyMap(),
    val venues: List<Venue> = emptyList(),
    val nextId: Int = 0,
) {
    val isEmpty: Boolean get() = people.isEmpty() && venues.isEmpty()
    val date: String get() = created.take(10).split('-').reversed().joinToString(".")
    val name: String get() = title.ifEmpty { "Расчёт от $date" }
    val total: Int get() = venues.sumOf { it.total.toLong() }.coerceAtMost(Int.MAX_VALUE.toLong()).toInt()

    fun toJson(): JSONObject = JSONObject()
        .put("id", id)
        .put("created", created)
        .put("title", title)
        .put("nextId", nextId)
        .put("people", JSONObject().also { o -> people.forEach { (k, v) -> o.put("$k", v) } })
        .put("venues", JSONArray(venues.map { v ->
            JSONObject()
                .put("name", v.name)
                .put("payer", v.payer)
                .put("mode", v.mode.name)
                .put("amount", v.amount)
                .put("present", JSONArray(v.present.toList()))
                .put("items", JSONArray(v.items.map { i ->
                    JSONObject()
                        .put("name", i.name)
                        .put("price", i.price)
                        .put("eaters", JSONArray(i.eaters.toList()))
                }))
        }))

    companion object {
        fun create(): Meeting {
            val now = Date()
            val created = SimpleDateFormat("yyyy-MM-dd'T'HH:mm:ss.SSS", Locale.ROOT).format(now)
            return Meeting(id = "${now.time}${System.nanoTime() % 1000}", created = created)
        }

        /** Бросает исключение, если запись повреждена. */
        fun fromJson(json: JSONObject): Meeting {
            val people = json.getJSONObject("people")
            return Meeting(
                id = json.getString("id"),
                created = json.getString("created"),
                title = json.getString("title"),
                nextId = json.getInt("nextId"),
                people = people.keys().asSequence().map { it.toInt() to people.getString(it) }
                    .sortedBy { it.first }.toMap(),
                venues = json.getJSONArray("venues").objects().map { v ->
                    Venue(
                        name = v.getString("name"),
                        payer = v.getInt("payer"),
                        mode = SplitMode.valueOf(v.getString("mode")),
                        amount = v.getInt("amount"),
                        present = v.getJSONArray("present").ints(),
                        items = v.getJSONArray("items").objects().map { i ->
                            Item(i.getString("name"), i.getInt("price"), i.getJSONArray("eaters").ints())
                        },
                    )
                },
            )
        }
    }
}

private fun JSONArray.objects() = (0 until length()).map { getJSONObject(it) }

private fun JSONArray.ints() = (0 until length()).map { getInt(it) }.toSet()
