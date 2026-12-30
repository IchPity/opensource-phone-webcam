package io.github.ichpity.phonewebcam.ui

import android.content.Intent
import android.provider.Settings
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.core.MutableTransitionState
import androidx.compose.animation.slideInVertically
import androidx.compose.animation.slideOutVertically
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.MaterialTheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.State
import androidx.compose.runtime.derivedStateOf
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.lifecycle.compose.LifecycleStartEffect
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import io.github.ichpity.phonewebcam.engine.EngineState
import io.github.ichpity.phonewebcam.engine.WebcamEngine
import io.github.ichpity.phonewebcam.protocol.MicrophoneState
import io.github.ichpity.phonewebcam.protocol.Orientation
import io.github.ichpity.phonewebcam.protocol.SettingsChange
import io.github.ichpity.phonewebcam.protocol.StreamSettings
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.runningFold

private enum class Screen { MAIN, SCAN, USB_STEPS, ABOUT, CHOOSE_SIDE }

/** The whole app. Decides what is on the screen; the screens themselves only show the state and report taps. */
@Composable
fun PhoneWebcamApp(engine: WebcamEngine, memory: Memory) {
    val newest = engine.state.collectAsStateWithLifecycle()
    // Without the numbers that change many times per second, so that not everything is drawn anew each time.
    val state by remember(newest) { derivedStateOf { newest.value.copy(angle = null, measuredFps = 0.0, bitrate = 0) } }
    val angle = { newest.value.angle }
    val crooked by engine.crooked()
    val context = LocalContext.current
    val permissions = rememberPermissions()
    var screen by rememberSaveable { mutableStateOf(Screen.MAIN) }
    var askingForNetwork by rememberSaveable { mutableStateOf(false) }
    val rest = rememberRest(state)

    fun switchOn() = permissions.ask(Permission.CAMERA) { allowed -> if (allowed) engine.switchOn() }

    fun allowWifi(allowed: Boolean) {
        if (allowed && Permission.LOCAL_NETWORK !in permissions) askingForNetwork = true
        else engine.setWifiAllowed(allowed)
    }

    fun allowMicrophone(allowed: Boolean) {
        if (allowed) permissions.ask(Permission.MICROPHONE) { if (it) engine.setMicrophoneAllowed(true) }
        else engine.setMicrophoneAllowed(false)
    }

    fun help(help: Help) {
        when (help) {
            Help.ALLOW_CAMERA -> switchOn()
            Help.ALLOW_NETWORK -> allowWifi(true)
            Help.ALLOW_NOTIFICATIONS -> permissions.ask(Permission.NOTIFICATIONS)
            Help.RESTART -> {
                engine.switchOff()
                engine.switchOn()
            }
            Help.LOWER_QUALITY -> engine.change(SettingsChange(width = 1280, height = 720, fps = 30))
            Help.CANCEL_QR_CODE -> engine.cancelQrCode()
            Help.PRIVACY_SETTINGS -> context.openSettings(Intent(Settings.ACTION_PRIVACY_SETTINGS))
            Help.CHOOSE_SIDE -> screen = Screen.CHOOSE_SIDE
            Help.AUTOMATIC_POSITION -> engine.change(SettingsChange(orientation = Orientation.AUTO))
            Help.LEVEL_POSITION -> engine.change(SettingsChange(orientation = Orientation.LEVEL))
            Help.DIM_SCREEN -> rest.dim()
        }
    }

    LifecycleStartEffect(engine) {
        engine.setAppVisible(true)
        onStopOrDispose { engine.setAppVisible(false) }
    }
    ScreenDirection(state.position, state.settings.orientation.position)
    LaunchedEffect(state.on, state.pc) {
        if (screen == Screen.SCAN && (!state.on || state.pc != null)) screen = Screen.MAIN
    }

    CompositionLocalProvider(LocalContentColor provides MaterialTheme.colorScheme.onBackground) {
        Box(
            Modifier
                .fillMaxSize()
                .background(MaterialTheme.colorScheme.background)
                .watchUse(rest, state),
        ) {
            when {
                !memory.welcomed -> WelcomeScreen(state, angle) {
                    permissions.ask(Permission.CAMERA, explain = false) {
                        permissions.ask(Permission.NOTIFICATIONS, explain = false) { memory.welcomed = true }
                    }
                }
                rest.dimmed ->
                    DimScreen(statusOf(state), state.microphone == MicrophoneState.ON, rest::wakeUp)
                screen == Screen.SCAN ->
                    ScanScreen(!state.cameraActive, engine::acceptQrCode) { screen = Screen.MAIN }
                screen == Screen.USB_STEPS -> UsbSteps { screen = Screen.MAIN }
                screen == Screen.ABOUT -> AboutScreen { screen = Screen.MAIN }
                screen == Screen.CHOOSE_SIDE -> SideChooser(
                    onChoose = { position ->
                        engine.change(SettingsChange(orientation = position.fixed))
                        screen = Screen.MAIN
                    },
                    onClose = { screen = Screen.MAIN },
                )
                else -> Shutter(state.on, {
                    OffScreen(state, angle, ::switchOn, ::help) { screen = Screen.ABOUT }
                }) {
                    OnScreen(
                        engine,
                        state,
                        angle,
                        lasting(
                            hintOf(state, Permission.NOTIFICATIONS in permissions || memory.withoutNotifications, crooked),
                        ),
                        microphone = {
                            // The user may have taken the permission away in the settings.
                            val allowed = state.microphoneAllowed && Permission.MICROPHONE in permissions
                            MicrophoneRow(state, allowed, engine::microphoneLevel, ::allowMicrophone)
                        },
                        ::help,
                        onDismissHint = { memory.withoutNotifications = true },
                        rest::dim,
                        ::allowWifi,
                        onScan = { screen = Screen.SCAN },
                        onUsbSteps = { screen = Screen.USB_STEPS },
                    )
                }
            }
        }
    }

    if (askingForNetwork) {
        NetworkReason(
            onContinue = {
                askingForNetwork = false
                permissions.ask(Permission.LOCAL_NETWORK) { allowed -> if (allowed) engine.setWifiAllowed(true) }
            },
            onCancel = { askingForNetwork = false },
        )
    }
    state.pairing?.let { PairingDialog(it, engine::answerPairing) }
}

/** A hint appears when there has been a reason for a moment. Picking up the phone and putting it down is not one. */
@Composable
private fun lasting(hint: Hint?): Hint? {
    var lasted by remember { mutableStateOf<Hint?>(null) }
    LaunchedEffect(hint) {
        delay(HINT_DELAY_MILLIS)
        lasted = hint
    }
    return hint.takeIf { it == lasted }
}

const val HINT_DELAY_MILLIS = 1000L

/** The screen for "off" slides away upwards and back down, like the shutter in front of a webcam. */
@Composable
private fun Shutter(open: Boolean, shutter: @Composable () -> Unit, content: @Composable () -> Unit) {
    val closed = remember { MutableTransitionState(!open) }
    closed.targetState = !open
    if (open || !closed.isIdle) content()
    AnimatedVisibility(closed, enter = slideInVertically { -it }, exit = slideOutVertically { -it }) { shutter() }
}

@Composable
private fun OnScreen(
    engine: WebcamEngine,
    state: EngineState,
    angle: () -> Double?,
    hint: Hint?,
    microphone: @Composable () -> Unit,
    onHelp: (Help) -> Unit,
    onDismissHint: () -> Unit,
    onDim: () -> Unit,
    onAllowWifi: (Boolean) -> Unit,
    onScan: () -> Unit,
    onUsbSteps: () -> Unit,
) {
    var chosen by rememberSaveable { mutableStateOf<Page?>(null) }
    // Until somebody chooses a page, it is the one that is useful at the moment.
    val page = chosen ?: if (state.pc == null) Page.PC else Page.POSITION
    MainScreen(
        statusOf(state),
        hint,
        page,
        onPage = { chosen = it },
        onHelp,
        onDismissHint,
        onDim,
        engine::switchOff,
        picture = {
            Picture(
                engine::attachPreview,
                engine::detachPreview,
                state.settings.tilt,
                onZoom = { factor -> engine.changeFrom { SettingsChange(zoom = zoom * factor) } },
                onTurn = { degrees: Float ->
                    engine.changeFrom { SettingsChange(tilt = tilt + seenTilt(degrees.toDouble())) }
                }.takeIf { page == Page.POSITION },
            )
        },
        microphone,
    ) {
        when (page) {
            Page.POSITION -> PositionPage(state, angle, engine::change)
            Page.CAMERA -> CameraPage(state, engine::change)
            Page.PC -> PcPage(
                state,
                onAllowWifi,
                onScan,
                onUsbSteps,
                engine::disconnectPc,
                onForget = { engine.forgetPc(it.id) },
            )
        }
    }
}

/** For gestures: they can be faster than the screen, so they start from the newest settings, not from the drawn ones. */
private inline fun WebcamEngine.changeFrom(change: StreamSettings.() -> SettingsChange) =
    change(state.value.settings.change())

/** Whether the picture is so crooked that people notice. Does not change back and forth around the limit. */
@Composable
private fun WebcamEngine.crooked(): State<Boolean> = remember(this) {
    state.runningFold(false) { crooked, state -> state.lean() > if (crooked) 3 else 5 }.distinctUntilChanged()
}.collectAsStateWithLifecycle(false)
