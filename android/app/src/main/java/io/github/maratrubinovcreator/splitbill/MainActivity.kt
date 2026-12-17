// Единственный экран приложения: разделы, темы и переходы.
package io.github.maratrubinovcreator.splitbill

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.padding
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Settings
import androidx.compose.material3.Badge
import androidx.compose.material3.BadgedBox
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.NavigationBar
import androidx.compose.material3.NavigationBarItem
import androidx.compose.material3.Scaffold
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Text
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.dynamicDarkColorScheme
import androidx.compose.material3.dynamicLightColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.SideEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.core.view.WindowCompat
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        // Запоминаем причину сбоя, чтобы её можно было посмотреть в настройках и прислать разработчику.
        val previous = Thread.getDefaultUncaughtExceptionHandler()
        Thread.setDefaultUncaughtExceptionHandler { thread, error ->
            runCatching {
                getSharedPreferences("splitbill", MODE_PRIVATE).edit()
                    .putString("last_crash", android.util.Log.getStackTraceString(error).take(6000)).commit()
            }
            previous?.uncaughtException(thread, error)
        }
        val store = Store.open(this)
        setContent { App(store) }
    }
}

/** Заведение, открытое на редактирование. [index] == null, если его ещё нет в расчёте. */
data class Draft(val index: Int?, val venue: Venue, val imported: Boolean = false, val excess: Int = 0)

@Composable
fun AppTheme(mode: ThemeMode, content: @Composable () -> Unit) {
    val dark = when (mode) {
        ThemeMode.system -> isSystemInDarkTheme()
        ThemeMode.light -> false
        ThemeMode.dark -> true
    }
    val context = LocalContext.current
    // Цвета берутся из обоев; на Android старше 12 — запасные бирюзовые.
    val colors = if (android.os.Build.VERSION.SDK_INT >= 31) {
        if (dark) dynamicDarkColorScheme(context) else dynamicLightColorScheme(context)
    } else if (dark) {
        darkColorScheme(primary = Color(0xFF82D5C8), onPrimary = Color(0xFF003731),
            secondaryContainer = Color(0xFF334B47))
    } else {
        lightColorScheme(primary = Color(0xFF006A60), secondaryContainer = Color(0xFFCCE8E3))
    }
    SideEffect {
        (context as? ComponentActivity)?.window?.let { window ->
            WindowCompat.getInsetsController(window, window.decorView).apply {
                isAppearanceLightStatusBars = !dark
                isAppearanceLightNavigationBars = !dark
            }
        }
    }
    MaterialTheme(colorScheme = colors, content = content)
}

@Composable
fun App(store: Store) {
    var tab by remember { mutableIntStateOf(0) }
    var draft by remember { mutableStateOf<Draft?>(null) }
    var queue by remember { mutableStateOf(emptyList<Draft>()) }
    var update by remember { mutableStateOf<Update?>(null) }
    val snackbar = remember { SnackbarHostState() }
    val scope = rememberCoroutineScope()
    val say: (String) -> Unit = { text ->
        scope.launch {
            snackbar.currentSnackbarData?.dismiss()
            snackbar.showSnackbar(text)
        }
    }

    LaunchedEffect(Unit) {
        if (BuildConfig.BUILD > 0) {
            update = withContext(Dispatchers.IO) { runCatching { checkUpdate() }.getOrNull() }
        }
    }

    AppTheme(store.theme) {
        val open = draft
        if (open != null) {
            val others = store.current.venues.filterIndexed { i, _ -> i != open.index }.sumOf { it.total.toLong() }
            VenueScreen(store.current.people, open, others) { saved ->
                if (saved != null) {
                    store.update { meeting ->
                        val venues = meeting.venues.toMutableList()
                        if (open.index == null) venues.add(saved) else venues[open.index] = saved
                        meeting.copy(venues = venues)
                    }
                }
                // Если в файле было несколько чеков, открываем следующий.
                draft = queue.firstOrNull()
                queue = queue.drop(1)
            }
        } else {
            Scaffold(
                containerColor = MaterialTheme.colorScheme.surfaceContainer,
                contentWindowInsets = WindowInsets(0, 0, 0, 0),
                snackbarHost = { SnackbarHost(snackbar) },
                bottomBar = {
                    NavigationBar(containerColor = MaterialTheme.colorScheme.surface) {
                        NavigationBarItem(tab == 0, { tab = 0 },
                            { Icon(painterResource(R.drawable.ic_calculate), null) }, label = { Text("Расчёт") })
                        NavigationBarItem(tab == 1, { tab = 1 },
                            { Icon(painterResource(R.drawable.ic_history), null) }, label = { Text("История") })
                        NavigationBarItem(tab == 2, { tab = 2 }, {
                            BadgedBox(badge = { if (update != null) Badge() }) {
                                Icon(Icons.Filled.Settings, null)
                            }
                        }, label = { Text("Настройки") })
                    }
                },
            ) { padding ->
                val modifier = Modifier.padding(padding)
                when (tab) {
                    0 -> CalcScreen(store, modifier, snackbar, say) { drafts ->
                        draft = drafts.firstOrNull()
                        queue = drafts.drop(1)
                    }
                    1 -> HistoryScreen(store, modifier) { tab = 0 }
                    else -> SettingsScreen(store, modifier, update, { update = it }, say)
                }
            }
        }
    }
}
