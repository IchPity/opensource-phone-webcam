package io.github.ichpity.phonewebcam.ui

import android.view.WindowManager
import androidx.activity.compose.BackHandler
import androidx.activity.compose.LocalActivity
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.material3.Icon
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.BiasAlignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import io.github.ichpity.phonewebcam.R
import kotlinx.coroutines.delay

/**
 * Black, so that the display stays cool and uses little power during a long call. Only the state is left, dimmed, and
 * it moves now and then, so that nothing burns in. One tap anywhere brings everything back.
 */
@Composable
fun DimScreen(status: Status, microphoneOn: Boolean, onWakeUp: () -> Unit) {
    DarkWindow()
    BackHandler(onBack = onWakeUp)
    var place by remember { mutableIntStateOf(0) }
    LaunchedEffect(Unit) {
        while (true) {
            delay(MOVE_MILLIS)
            place++
        }
    }
    val wakeUp = stringResource(R.string.dimmed_hint)
    Box(
        Modifier
            .fillMaxSize()
            .background(Color.Black)
            .clickable(interactionSource = null, indication = null, onClickLabel = wakeUp, onClick = onWakeUp)
            .safeDrawingPadding()
            .padding(24.dp),
        contentAlignment = PLACES[place % PLACES.size],
    ) {
        val color = when (status.tone) {
            Tone.LIVE -> Color(0xFF3F8A55)
            Tone.READY -> Color(0xFF4B868E)
            Tone.WARNING -> Color(0xFFA47C3C)
            Tone.ERROR -> Color(0xFFB0655F)
        }
        CompositionLocalProvider(LocalContentColor provides color) {
            Row(
                Modifier.widthIn(max = 360.dp).semantics(mergeDescendants = true) {},
                Arrangement.spacedBy(14.dp),
            ) {
                Column(Modifier.padding(top = 4.dp), Arrangement.spacedBy(8.dp)) {
                    PlainIcon(status.icon, Modifier.size(28.dp))
                    if (microphoneOn) {
                        Icon(
                            painterResource(R.drawable.ic_microphone),
                            stringResource(R.string.microphone_is_on),
                            Modifier.size(28.dp),
                        )
                    }
                }
                Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                    Text(status.title.get(), style = MaterialTheme.typography.headlineMedium)
                    Text(status.text.get())
                    Text(wakeUp, Modifier.padding(top = 8.dp), color = Color(0xFF7A7A7A))
                }
            }
        }
    }
}

private const val MOVE_MILLIS = 60_000L

/** The words visit every part of the screen, in an order in which they never stay in the same area. */
private val PLACES = listOf(
    BiasAlignment(0f, -0.3f),
    BiasAlignment(-1f, 0.9f),
    BiasAlignment(1f, -0.9f),
    BiasAlignment(-0.4f, 0.4f),
    BiasAlignment(1f, 0.8f),
    BiasAlignment(-1f, -0.7f),
    BiasAlignment(0.5f, 0.1f),
)

/**
 * The lowest brightness and no status bar, as long as this is on the screen. The navigation bar stays: without it,
 * Android covers the screen with an explanation, and leaving the app takes two swipes. On a split screen both belong to
 * the other app as well, so nothing changes there.
 */
@Composable
private fun DarkWindow() {
    val activity = checkNotNull(LocalActivity.current)
    val window = activity.window
    val isAlone = key(LocalConfiguration.current) { !activity.isInMultiWindowMode }
    DisposableEffect(window, isAlone) {
        if (!isAlone) return@DisposableEffect onDispose {}
        val bars = WindowCompat.getInsetsController(window, window.decorView)
        bars.systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
        bars.hide(WindowInsetsCompat.Type.statusBars())
        window.setBrightness(LOWEST_BRIGHTNESS)
        onDispose {
            window.setBrightness(WindowManager.LayoutParams.BRIGHTNESS_OVERRIDE_NONE)
            bars.show(WindowInsetsCompat.Type.statusBars())
        }
    }
}

/** Not 0, because some phones switch the display off completely then. */
private const val LOWEST_BRIGHTNESS = 0.01f

private fun android.view.Window.setBrightness(brightness: Float) {
    attributes = attributes.apply { screenBrightness = brightness }
}
