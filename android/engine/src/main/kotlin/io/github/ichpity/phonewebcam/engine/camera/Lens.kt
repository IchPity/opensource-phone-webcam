package io.github.ichpity.phonewebcam.engine.camera

import io.github.ichpity.phonewebcam.protocol.ExposureRange
import io.github.ichpity.phonewebcam.protocol.Facing
import io.github.ichpity.phonewebcam.protocol.PictureSize
import io.github.ichpity.phonewebcam.protocol.ZoomRange

/**
 * What a camera of the phone says about itself, reduced to what matters here.
 *
 * @property id the camera that has to be opened
 * @property physicalId set for a single lens that can only be reached through the camera with this [id]
 * @property sensor size of the area that takes the pictures
 * @property focalLength 35 mm equivalent, 0 if unknown
 * @property sizes the sizes it offers, with the shortest time in nanoseconds from one picture to the next
 */
internal data class Lens(
    val id: String,
    val physicalId: String?,
    val facing: Facing,
    val sensorOrientation: Int,
    val usesBootTime: Boolean,
    val sensor: PictureSize,
    val focalLength: Double,
    val zoom: ZoomRange,
    val exposure: ExposureRange,
    val torch: Boolean,
    val sizes: Map<PictureSize, Long>,
    val fpsRanges: List<IntRange>,
) {
    /** A frame rate that spares the phone, null if there is none. */
    fun slowerFps(most: Int): IntRange? = fpsRanges.filter { it.last <= most }.maxWithOrNull(compareBy({ it.last }, { it.first }))
}
