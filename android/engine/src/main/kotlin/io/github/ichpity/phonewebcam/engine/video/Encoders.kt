package io.github.ichpity.phonewebcam.engine.video

import android.media.MediaCodecInfo
import android.media.MediaCodecInfo.CodecCapabilities.COLOR_FormatSurface
import android.media.MediaCodecList
import android.media.MediaFormat
import android.os.Build
import io.github.ichpity.phonewebcam.protocol.PictureSize
import kotlin.math.pow

internal data class VideoFormat(val size: PictureSize, val fps: Int)

/** The H.264 encoders of this phone. */
internal object Encoders {
    const val MIME = MediaFormat.MIMETYPE_VIDEO_AVC

    private val all: List<MediaCodecInfo> by lazy {
        MediaCodecList(MediaCodecList.REGULAR_CODECS).codecInfos
            .filter { it.isEncoder && MIME in it.supportedTypes && COLOR_FormatSurface in it.getCapabilitiesForType(MIME).colorFormats }
            .sortedBy(::isSoftware)
    }

    /** Those that can handle the format, the best first. */
    fun forFormat(format: VideoFormat): List<MediaCodecInfo> = all.filter {
        val video = it.getCapabilitiesForType(MIME).videoCapabilities ?: return@filter false
        val (width, height) = format.size
        if (!video.areSizeAndRateSupported(width, height, format.fps.toDouble())) return@filter false
        // What the maker has measured is more honest than what the encoder promises, but not every phone knows it.
        val measured = video.getAchievableFrameRatesFor(width, height)
        measured == null || measured.upper >= format.fps
    }

    private fun isSoftware(encoder: MediaCodecInfo) =
        if (Build.VERSION.SDK_INT >= 29) {
            !encoder.isHardwareAccelerated
        } else {
            encoder.name.startsWith("OMX.google.") || encoder.name.startsWith("c2.android.")
        }
}

/** A good bit rate for live pictures in kbit/s: 6000 for 1280x720 with 30 pictures per second. */
internal fun automaticBitrate(format: VideoFormat): Int {
    val pixelsPerSecond = format.size.width.toDouble() * format.size.height * format.fps
    return (6000 * (pixelsPerSecond / (1280 * 720 * 30)).pow(0.75)).toInt()
}
