// Всё, что сохраняется на устройстве: история и тема.
package io.github.maratrubinovcreator.splitbill

import android.content.Context
import android.content.SharedPreferences
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import org.json.JSONArray

enum class ThemeMode { system, light, dark }

class Store(private val prefs: SharedPreferences) {
    var history by mutableStateOf(emptyList<Meeting>())
        private set
    var current by mutableStateOf(Meeting.create())
        private set
    var theme by mutableStateOf(ThemeMode.system)
        private set

    /** Копия истории, часть которой не удалось прочитать. */
    val backup: String? get() = prefs.getString("history_broken", null)

    init {
        theme = ThemeMode.entries.firstOrNull { it.name == prefs.getString("theme", null) } ?: ThemeMode.system
        prefs.getString("history", null)?.let(::load)
        val id = prefs.getString("current", null)
        history.firstOrNull { it.id == id }?.let { current = it }
    }

    private fun load(raw: String) {
        var broken = false
        val read = mutableListOf<Meeting>()
        try {
            val list = JSONArray(raw)
            for (i in 0 until list.length()) {
                try {
                    read.add(Meeting.fromJson(list.getJSONObject(i)))
                } catch (e: Exception) {
                    broken = true // остальные расчёты всё равно читаем
                }
            }
        } catch (e: Exception) {
            broken = true
        }
        history = read
        if (broken && backup == null) prefs.edit().putString("history_broken", raw).apply()
    }

    /** Вызывается после любого изменения расчёта. */
    fun changed(meeting: Meeting) {
        if (meeting.id == current.id) current = meeting
        history = (history.filter { it.id != meeting.id } + listOfNotNull(meeting.takeUnless { it.isEmpty }))
            .sortedByDescending { it.created }
        save()
    }

    fun update(change: (Meeting) -> Meeting) = changed(change(current))

    /** Возвращает удалённое заведение, если его участники ещё на месте. */
    fun restoreVenue(meetingId: String, index: Int, venue: Venue) {
        val meeting = if (current.id == meetingId) current else history.firstOrNull { it.id == meetingId } ?: return
        val used = buildSet {
            add(venue.payer)
            if (venue.mode == SplitMode.equal) addAll(venue.present)
            else venue.items.forEach { addAll(it.eaters) }
        }
        if (!meeting.people.keys.containsAll(used)) return
        val venues = meeting.venues.toMutableList()
        venues.add(index.coerceIn(0, venues.size), venue)
        changed(meeting.copy(venues = venues))
    }

    fun open(meeting: Meeting) {
        current = meeting
        save()
    }

    fun startNew() = open(Meeting.create())

    fun delete(meeting: Meeting) {
        history = history.filter { it.id != meeting.id }
        if (meeting.id == current.id) current = Meeting.create()
        save()
    }

    fun chooseTheme(mode: ThemeMode) {
        theme = mode
        prefs.edit().putString("theme", mode.name).apply()
    }

    private fun save() {
        prefs.edit()
            .putString("history", JSONArray(history.map { it.toJson() }).toString())
            .putString("current", current.id)
            .apply()
    }

    companion object {
        fun open(context: Context): Store {
            val prefs = context.getSharedPreferences("splitbill", Context.MODE_PRIVATE)
            migrate(context, prefs)
            return Store(prefs)
        }

        /** Переносит данные прежней версии приложения. */
        private fun migrate(context: Context, prefs: SharedPreferences) {
            if (prefs.contains("history")) return
            val old = context.getSharedPreferences("FlutterSharedPreferences", Context.MODE_PRIVATE)
            val edit = prefs.edit()
            for (key in listOf("history", "current", "theme", "history_broken")) {
                (old.all["flutter.$key"] as? String)?.let { edit.putString(key, it) }
            }
            edit.apply()
        }
    }
}
