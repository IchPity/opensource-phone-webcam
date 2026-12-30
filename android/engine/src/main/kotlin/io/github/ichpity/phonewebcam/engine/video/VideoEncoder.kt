package io.github.ichpity.phonewebcam.engine.video

import android.media.MediaCodec
import android.media.MediaCodecInfo
import android.media.MediaCodecInfo.CodecProfileLevel
import android.media.MediaCodecInfo.EncoderCapabilities
import android.media.MediaFormat
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.util.Log
import android.view.Surface
import io.github.ichpity.phonewebcam.engine.server.TAG
import java.io.IOException
import java.nio.ByteBuffer

/**
 * Encodes everything that is drawn to [surface] as H.264, set up for live pictures: no picture waits for a later one.
 *
 * Belongs to the thread of [handler], where [output] is called as well.
 *
 * @param bitrate in kbit/s
 * @param failures how often encoding in this format has gone wrong before. Each time it is tried in a simpler way.
 * @throws IllegalStateException if no encoder of this phone works
 */
internal class VideoEncoder(
    private val format: VideoFormat,
    private var bitrate: Int,
    failures: Int,
    private val handler: Handler,
    private val output: Output,
) : AutoCloseable {
    interface Output {
        /** @param parts belong together and are only valid during the call */
        fun onEncoded(captureTimeUs: Long, keyFrame: Boolean, vararg parts: ByteBuffer)
        fun onEncoderFailed()
    }

    private val codec: MediaCodec
    val surface: Surface

    /** Whether it converts the colors with BT.601 without saying so in the stream. */
    @Volatile
    var usesBt601: Boolean
        private set

    private var parameterSets: ByteBuffer? = null
    private var lastTimeUs = Long.MIN_VALUE

    init {
        val attempts = Encoders.forFormat(format).flatMap { encoder -> Ambition.entries.map { encoder to it } }
        val givenUp = failures.coerceAtMost(maxOf(0, attempts.lastIndex))
        val (codec, surface) = attempts.drop(givenUp).firstNotNullOfOrNull { (encoder, ambition) -> start(encoder, ambition) }
            ?: throw IllegalStateException("No encoder for ${format.size.width}x${format.size.height} at ${format.fps}")
        this.codec = codec
        this.surface = surface
        usesBt601 = codec.name.startsWith("OMX.google.")
    }

    /** Not every encoder accepts every wish, so these are given up one after the other. */
    private enum class Ambition { LOW_LATENCY, GOOD, PLAIN }

    private fun start(encoder: MediaCodecInfo, ambition: Ambition): Pair<MediaCodec, Surface>? {
        val codec = try {
            MediaCodec.createByCodecName(encoder.name)
        } catch (e: IOException) {
            Log.w(TAG, "Cannot create ${encoder.name}: ${e.message}")
            return null
        }
        var surface: Surface? = null
        try {
            codec.setCallback(Callback(), handler)
            codec.configure(describe(encoder, ambition), null, null, MediaCodec.CONFIGURE_FLAG_ENCODE)
            surface = codec.createInputSurface()
            codec.start()
            Log.i(TAG, "Encoding with ${encoder.name}, $ambition")
            return codec to surface
        } catch (e: RuntimeException) {
            Log.w(TAG, "${encoder.name} refuses $ambition: ${e.message}")
            codec.release()
            surface?.release()
            return null
        }
    }

    private fun describe(encoder: MediaCodecInfo, ambition: Ambition): MediaFormat {
        val capabilities = encoder.getCapabilitiesForType(Encoders.MIME)
        return MediaFormat.createVideoFormat(Encoders.MIME, format.size.width, format.size.height).apply {
            setInteger(MediaFormat.KEY_COLOR_FORMAT, MediaCodecInfo.CodecCapabilities.COLOR_FormatSurface)
            setInteger(MediaFormat.KEY_BIT_RATE, bitrate * 1000)
            setInteger(MediaFormat.KEY_FRAME_RATE, format.fps)
            setInteger(MediaFormat.KEY_I_FRAME_INTERVAL, KEY_FRAMES_ONLY_ON_REQUEST)
            if (ambition == Ambition.PLAIN) return@apply

            setInteger(MediaFormat.KEY_COLOR_STANDARD, MediaFormat.COLOR_STANDARD_BT709)
            setInteger(MediaFormat.KEY_COLOR_TRANSFER, MediaFormat.COLOR_TRANSFER_SDR_VIDEO)
            setInteger(MediaFormat.KEY_COLOR_RANGE, MediaFormat.COLOR_RANGE_LIMITED)
            if (capabilities.encoderCapabilities?.isBitrateModeSupported(EncoderCapabilities.BITRATE_MODE_CBR) == true) {
                setInteger(MediaFormat.KEY_BITRATE_MODE, EncoderCapabilities.BITRATE_MODE_CBR)
            }
            if (ambition == Ambition.GOOD) return@apply

            // Other profiles could contain B-frames, which wait for later pictures. Newer systems can rule them out.
            val profile = if (Build.VERSION.SDK_INT >= 29) CodecProfileLevel.AVCProfileHigh else CodecProfileLevel.AVCProfileBaseline
            capabilities.profileLevels.filter { it.profile == profile }.maxOfOrNull { it.level }?.let { highest ->
                setInteger(MediaFormat.KEY_PROFILE, profile)
                setInteger(MediaFormat.KEY_LEVEL, minOf(highest, CodecProfileLevel.AVCLevel42))
            }
            if (Build.VERSION.SDK_INT >= 29) setInteger(MediaFormat.KEY_MAX_B_FRAMES, 0)
            setInteger(MediaFormat.KEY_LATENCY, 1)
            setInteger(MediaFormat.KEY_PRIORITY, REAL_TIME)
            // The encoder works as fast as if there were more pictures, so that each one is finished sooner.
            setInteger(MediaFormat.KEY_OPERATING_RATE, maxOf(60, 2 * format.fps))
        }
    }

    /** Changes the bit rate while encoding, in kbit/s. */
    fun changeBitrate(bitrate: Int) {
        if (bitrate == this.bitrate) return
        this.bitrate = bitrate
        setParameter(MediaCodec.PARAMETER_KEY_VIDEO_BITRATE, bitrate * 1000)
    }

    fun requestKeyFrame() = setParameter(MediaCodec.PARAMETER_KEY_REQUEST_SYNC_FRAME, 0)

    private fun setParameter(key: String, value: Int) {
        try {
            codec.setParameters(Bundle().apply { putInt(key, value) })
        } catch (e: IllegalStateException) {
            Log.w(TAG, "The encoder does not accept $key: ${e.message}")
        }
    }

    override fun close() {
        codec.release()
        surface.release()
    }

    private inner class Callback : MediaCodec.Callback() {
        override fun onInputBufferAvailable(codec: MediaCodec, index: Int) = Unit

        override fun onOutputFormatChanged(codec: MediaCodec, format: MediaFormat) {
            if (!format.containsKey(MediaFormat.KEY_COLOR_STANDARD)) return
            val standard = format.getInteger(MediaFormat.KEY_COLOR_STANDARD)
            if (standard == MediaFormat.COLOR_STANDARD_BT601_PAL || standard == MediaFormat.COLOR_STANDARD_BT601_NTSC) usesBt601 = true
            // The PC follows what the stream says.
            if (format.getByteBuffer("csd-0")?.let(::colorMatrix) != null) usesBt601 = false
        }

        override fun onOutputBufferAvailable(codec: MediaCodec, index: Int, info: MediaCodec.BufferInfo) {
            try {
                val data = codec.getOutputBuffer(index) ?: return
                data.position(info.offset).limit(info.offset + info.size)
                deliver(data, info)
                codec.releaseOutputBuffer(index, false)
            } catch (e: IllegalStateException) {
                Log.w(TAG, "The encoder has stopped: ${e.message}")
                output.onEncoderFailed()
            }
        }

        private fun deliver(data: ByteBuffer, info: MediaCodec.BufferInfo) {
            if (info.flags and MediaCodec.BUFFER_FLAG_CODEC_CONFIG != 0) {
                parameterSets = ByteBuffer.allocate(data.remaining()).put(data).apply { flip() }
                return
            }
            if (!data.hasRemaining()) return
            check(info.presentationTimeUs > lastTimeUs) { "pictures out of order" }
            lastTimeUs = info.presentationTimeUs
            val keyFrame = info.flags and MediaCodec.BUFFER_FLAG_KEY_FRAME != 0
            val parameterSets = parameterSets
            if (keyFrame && parameterSets != null && !hasParameterSets(data)) {
                output.onEncoded(info.presentationTimeUs, true, parameterSets.duplicate(), data)
            } else {
                output.onEncoded(info.presentationTimeUs, keyFrame, data)
            }
        }

        override fun onError(codec: MediaCodec, e: MediaCodec.CodecException) {
            Log.w(TAG, "The encoder has failed: ${e.diagnosticInfo}")
            output.onEncoderFailed()
        }
    }

    private companion object {
        /** In seconds. */
        const val KEY_FRAMES_ONLY_ON_REQUEST = 3600
        const val REAL_TIME = 0
    }
}
