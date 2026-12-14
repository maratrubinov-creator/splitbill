// Проверка новой версии в публичном репозитории выпусков.
package io.github.maratrubinovcreator.splitbill

import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL
import org.json.JSONObject

private const val LATEST = "https://api.github.com/repos/maratrubinov-creator/splitbill-releases/releases/latest"

data class Update(val build: Int, val url: String)

/** Ошибка с понятным для человека текстом. */
class UpdateError(message: String) : Exception(message)

/** null, если установлена последняя версия. Вызывать не из главного потока. */
fun checkUpdate(): Update? {
    val body = try {
        val connection = URL(LATEST).openConnection() as HttpURLConnection
        connection.connectTimeout = 10_000
        connection.readTimeout = 15_000
        connection.setRequestProperty("User-Agent", "splitbill")
        connection.setRequestProperty("Accept", "application/vnd.github+json")
        try {
            val code = connection.responseCode
            if (code == 403 || code == 429) throw UpdateError("GitHub временно ограничил запросы. Попробуйте позже.")
            if (code != 200) throw UpdateError("Сервер обновлений ответил $code")
            connection.inputStream.bufferedReader().readText()
        } finally {
            connection.disconnect()
        }
    } catch (e: IOException) {
        throw UpdateError("Нет связи. Проверьте интернет.")
    }
    val json = JSONObject(body)
    val build = json.getString("tag_name").removePrefix("build-").toInt()
    if (build <= BuildConfig.BUILD) return null
    val assets = json.getJSONArray("assets")
    for (i in 0 until assets.length()) {
        val asset = assets.getJSONObject(i)
        val url = asset.getString("browser_download_url")
        if (asset.getString("name") == "splitbill.apk" && url.startsWith("https://github.com/")) {
            return Update(build, url)
        }
    }
    throw UpdateError("В новой версии пока нет файла для этой системы")
}
