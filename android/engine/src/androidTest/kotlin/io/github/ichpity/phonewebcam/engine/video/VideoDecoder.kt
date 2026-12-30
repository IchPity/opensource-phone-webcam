package io.github.ichpity.phonewebcam.engine.video

import android.graphics.Bitmap
import android.graphics.Color
import android.media.Image
import android.media.MediaCodec
import android.media.MediaCodecList
import android.media.MediaFormat
import io.github.ichpity.phonewebcam.engine.picture.waitUntil
import io.github.ichpity.phonewebcam.protocol.PictureSize
import io.github.ichpity.phonewebcam.protocol.VideoFrame
import java.nio.ByteBuffer
import kotlin.math.roundToInt

/** Decodes what the phone sends, like a PC would. */
internal class VideoDecoder(private val size: PictureSize) : AutoCloseable {
    // The decoder of the system itself, because those of the devices accept different things.
    private val codec = MediaCodec.createByCodecName(
        MediaCodecList(MediaCodecList.REGULAR_CODECS).codecInfos.first {
            !it.isEncoder && MediaFormat.MIMETYPE_VIDEO_AVC in it.supportedTypes && (it.name.startsWith("c2.android.") || it.name.startsWith("OMX.google."))
        }.name,
    ).apply {
        configure(MediaFormat.createVideoFormat(MediaFormat.MIMETYPE_VIDEO_AVC, size.width, size.height), null, null, 0)
        start()
    }

    /** Decodes a whole stream. Returns the capture times of all pictures that come out, and the last picture. */
    fun decode(frames: List<VideoFrame>): Pair<List<Long>, Bitmap> {
        val left = ArrayDeque(frames)
        val times = mutableListOf<Long>()
        var last: Bitmap? = null
        var isComplete = false
        val info = MediaCodec.BufferInfo()
        waitUntil("everything is decoded", timeoutMs = 60_000) {
            val input = if (isComplete) -1 else codec.dequeueInputBuffer(0)
            if (input >= 0) {
                val frame = left.removeFirstOrNull()
                if (frame != null) codec.getInputBuffer(input)!!.put(frame.data)
                isComplete = frame == null
                codec.queueInputBuffer(
                    input, 0, frame?.data?.size ?: 0, frame?.captureTime ?: 0, if (isComplete) MediaCodec.BUFFER_FLAG_END_OF_STREAM else 0,
                )
            }
            val output = codec.dequeueOutputBuffer(info, 1000)
            if (output >= 0) {
                if (info.size > 0) times += info.presentationTimeUs
                if (info.size > 0 && times.size == frames.size) last = codec.getOutputImage(output)!!.use(::read)
                codec.releaseOutputBuffer(output, false)
            }
            output >= 0 && info.flags and MediaCodec.BUFFER_FLAG_END_OF_STREAM != 0
        }
        return times to checkNotNull(last) { "Only ${times.size} of ${frames.size} pictures came out" }
    }

    /** Converts BT.709 limited to RGB. */
    private fun read(image: Image): Bitmap {
        val left = image.cropRect.left
        val top = image.cropRect.top
        val planes = image.planes.map { Triple(it.buffer, it.rowStride, it.pixelStride) }
        fun sample(plane: Int, x: Int, y: Int): Int {
            val (buffer: ByteBuffer, rowStride, pixelStride) = planes[plane]
            return buffer[y * rowStride + x * pixelStride].toInt() and 0xFF
        }
        val pixels = IntArray(size.width * size.height) { index ->
            val x = left + index % size.width
            val y = top + index / size.width
            val luma = (sample(0, x, y) - 16) * 255.0 / 219
            val cb = (sample(1, x / 2, y / 2) - 128) * 255.0 / 224
            val cr = (sample(2, x / 2, y / 2) - 128) * 255.0 / 224
            fun level(value: Double) = value.roundToInt().coerceIn(0, 255)
            Color.rgb(level(luma + 1.5748 * cr), level(luma - 0.1873 * cb - 0.4681 * cr), level(luma + 1.8556 * cb))
        }
        return Bitmap.createBitmap(pixels, size.width, size.height, Bitmap.Config.ARGB_8888)
    }

    override fun close() = codec.release()
}
