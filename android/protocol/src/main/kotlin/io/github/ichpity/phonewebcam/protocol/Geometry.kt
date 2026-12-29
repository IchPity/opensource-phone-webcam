package io.github.ichpity.phonewebcam.protocol

import kotlin.math.IEEErem
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.atan2
import kotlin.math.cos
import kotlin.math.hypot
import kotlin.math.max
import kotlin.math.min
import kotlin.math.sin
import kotlin.math.sqrt

// The formulas of "Position of the phone" in protocol/PROTOCOL.md. All angles are clockwise and in degrees.

/** Brings an angle into the range from 0 (inclusive) to 360 (exclusive). */
fun normalizeDegrees(angle: Double): Double = angle.mod(360.0).let { if (it == 360.0) 0.0 else it }

/** The short way from one angle to another, from -180 to 180. */
fun shortestTurn(from: Double, to: Double): Double = (to - from).IEEErem(360.0)

/** Rotation of the phone according to its accelerometer. */
fun measuredAngle(x: Double, y: Double): Double = normalizeDegrees(atan2(-x, y) * 180 / PI)

/** How much of gravity lies in the plane of the screen: 1 for a standing phone, 0 for one that lies flat. */
fun inPlaneShare(x: Double, y: Double, z: Double): Double {
    val total = sqrt(x * x + y * y + z * z)
    return if (total > 0) hypot(x, y) / total else 0.0
}

/**
 * Rotation that brings the raw picture of a camera upright.
 *
 * @param phoneAngle rotation of the phone, `D` in the protocol
 */
fun pictureRotation(facing: Facing, sensorOrientation: Int, phoneAngle: Double, tilt: Double): Double =
    normalizeDegrees(sensorOrientation + (if (facing == Facing.FRONT) -phoneAngle else phoneAngle) + tilt)

data class PictureSize(val width: Int, val height: Int)

/** Scale at which the rotated [camera] picture covers the whole [output]. */
fun fillScale(camera: PictureSize, output: PictureSize, rotation: Double): Double {
    val (c, s) = absoluteCosSin(rotation)
    return max(
        (output.width * c + output.height * s) / camera.width,
        (output.width * s + output.height * c) / camera.height,
    )
}

/** Scale at which the whole rotated [camera] picture fits into the [output]. */
fun fitScale(camera: PictureSize, output: PictureSize, rotation: Double): Double {
    val (c, s) = absoluteCosSin(rotation)
    return min(
        output.width / (camera.width * c + camera.height * s),
        output.height / (camera.width * s + camera.height * c),
    )
}

private fun absoluteCosSin(rotation: Double): Pair<Double, Double> {
    val radians = rotation * PI / 180
    return abs(cos(radians)) to abs(sin(radians))
}
