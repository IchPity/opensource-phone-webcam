package io.github.ichpity.phonewebcam.engine.camera

import io.github.ichpity.phonewebcam.engine.video.VideoFormat
import io.github.ichpity.phonewebcam.protocol.CameraInfo
import io.github.ichpity.phonewebcam.protocol.CameraKind
import io.github.ichpity.phonewebcam.protocol.Facing
import io.github.ichpity.phonewebcam.protocol.PictureSize
import io.github.ichpity.phonewebcam.protocol.VideoMode
import io.github.ichpity.phonewebcam.protocol.fillScale
import kotlin.math.abs
import kotlin.math.max
import kotlin.math.roundToInt

/** What the camera has to deliver for a [VideoFormat]. */
internal data class Capture(val size: PictureSize, val fps: IntRange)

/** A camera the user can choose. */
internal class Camera(val lens: Lens, val info: CameraInfo, private val captures: Map<VideoFormat, Capture>) {
    fun capture(format: VideoFormat): Capture? = captures[format]
}

private val OUTPUT_SIZES = listOf(PictureSize(640, 360), PictureSize(1280, 720), PictureSize(1920, 1080))
private val FRAME_RATES = listOf(24, 30, 60)

/**
 * Chooses the cameras that are worth showing, the most useful first.
 *
 * @param canEncode whether the encoder can handle a format
 */
internal fun catalog(lenses: List<Lens>, canEncode: (VideoFormat) -> Boolean): List<Camera> {
    val formats = OUTPUT_SIZES.flatMap { size -> FRAME_RATES.map { VideoFormat(size, it) } }.filter(canEncode)
    return withoutDuplicates(lenses).map { lens ->
        val main = lenses.first { it.facing == lens.facing }
        val captures = formats.mapNotNull { format -> lens.captureFor(format)?.let { format to it } }.toMap()
        val modes = captures.keys.groupBy { it.size }.map { (size, formats) -> VideoMode(size.width, size.height, formats.map { it.fps }) }
        val info = CameraInfo(
            lens.physicalId ?: lens.id, lens.facing, kindOf(lens, main), lens.focalLength.roundToInt(),
            lens.zoom, lens.exposure, lens.torch, modes,
        )
        Camera(lens, info, captures)
    }.filter { it.info.modes.isNotEmpty() }.sortedBy { it.info.kind }
}

/** Phones often list the same lens several times, for example alone and as part of a group. The first one can do the most. */
private fun withoutDuplicates(lenses: List<Lens>): List<Lens> {
    val result = mutableListOf<Lens>()
    for (lens in lenses) {
        val group = lenses.first { it.id == lens.id }
        val isReachedByZooming = lens.physicalId != null && lens.focalLength >= group.focalLength * group.zoom.min * (1 - SAME_FOCAL_LENGTH)
        val isKnown = result.any { it.facing == lens.facing && abs(it.focalLength - lens.focalLength) <= it.focalLength * SAME_FOCAL_LENGTH }
        if (!isReachedByZooming && !isKnown) result += lens
    }
    return result
}

private const val SAME_FOCAL_LENGTH = 0.05

private fun kindOf(lens: Lens, main: Lens): CameraKind = when {
    lens.facing == Facing.FRONT -> CameraKind.FRONT
    lens.facing == Facing.EXTERNAL -> CameraKind.OTHER
    lens === main -> CameraKind.MAIN
    lens.focalLength <= main.focalLength * 0.8 -> CameraKind.ULTRAWIDE
    lens.focalLength >= main.focalLength * 1.5 -> CameraKind.TELE
    else -> CameraKind.OTHER
}

/** Returns null if the camera does not really reach this frame rate. */
private fun Lens.captureFor(format: VideoFormat): Capture? {
    // With a fixed rate the pictures come evenly. Otherwise they get slower in the dark.
    val fps = fpsRanges.filter { it.last == format.fps }.maxByOrNull { it.first } ?: return null
    val longest = 1_000_000_000L / format.fps * 101 / 100
    val sizes = sizes.filterValues { it <= longest }.keys
    return Capture(captureSize(sizes, format.size) ?: return null, fps)
}

/**
 * Chooses the size with which the picture stays sharp and shows as much as possible, both with the phone upright and
 * lying on its side, and the smallest one of those.
 */
internal fun Lens.captureSize(sizes: Collection<PictureSize>, output: PictureSize): PictureSize? {
    fun enlargement(size: PictureSize) = max(1.0, max(fillScale(size, output, 0.0), fillScale(size, output, 90.0)))

    /** How much of the sensor can be seen along the wide side of the output, added up for both ways to hold the phone. */
    fun view(size: PictureSize): Double {
        val shape = size.width.toDouble() / size.height / (sensor.width.toDouble() / sensor.height)
        val usedWidth = minOf(1.0, shape)
        val usedHeight = minOf(1.0, 1 / shape)
        return usedWidth * output.width / fillScale(size, output, 0.0) / size.width +
            usedHeight * output.width / fillScale(size, output, 90.0) / size.height
    }

    val least = sizes.minOfOrNull(::enlargement) ?: return null
    val sharp = sizes.filter { enlargement(it) <= least * 1.01 }
    val widest = sharp.maxOf(::view)
    return sharp.filter { view(it) >= widest * 0.97 }.minBy { it.width.toLong() * it.height }
}
