package io.github.ichpity.phonewebcam.protocol

import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.exp

/**
 * Follows the phone while it is moved, and says by how much the picture has to be turned.
 *
 * Measurements and pictures come from different threads, therefore all access is synchronized.
 * Times are in milliseconds and have to come from the same clock.
 */
class PhoneOrientation {
    /** @property angle null while the phone lies flat or without a sensor */
    data class Reading(val position: Position, val angle: Double?)

    private val tracker = PositionTracker()
    private val leveler = Leveler()
    private val turn = SmoothTurn()

    /** What the last picture was aligned with: a position, or null for `level`. */
    private var alignedWith: Position? = Position.UNKNOWN
    private var shownAngle = 0.0

    @get:Synchronized
    val reading: Reading
        get() = when {
            tracker.isFlat -> Reading(Position.FLAT, null)
            tracker.position == Position.UNKNOWN -> Reading(Position.UNKNOWN, null)
            else -> Reading(tracker.position, leveler.angle)
        }

    /** Takes a measurement of the accelerometer or gravity sensor. */
    @Synchronized
    fun onGravity(x: Double, y: Double, z: Double, timeMs: Long) {
        val wasFlat = tracker.isFlat
        tracker.update(x, y, z, timeMs)
        if (tracker.isFlat) return
        if (wasFlat) leveler.restart()
        leveler.update(measuredAngle(x, y), timeMs)
        if (wasFlat && alignedWith == null) turn.start(shownAngle, leveler.angle, timeMs)
    }

    /** The rotation of the phone (`D` in the protocol) for a picture that is drawn now. */
    @Synchronized
    fun angleForPicture(orientation: Orientation, timeMs: Long): Double {
        val alignWith = when (orientation) {
            Orientation.AUTO -> tracker.position
            Orientation.LEVEL -> null
            Orientation.UP -> Position.UP
            Orientation.RIGHT -> Position.RIGHT
            Orientation.DOWN -> Position.DOWN
            Orientation.LEFT -> Position.LEFT
        }
        val target = if (alignWith == null) leveler.angle else alignWith.angle ?: 0.0
        if (alignWith != alignedWith) {
            if (alignedWith != Position.UNKNOWN) turn.start(shownAngle, target, timeMs)
            alignedWith = alignWith
        }
        shownAngle = normalizeDegrees(target + turn.remaining(timeMs))
        return shownAngle
    }
}

/** Smooths the measured angle: calm while the phone rests, without a visible delay while it turns. */
internal class Leveler {
    /** The smoothed angle from 0 to 360. */
    val angle: Double get() = normalizeDegrees(shown)

    // These count on beyond 360 degrees, so that nothing happens at zero.
    private var smooth = 0.0
    private var shown = 0.0

    private var measured = 0.0
    private var speed = 0.0
    private var lastTimeMs: Long? = null

    /** Makes the next measurement count at once. */
    fun restart() {
        lastTimeMs = null
    }

    fun update(measuredAngle: Double, timeMs: Long) {
        val elapsed = lastTimeMs?.let { timeMs - it }
        if (elapsed != null && elapsed <= 0) return
        lastTimeMs = timeMs
        if (elapsed == null || elapsed > MAX_GAP_MS) {
            measured = measuredAngle
            smooth = measuredAngle
            shown = measuredAngle
            speed = 0.0
            return
        }
        // A "one euro" filter: the faster the phone turns, the less it smooths.
        val seconds = elapsed / 1000.0
        val change = shortestTurn(measured, measuredAngle)
        measured += change
        speed += (change / seconds - speed) * weight(SPEED_CUTOFF_HZ, seconds)
        smooth += (measured - smooth) * weight(REST_CUTOFF_HZ + CUTOFF_PER_SPEED * abs(speed), seconds)
        // What is left of the noise disappears in a little play.
        shown = shown.coerceIn(smooth - PLAY, smooth + PLAY)
    }

    private fun weight(cutoffHz: Double, seconds: Double) = 1 - exp(-2 * PI * cutoffHz * seconds)

    private companion object {
        const val MAX_GAP_MS = 500
        const val SPEED_CUTOFF_HZ = 1.0
        const val REST_CUTOFF_HZ = 0.6
        const val CUTOFF_PER_SPEED = 0.2
        const val PLAY = 0.3
    }
}

/** Turns the picture to a new position within a moment instead of jumping there. */
internal class SmoothTurn {
    private var distance = 0.0
    private var startMs = 0L

    fun start(from: Double, to: Double, timeMs: Long) {
        distance = shortestTurn(to, from)
        startMs = timeMs
    }

    /** How far the picture is still away from where it is going. */
    fun remaining(timeMs: Long): Double {
        val progress = ((timeMs - startMs) / DURATION_MS).coerceIn(0.0, 1.0)
        return distance * (1 - progress * progress * (3 - 2 * progress))
    }

    private companion object {
        const val DURATION_MS = 250.0
    }
}
