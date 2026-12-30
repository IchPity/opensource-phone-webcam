package io.github.ichpity.phonewebcam.engine.picture

import android.graphics.SurfaceTexture
import android.opengl.GLES11Ext
import android.opengl.GLES20
import android.os.Handler
import android.view.Surface
import io.github.ichpity.phonewebcam.protocol.Facing
import io.github.ichpity.phonewebcam.protocol.PictureSize

/** What has to be known about a camera to show its pictures the right way. */
internal data class CameraView(
    val size: PictureSize,
    val facing: Facing,
    val sensorOrientation: Int,
    /** Whether the camera uses [android.os.SystemClock.elapsedRealtimeNanos] for its timestamps. */
    val usesBootTime: Boolean,
)

/** Receives the pictures of a camera as an OpenGL texture. Belongs to the thread of the current context. */
internal class CameraInput(val view: CameraView, handler: Handler, onPicture: (CameraInput) -> Unit) : AutoCloseable {
    /** Where the raw picture lies in the texture, in texture coordinates. */
    class Area(val centerX: Float, val centerY: Float, val width: Float, val height: Float)

    val texture: Int = IntArray(1).also { GLES20.glGenTextures(1, it, 0) }[0]
    private val pictures = SurfaceTexture(texture).apply {
        setDefaultBufferSize(view.size.width, view.size.height)
        setOnFrameAvailableListener({ onPicture(this@CameraInput) }, handler)
    }

    /** Where the camera has to put its pictures. */
    val surface = Surface(pictures)

    val timestampNs: Long get() = pictures.timestamp

    init {
        bind()
        for (parameter in listOf(GLES20.GL_TEXTURE_MIN_FILTER, GLES20.GL_TEXTURE_MAG_FILTER)) {
            GLES20.glTexParameteri(GLES11Ext.GL_TEXTURE_EXTERNAL_OES, parameter, GLES20.GL_LINEAR)
        }
        for (parameter in listOf(GLES20.GL_TEXTURE_WRAP_S, GLES20.GL_TEXTURE_WRAP_T)) {
            GLES20.glTexParameteri(GLES11Ext.GL_TEXTURE_EXTERNAL_OES, parameter, GLES20.GL_CLAMP_TO_EDGE)
        }
    }

    fun bind() = GLES20.glBindTexture(GLES11Ext.GL_TEXTURE_EXTERNAL_OES, texture)

    /** Moves on to the newest picture. Returns how many older ones were left out, or null if there is nothing new. */
    fun takeNewest(): Int? {
        var taken = -1
        do {
            val previous = pictures.timestamp
            pictures.updateTexImage()
            taken++
        } while (pictures.timestamp != previous)
        return if (taken > 0) taken - 1 else null
    }

    /**
     * The transform matrix covers the valid part of the texture, but it also turns and mirrors, depending on camera and
     * system. Only its outline is used, because the picture is needed as it comes from the sensor.
     */
    fun area(): Area {
        val matrix = FloatArray(16).also(pictures::getTransformMatrix)
        val corners = listOf(0f to 0f, 1f to 0f, 0f to 1f, 1f to 1f)
        val x = corners.map { (s, t) -> matrix[0] * s + matrix[4] * t + matrix[12] }
        val y = corners.map { (s, t) -> matrix[1] * s + matrix[5] * t + matrix[13] }
        return Area((x.min() + x.max()) / 2, (y.min() + y.max()) / 2, x.max() - x.min(), y.max() - y.min())
    }

    override fun close() {
        pictures.setOnFrameAvailableListener(null)
        surface.release()
        pictures.release()
        GLES20.glDeleteTextures(1, intArrayOf(texture), 0)
    }
}
