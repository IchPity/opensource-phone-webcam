package io.github.ichpity.phonewebcam.protocol

import kotlin.math.abs
import kotlin.math.roundToInt

/** Works out from gravity how the phone is held, in steps of 90 degrees and without flickering in between. */
class PositionTracker {
    /** The position in effect. Stays the same while the phone lies flat. */
    var position = Position.UNKNOWN
        private set

    var isFlat = false
        private set

    private var awaySince: Long? = null

    /** Takes a measurement of the accelerometer or gravity sensor. */
    fun update(x: Double, y: Double, z: Double, timeMs: Long) {
        val share = inPlaneShare(x, y, z)
        isFlat = if (isFlat) share <= LEAVE_FLAT else share < ENTER_FLAT
        if (isFlat) {
            awaySince = null
            return
        }
        val angle = measuredAngle(x, y)
        val current = position.angle
        if (current == null) {
            position = closestPosition(angle)
        } else if (abs(shortestTurn(current, angle)) <= SWITCH_ANGLE) {
            awaySince = null
        } else {
            val since = awaySince ?: timeMs.also { awaySince = it }
            if (timeMs - since >= SWITCH_DELAY_MS) {
                position = closestPosition(angle)
                awaySince = null
            }
        }
    }

    private companion object {
        const val ENTER_FLAT = 0.34
        const val LEAVE_FLAT = 0.42
        const val SWITCH_ANGLE = 55.0
        const val SWITCH_DELAY_MS = 300
    }
}

/** Rotation of the phone in this position, null for [Position.FLAT] and [Position.UNKNOWN]. */
val Position.angle: Double?
    get() = when (this) {
        Position.UP -> 0.0
        Position.RIGHT -> 90.0
        Position.DOWN -> 180.0
        Position.LEFT -> 270.0
        Position.FLAT, Position.UNKNOWN -> null
    }

private fun closestPosition(angle: Double): Position =
    listOf(Position.UP, Position.RIGHT, Position.DOWN, Position.LEFT)[(angle / 90).roundToInt() % 4]
