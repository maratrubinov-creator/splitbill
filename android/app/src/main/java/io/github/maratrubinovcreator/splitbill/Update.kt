// Проверка новой версии в публичном репозитории выпусков.
package io.github.maratrubinovcreator.splitbill

import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build
import android.provider.Settings
import android.net.Uri
import androidx.core.content.FileProvider
import java.io.File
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

private const val MAX_APK = 100L * 1000 * 1000

/** Скачивает APK в кэш приложения. [progress] — проценты, вызывается из фонового потока. */
fun downloadUpdate(context: Context, update: Update, progress: (Int) -> Unit): File {
    val dir = File(context.cacheDir, "updates").apply { mkdirs() }
    dir.listFiles()?.forEach { it.delete() }
    val file = File(dir, "splitbill.apk")
    try {
        val connection = URL(update.url).openConnection() as HttpURLConnection
        connection.connectTimeout = 15_000
        connection.readTimeout = 30_000
        connection.setRequestProperty("User-Agent", "splitbill")
        try {
            if (connection.responseCode != 200) throw UpdateError("Сервер ответил ${connection.responseCode}")
            // Переадресация GitHub не должна уводить на чужой сайт.
            if (connection.url.protocol != "https") throw UpdateError("Небезопасная ссылка на файл")
            val total = connection.contentLengthLong
            var done = 0L
            connection.inputStream.use { input ->
                file.outputStream().use { output ->
                    val buffer = ByteArray(16 * 1024)
                    while (true) {
                        val count = input.read(buffer)
                        if (count < 0) break
                        done += count
                        if (done > MAX_APK) throw UpdateError("Файл обновления слишком большой")
                        output.write(buffer, 0, count)
                        if (total > 0) progress((done * 100 / total).toInt())
                    }
                }
            }
        } finally {
            connection.disconnect()
        }
    } catch (e: IOException) {
        file.delete()
        throw UpdateError("Не удалось скачать обновление. Проверьте интернет.")
    }
    // Это должно быть именно наше приложение и более новая сборка.
    val info = context.packageManager.getPackageArchiveInfo(file.path, 0)
    val code = info?.let { if (Build.VERSION.SDK_INT >= 28) it.longVersionCode else @Suppress("DEPRECATION") it.versionCode.toLong() }
    if (info == null || info.packageName != context.packageName || code == null || code <= BuildConfig.BUILD) {
        file.delete()
        throw UpdateError("Скачанный файл не подходит для установки")
    }
    return file
}

/** true — открыт системный экран установки. false — нужно сначала разрешить установку из этого приложения. */
fun installUpdate(context: Context, file: File): Boolean {
    if (!context.packageManager.canRequestPackageInstalls()) {
        context.startActivity(
            Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, Uri.parse("package:${context.packageName}"))
                .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK),
        )
        return false
    }
    val uri = FileProvider.getUriForFile(context, "${context.packageName}.updates", file)
    context.startActivity(
        Intent(Intent.ACTION_VIEW)
            .setDataAndType(uri, "application/vnd.android.package-archive")
            .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK),
    )
    return true
}
