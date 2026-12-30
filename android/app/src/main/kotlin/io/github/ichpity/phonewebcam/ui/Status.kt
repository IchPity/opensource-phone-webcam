package io.github.ichpity.phonewebcam.ui

import androidx.annotation.DrawableRes
import androidx.annotation.StringRes
import androidx.compose.runtime.Composable
import androidx.compose.runtime.ReadOnlyComposable
import androidx.compose.ui.res.stringResource
import io.github.ichpity.phonewebcam.R
import io.github.ichpity.phonewebcam.engine.EngineState
import io.github.ichpity.phonewebcam.engine.Link
import io.github.ichpity.phonewebcam.engine.ServerProblem
import io.github.ichpity.phonewebcam.protocol.MicrophoneState
import io.github.ichpity.phonewebcam.protocol.Orientation
import io.github.ichpity.phonewebcam.protocol.Position
import io.github.ichpity.phonewebcam.protocol.SettingsChange
import io.github.ichpity.phonewebcam.protocol.StreamProblem
import io.github.ichpity.phonewebcam.protocol.Thermal
import io.github.ichpity.phonewebcam.protocol.angle
import io.github.ichpity.phonewebcam.protocol.shortestTurn
import kotlin.math.abs

/** What the band at the top of the screen says about the webcam. */
data class Status(
    val tone: Tone,
    @DrawableRes val icon: Int,
    val title: Words,
    val text: Words,
    val help: Help? = null,
)

enum class Tone { READY, LIVE, WARNING, ERROR }

/** What the button next to a problem or a hint does. */
enum class Help(@StringRes val label: Int) {
    ALLOW_CAMERA(R.string.allow_camera),
    ALLOW_NETWORK(R.string.allow),
    ALLOW_NOTIFICATIONS(R.string.allow),
    RESTART(R.string.try_again),
    LOWER_QUALITY(R.string.use_lower_quality),
    CANCEL_QR_CODE(R.string.cancel),
    PRIVACY_SETTINGS(R.string.open_settings),
    CHOOSE_SIDE(R.string.hint_choose_side),
    AUTOMATIC_POSITION(R.string.position_auto),
    LEVEL_POSITION(R.string.position_level),
    DIM_SCREEN(R.string.dim_screen),
}

/** A text from the resources with what has to be filled in. */
data class Words(@StringRes val id: Int, val name: String? = null) {
    @Composable
    @ReadOnlyComposable
    fun get(): String = if (name == null) stringResource(id) else stringResource(id, name)
}

fun statusOf(state: EngineState): Status {
    val problem = state.problem
    val pc = state.pc
    return when {
        problem != null -> statusOf(problem, state.lowerQuality != null)
        state.serverProblem == ServerProblem.PORTS_TAKEN -> noServer(R.string.problem_ports_taken)
        state.serverProblem == ServerProblem.FAILED -> noServer(R.string.problem_server_failed)
        state.isLive ->
            Status(Tone.LIVE, R.drawable.ic_live, Words(R.string.live_title), Words(state.liveText, state.pcName))
        pc != null -> Status(
            Tone.READY,
            pc.link.icon,
            Words(R.string.connected_title, pc.name),
            Words(R.string.connected_text),
        )
        state.expectedPc != null -> Status(
            Tone.READY,
            R.drawable.ic_qr_code,
            Words(R.string.expected_title, state.expectedPc),
            Words(R.string.expected_text),
            Help.CANCEL_QR_CODE,
        )
        else -> Status(Tone.READY, R.drawable.ic_computer, Words(R.string.ready_title), Words(R.string.ready_text))
    }
}

/** The best quality of the camera that is clearly less work for the phone, or null if there is none. */
val EngineState.lowerQuality: SettingsChange?
    get() {
        fun work(width: Int, height: Int, fps: Int) = width.toLong() * height * fps
        val most = work(settings.width, settings.height, settings.fps) * 6 / 10
        return cameras.find { it.id == settings.camera }?.modes.orEmpty()
            .flatMap { mode -> mode.fps.map { Triple(mode.width, mode.height, it) } }
            .filter { (width, height, fps) -> work(width, height, fps) <= most }
            .maxByOrNull { (width, height, fps) -> work(width, height, fps) }
            ?.let { (width, height, fps) -> SettingsChange(width = width, height = height, fps = fps) }
    }

/** A PC gets something from this phone right now, the picture or the sound. */
val EngineState.isLive: Boolean get() = streaming || microphone == MicrophoneState.ON

private val EngineState.liveText: Int
    @StringRes get() = when {
        microphone != MicrophoneState.ON -> R.string.live_text
        streaming -> R.string.live_text_with_sound
        else -> R.string.live_text_only_sound
    }

/** Its name, or simply "PC" in the moment in which it disconnects. */
private val EngineState.pcName: String get() = pc?.name ?: "PC"

val Link.icon: Int
    @DrawableRes get() = when (this) {
        Link.USB -> R.drawable.ic_usb
        Link.WIFI -> R.drawable.ic_wifi
    }

private fun noServer(@StringRes text: Int) =
    Status(Tone.ERROR, R.drawable.ic_warning, Words(R.string.problem_server_title), Words(text), Help.RESTART)

private fun statusOf(problem: StreamProblem, lessIsPossible: Boolean): Status {
    val noPicture = Words(R.string.problem_title)
    return when (problem) {
        StreamProblem.CAMERA_IN_USE ->
            Status(Tone.WARNING, R.drawable.ic_camera_off, noPicture, Words(R.string.problem_camera_in_use))
        StreamProblem.CAMERA_DISABLED -> Status(
            Tone.WARNING,
            R.drawable.ic_camera_off,
            noPicture,
            Words(R.string.problem_camera_disabled),
            Help.PRIVACY_SETTINGS,
        )
        StreamProblem.CAMERA_PERMISSION -> Status(
            Tone.WARNING,
            R.drawable.ic_camera_off,
            noPicture,
            Words(R.string.problem_camera_permission),
            Help.ALLOW_CAMERA,
        )
        StreamProblem.CAMERA_FAILED ->
            Status(Tone.ERROR, R.drawable.ic_camera_off, noPicture, Words(R.string.problem_camera_failed), Help.RESTART)
        StreamProblem.ENCODER_FAILED -> Status(
            Tone.ERROR,
            R.drawable.ic_camera_off,
            noPicture,
            Words(R.string.problem_encoder_failed),
            if (lessIsPossible) Help.LOWER_QUALITY else Help.RESTART,
        )
        StreamProblem.TOO_HOT -> Status(
            Tone.WARNING,
            R.drawable.ic_heat,
            Words(R.string.problem_too_hot_title),
            Words(R.string.problem_too_hot),
        )
    }
}

/**
 * What the row of the microphone says.
 *
 * @param isNotice something is wrong or missing
 */
data class MicrophoneStatus(val text: Words, val isNotice: Boolean = false)

/** @param allowed the user has switched the microphone on, and Android allows it */
fun microphoneStatusOf(state: EngineState, allowed: Boolean): MicrophoneStatus = when {
    !allowed && state.soundWanted ->
        MicrophoneStatus(Words(R.string.microphone_wanted, state.pcName), isNotice = true)
    !allowed -> MicrophoneStatus(Words(R.string.microphone_off))
    state.microphone == MicrophoneState.ON -> MicrophoneStatus(Words(R.string.microphone_on, state.pcName))
    state.microphone == MicrophoneState.SILENCED ->
        MicrophoneStatus(Words(R.string.microphone_silenced), isNotice = true)
    state.microphone == MicrophoneState.FAILED -> MicrophoneStatus(Words(R.string.microphone_failed), isNotice = true)
    else -> MicrophoneStatus(Words(R.string.microphone_ready))
}

/** A hint below the picture: the webcam works, but something could be better. */
data class Hint(
    @DrawableRes val icon: Int,
    @StringRes val text: Int,
    val help: Help?,
    val canBeDismissed: Boolean = false,
)

/**
 * The most important hint, or null if everything is fine.
 *
 * @param crooked see [EngineState.lean]
 */
fun hintOf(state: EngineState, notificationsAllowed: Boolean, crooked: Boolean = false): Hint? {
    val fixed = state.settings.orientation.position
    val lies = state.position
    return when {
        state.serverProblem == ServerProblem.NO_LOCAL_NETWORK_PERMISSION ->
            Hint(R.drawable.ic_wifi, R.string.hint_no_network, Help.ALLOW_NETWORK)
        fixed == null && lies == Position.FLAT ->
            Hint(R.drawable.ic_rotation, R.string.hint_flat, Help.CHOOSE_SIDE)
        fixed == null && lies == Position.UNKNOWN ->
            Hint(R.drawable.ic_rotation, R.string.hint_no_sensor, Help.CHOOSE_SIDE)
        fixed != null && lies.angle != null && lies != fixed ->
            Hint(R.drawable.ic_rotation, R.string.hint_other_position, Help.AUTOMATIC_POSITION)
        crooked -> Hint(R.drawable.ic_rotation, R.string.hint_crooked, Help.LEVEL_POSITION)
        state.thermal == Thermal.HOT ->
            Hint(R.drawable.ic_heat, R.string.hint_hot, Help.DIM_SCREEN)
        state.thermal == Thermal.WARM && state.settings.fps > 30 ->
            Hint(R.drawable.ic_heat, R.string.hint_warm, null)
        !notificationsAllowed -> Hint(
            R.drawable.ic_notifications,
            R.string.hint_no_notifications,
            Help.ALLOW_NOTIFICATIONS,
            canBeDismissed = true,
        )
        else -> null
    }
}

/** By how many degrees the picture is crooked because the phone leans and nothing makes up for it. */
fun EngineState.lean(): Double {
    val straight = position.angle
    val measured = angle
    val leftAlone = settings.orientation == Orientation.AUTO && settings.tilt == 0.0
    return if (leftAlone && straight != null && measured != null) abs(shortestTurn(straight, measured)) else 0.0
}

/** What people call the way the phone lies. */
val Position.description: Int?
    @StringRes get() = when (this) {
        Position.UP -> R.string.position_up
        Position.RIGHT -> R.string.position_right
        Position.DOWN -> R.string.position_down
        Position.LEFT -> R.string.position_left
        Position.FLAT -> R.string.position_flat
        Position.UNKNOWN -> null
    }

/** The setting that keeps the picture as it is right for this position. */
val Position.fixed: Orientation?
    get() = when (this) {
        Position.UP -> Orientation.UP
        Position.RIGHT -> Orientation.RIGHT
        Position.DOWN -> Orientation.DOWN
        Position.LEFT -> Orientation.LEFT
        Position.FLAT, Position.UNKNOWN -> null
    }
