package io.github.ichpity.phonewebcam.protocol

import kotlinx.serialization.SerializationException
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.doubleOrNull
import kotlin.math.abs
import kotlin.math.ln
import kotlin.math.round

/** Limits for a bit rate chosen by the user, in kbit/s. */
val BITRATE_RANGE = 500..50_000

private val TILT_RANGE = -45.0..45.0

/** @property unsupported names of the settings that were not applied */
data class AppliedChange(val settings: StreamSettings, val unsupported: List<String>)

/** Reads the settings of a `set` message. Those with a word or value this version does not know end up in [ReadChange.unknown]. */
fun readChange(settings: JsonObject): ReadChange {
    val (known, unknown) = settings.mapValues { withinInt(it.value) }.entries.partition { (name, value) ->
        try {
            json.decodeFromJsonElement(SettingsChange.serializer(), JsonObject(mapOf(name to value)))
            true
        } catch (_: SerializationException) {
            false
        }
    }
    return ReadChange(
        json.decodeFromJsonElement(SettingsChange.serializer(), JsonObject(known.associate { it.toPair() })),
        unknown.map { it.key },
    )
}

data class ReadChange(val change: SettingsChange, val unknown: List<String>)

/** Huge numbers are moved into the allowed range later, but only if they survive reading. */
private fun withinInt(value: JsonElement): JsonElement {
    val number = (value as? JsonPrimitive)?.takeIf { !it.isString }?.doubleOrNull ?: return value
    return when {
        number > Int.MAX_VALUE -> JsonPrimitive(Int.MAX_VALUE)
        number < Int.MIN_VALUE -> JsonPrimitive(Int.MIN_VALUE)
        else -> value
    }
}

/**
 * Applies a change by the rules of "settings and set" in protocol/PROTOCOL.md.
 *
 * A new camera starts at zoom 1 and exposure 0, because the old values mean something else there.
 * A new size without a frame rate gets the closest frame rate that the camera offers for it.
 */
fun StreamSettings.apply(change: SettingsChange, cameras: List<CameraInfo>): AppliedChange {
    val unsupported = mutableListOf<String>()
    var result = this

    val newCamera = change.camera?.let { id ->
        cameras.find { it.id == id }.also { if (it == null) unsupported += "camera" }
    }
    if (newCamera != null && newCamera.id != camera) {
        result = result.copy(camera = newCamera.id, zoom = 1.0, exposure = 0.0)
    }
    val used = cameras.find { it.id == result.camera }

    if (used != null) {
        result = result.withClosestMode(used)
        if (change.width != null || change.height != null || change.fps != null) {
            val mode = used.mode(change.width ?: result.width, change.height ?: result.height)
            val fps = change.fps ?: mode?.fps?.minBy { abs(it - result.fps) }
            if (mode != null && fps in mode.fps) {
                result = result.copy(width = mode.width, height = mode.height, fps = fps!!)
            } else {
                unsupported += "mode"
            }
        }
        if (change.torch == true && !used.torch) unsupported += "torch"
        result = result.copy(
            zoom = (change.zoom ?: result.zoom).coerceIn(used.zoom.min, used.zoom.max),
            exposure = used.exposure.closest(change.exposure ?: result.exposure),
            torch = (change.torch ?: result.torch) && used.torch,
        )
    }

    result = result.copy(
        bitrate = change.bitrate?.let { if (it <= 0) 0 else it.coerceIn(BITRATE_RANGE) } ?: result.bitrate,
        focus = change.focus ?: result.focus,
        mirror = change.mirror ?: result.mirror,
        framing = change.framing ?: result.framing,
        orientation = change.orientation ?: result.orientation,
        tilt = (change.tilt ?: result.tilt).coerceIn(TILT_RANGE),
    )
    return AppliedChange(result, unsupported)
}

/** Makes stored settings fit the cameras of this phone. */
fun StreamSettings.fitTo(cameras: List<CameraInfo>): StreamSettings {
    val used = cameras.find { it.id == camera } ?: cameras.firstOrNull() ?: return this
    return apply(SettingsChange(camera = used.id), cameras).settings
}

private fun CameraInfo.mode(width: Int, height: Int) = modes.find { it.width == width && it.height == height }

private fun StreamSettings.withClosestMode(camera: CameraInfo): StreamSettings {
    val mode = camera.modes.minByOrNull { abs(ln(it.width.toDouble() * it.height / (width.toDouble() * height))) } ?: return this
    return copy(width = mode.width, height = mode.height, fps = mode.fps.minBy { abs(it - fps) })
}

private fun ExposureRange.closest(value: Double): Double =
    if (step <= 0) 0.0 else (round(value / step) * step).coerceIn(min, max)
