package io.github.ichpity.phonewebcam.protocol

import kotlin.math.exp
import kotlin.math.max

/** Everything besides the phone itself that decides where the camera picture goes. */
data class PictureSetup(
    val facing: Facing,
    val sensorOrientation: Int,
    val camera: PictureSize,
    val output: PictureSize,
    val orientation: Orientation,
    val tilt: Double,
    val framing: Framing,
)

/**
 * Where the raw camera picture goes: turned clockwise around its center and scaled.
 *
 * @property backgroundScale scale of the blurred background, null if there is none
 */
data class Placement(val rotation: Double, val scale: Double, val backgroundScale: Double?)

/** Places one picture after the other. */
class PictureLayout(private val phone: PhoneOrientation) {
    private var setup: PictureSetup? = null
    private var fill = CalmScale()
    private var fit = CalmScale()

    fun place(setup: PictureSetup, timeMs: Long): Placement {
        if (setup != this.setup) {
            this.setup = setup
            fill = CalmScale()
            fit = CalmScale()
        }
        val phoneAngle = phone.angleForPicture(setup.orientation, timeMs)
        val rotation = pictureRotation(setup.facing, setup.sensorOrientation, phoneAngle, setup.tilt)
        return when (setup.framing) {
            Framing.FILL -> Placement(rotation, fill(setup, rotation, timeMs), null)
            Framing.FIT -> Placement(rotation, fit(setup, rotation, timeMs), null)
            Framing.BLUR -> Placement(rotation, fit(setup, rotation, timeMs), fill(setup, rotation, timeMs))
        }
    }

    private fun fill(setup: PictureSetup, rotation: Double, timeMs: Long): Double {
        val needed = fillScale(setup.camera, setup.output, rotation)
        return if (setup.orientation == Orientation.LEVEL) fill.atLeast(needed, timeMs) else needed
    }

    private fun fit(setup: PictureSetup, rotation: Double, timeMs: Long): Double {
        val needed = fitScale(setup.camera, setup.output, rotation)
        return if (setup.orientation == Orientation.LEVEL) 1 / fit.atLeast(1 / needed, timeMs) else needed
    }
}

/**
 * Keeps the zoom of `level` from pumping while the phone trembles in the hand: it covers everything that was needed
 * in the last one to two seconds, and goes back slowly when less is enough.
 */
internal class CalmScale {
    private var scale = 0.0
    private var peak = 0.0
    private var earlierPeak = 0.0
    private var peakSinceMs = 0L
    private var lastMs = 0L

    /** Returns a scale that is never below [needed]. */
    fun atLeast(needed: Double, timeMs: Long): Double {
        if (timeMs - peakSinceMs > PEAK_MS) {
            earlierPeak = peak
            peak = needed
            peakSinceMs = timeMs
        }
        peak = max(peak, needed)
        val enough = max(peak, earlierPeak)
        if (scale > enough) scale = enough + (scale - enough) * exp(-(timeMs - lastMs) / RETURN_MS)
        lastMs = timeMs
        scale = scale.coerceIn(needed, needed * MAX_SURPLUS)
        return scale
    }

    private companion object {
        const val PEAK_MS = 1000
        const val RETURN_MS = 500.0

        /** Enough for a tremble of two to three degrees. Larger movements are meant and may be seen. */
        const val MAX_SURPLUS = 1.08
    }
}
