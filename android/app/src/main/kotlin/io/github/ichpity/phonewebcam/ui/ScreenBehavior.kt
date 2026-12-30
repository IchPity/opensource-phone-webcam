package io.github.ichpity.phonewebcam.ui

import android.annotation.SuppressLint
import android.content.pm.ActivityInfo
import android.view.accessibility.AccessibilityManager
import androidx.activity.compose.LocalActivity
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.Stable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.input.pointer.PointerEventPass
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.keepScreenOn
import androidx.compose.ui.platform.LocalView
import io.github.ichpity.phonewebcam.engine.EngineState
import io.github.ichpity.phonewebcam.protocol.Position
import io.github.ichpity.phonewebcam.protocol.angle
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.collectLatest

/**
 * The app follows the phone in all four directions, even if the rotation is locked, see the manifest. When the phone
 * lies flat, Android does not know the direction either. Then the screen turns to the side that the user has chosen.
 */
@SuppressLint("SourceLockedOrientationActivity") // Only as long as gravity says nothing.
@Composable
fun ScreenDirection(position: Position, chosen: Position?) {
    val activity = LocalActivity.current ?: return
    val display = LocalView.current.display?.mode
    val direction = if (position.angle == null && chosen != null) {
        chosen.screenOrientation(naturallyWide = display != null && display.physicalWidth > display.physicalHeight)
    } else {
        ActivityInfo.SCREEN_ORIENTATION_FULL_SENSOR
    }
    LaunchedEffect(activity, direction) { activity.requestedOrientation = direction }
}

/** The direction in which the screen can be read when the phone lies like this. */
fun Position.screenOrientation(naturallyWide: Boolean): Int {
    val clockwise = listOf(
        ActivityInfo.SCREEN_ORIENTATION_PORTRAIT,
        ActivityInfo.SCREEN_ORIENTATION_REVERSE_LANDSCAPE,
        ActivityInfo.SCREEN_ORIENTATION_REVERSE_PORTRAIT,
        ActivityInfo.SCREEN_ORIENTATION_LANDSCAPE,
    )
    val quarterTurns = ((angle ?: 0.0) / 90).toInt()
    // Many tablets are wide when they are upright.
    return clockwise[(quarterTurns + if (naturallyWide) 3 else 0) % 4]
}

/** Keeps the screen on while that makes sense, and darkens it when nobody touches it. */
@Stable
class Rest {
    var dimmed by mutableStateOf(false)
        private set

    /** Nobody has touched the screen for so long that it may switch off, unless a PC gets the picture. */
    var unused by mutableStateOf(false)
        private set
    private val touches = MutableStateFlow(0)

    fun dim() {
        dimmed = true
    }

    fun wakeUp() {
        dimmed = false
    }

    fun onTouch() {
        touches.value++
    }

    suspend fun watch(mayDim: () -> Boolean) {
        touches.collectLatest {
            unused = false
            delay(DIM_AFTER_MILLIS)
            if (mayDim()) dimmed = true
            delay(UNUSED_AFTER_MILLIS - DIM_AFTER_MILLIS)
            unused = true
        }
    }
}

/** Notices every touch, and keeps the screen on as long as somebody uses the app or a PC gets the picture. */
fun Modifier.watchUse(rest: Rest, state: EngineState): Modifier {
    val watched = pointerInput(rest) {
        awaitPointerEventScope {
            while (true) {
                awaitPointerEvent(PointerEventPass.Initial)
                rest.onTouch()
            }
        }
    }
    val awake = state.on && (state.isLive || !rest.unused)
    return if (awake) watched.keepScreenOn() else watched
}

const val DIM_AFTER_MILLIS = 60_000L

/** Long enough to install the program on the PC: a new PC can only be paired while the app is on the screen. */
const val UNUSED_AFTER_MILLIS = 600_000L

@Composable
fun rememberRest(state: EngineState): Rest {
    val rest = remember { Rest() }
    val activity = checkNotNull(LocalActivity.current)
    val accessibility = activity.getSystemService(AccessibilityManager::class.java)
    LaunchedEffect(state.on, state.pairing) {
        if (state.on && state.pairing == null) {
            // With TalkBack nobody touches the app directly, so it would look unused all the time. The same goes for a
            // split screen, where somebody may be busy with the app next to this one.
            rest.watch(mayDim = { !accessibility.isTouchExplorationEnabled && !activity.isInMultiWindowMode })
        } else {
            rest.wakeUp()
        }
    }
    return rest
}
