package io.github.ichpity.phonewebcam.engine.picture

import android.graphics.Bitmap
import android.graphics.Color
import android.graphics.PixelFormat
import android.media.Image
import android.media.ImageReader
import android.view.Surface
import io.github.ichpity.phonewebcam.protocol.PictureSize
import java.util.concurrent.CopyOnWriteArrayList

/** Takes finished pictures and makes them readable. */
internal class PictureCatcher(val size: PictureSize) : PictureSink, AutoCloseable {
    private val reader = ImageReader.newInstance(size.width, size.height, PixelFormat.RGBA_8888, 3)
    override val surface: Surface = reader.surface

    /** The capture times the stage has offered. */
    val times = CopyOnWriteArrayList<Long>()

    override fun wants(captureTimeNs: Long, missed: Int): Boolean {
        times += captureTimeNs
        return true
    }

    /** Waits for the next picture. */
    fun next(): Bitmap {
        var image: Image? = null
        waitUntil("the next picture") {
            image = reader.acquireNextImage()
            image != null
        }
        return image!!.use(::read)
    }

    private fun read(image: Image): Bitmap {
        val plane = image.planes[0]
        val bytes = ByteArray(plane.buffer.remaining()).also(plane.buffer::get)
        val pixels = IntArray(size.width * size.height) { index ->
            val offset = index / size.width * plane.rowStride + index % size.width * plane.pixelStride
            fun channel(number: Int) = bytes[offset + number].toInt() and 0xFF
            Color.argb(channel(3), channel(0), channel(1), channel(2))
        }
        return Bitmap.createBitmap(pixels, size.width, size.height, Bitmap.Config.ARGB_8888)
    }

    override fun close() = reader.close()
}
