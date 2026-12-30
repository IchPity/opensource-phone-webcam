package io.github.ichpity.phonewebcam.protocol

import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable

/** Data that both the messages and the user interface work with. See protocol/PROTOCOL.md. */

@Serializable
enum class Facing {
    @SerialName("back") BACK,
    @SerialName("front") FRONT,
    @SerialName("external") EXTERNAL,
}

@Serializable
enum class CameraKind {
    @SerialName("main") MAIN,
    @SerialName("ultrawide") ULTRAWIDE,
    @SerialName("tele") TELE,
    @SerialName("front") FRONT,
    @SerialName("other") OTHER,
}

@Serializable
data class ZoomRange(val min: Double, val max: Double)

@Serializable
data class ExposureRange(val min: Double, val max: Double, val step: Double)

@Serializable
data class VideoMode(val width: Int, val height: Int, val fps: List<Int>)

@Serializable
data class CameraInfo(
    val id: String,
    val facing: Facing,
    val kind: CameraKind,
    val focalLength: Int,
    val zoom: ZoomRange,
    val exposure: ExposureRange,
    val torch: Boolean,
    val modes: List<VideoMode>,
)

/** Where the rotation of the picture comes from. */
@Serializable
enum class Orientation {
    @SerialName("auto") AUTO,
    @SerialName("level") LEVEL,
    @SerialName("up") UP,
    @SerialName("right") RIGHT,
    @SerialName("down") DOWN,
    @SerialName("left") LEFT,
}

/** How the phone is held: the direction in which its top edge points, seen from the front. */
@Serializable
enum class Position {
    @SerialName("up") UP,
    @SerialName("right") RIGHT,
    @SerialName("down") DOWN,
    @SerialName("left") LEFT,
    @SerialName("flat") FLAT,
    @SerialName("unknown") UNKNOWN,
}

@Serializable
enum class Framing {
    @SerialName("fill") FILL,
    @SerialName("fit") FIT,
    @SerialName("blur") BLUR,
}

@Serializable
enum class Focus {
    @SerialName("auto") AUTO,
    @SerialName("locked") LOCKED,
}

@Serializable
data class StreamSettings(
    val camera: String = "0",
    val width: Int = 1280,
    val height: Int = 720,
    val fps: Int = 30,
    val bitrate: Int = 0,
    val zoom: Double = 1.0,
    val exposure: Double = 0.0,
    val torch: Boolean = false,
    val focus: Focus = Focus.AUTO,
    val mirror: Boolean = false,
    val framing: Framing = Framing.FILL,
    val orientation: Orientation = Orientation.AUTO,
    val tilt: Double = 0.0,
)

/** A partial change of [StreamSettings]. `null` leaves a setting as it is. */
@Serializable
data class SettingsChange(
    val camera: String? = null,
    val width: Int? = null,
    val height: Int? = null,
    val fps: Int? = null,
    val bitrate: Int? = null,
    val zoom: Double? = null,
    val exposure: Double? = null,
    val torch: Boolean? = null,
    val focus: Focus? = null,
    val mirror: Boolean? = null,
    val framing: Framing? = null,
    val orientation: Orientation? = null,
    val tilt: Double? = null,
)

/** Why there is no picture although one was asked for. */
@Serializable
enum class StreamProblem {
    @SerialName("camera_in_use") CAMERA_IN_USE,
    @SerialName("camera_disabled") CAMERA_DISABLED,
    @SerialName("camera_permission") CAMERA_PERMISSION,
    @SerialName("camera_failed") CAMERA_FAILED,
    @SerialName("encoder_failed") ENCODER_FAILED,
    @SerialName("too_hot") TOO_HOT,
}

/** What the microphone is doing. */
@Serializable
enum class MicrophoneState {
    /** The user has not switched it on. */
    @SerialName("off") OFF,

    /** Switched on, but it does not run because the PC has not asked for sound. */
    @SerialName("ready") READY,
    @SerialName("on") ON,

    /** Android only delivers silence, for example during a phone call. */
    @SerialName("silenced") SILENCED,
    @SerialName("failed") FAILED,
}

@Serializable
enum class Thermal {
    @SerialName("normal") NORMAL,
    @SerialName("warm") WARM,
    @SerialName("hot") HOT,
}
