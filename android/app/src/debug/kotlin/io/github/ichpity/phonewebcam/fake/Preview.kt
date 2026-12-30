package io.github.ichpity.phonewebcam.fake

import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.RectF
import android.view.Surface
import androidx.core.graphics.createBitmap
import androidx.core.graphics.withSave
import io.github.ichpity.phonewebcam.engine.EngineState
import io.github.ichpity.phonewebcam.protocol.Facing
import io.github.ichpity.phonewebcam.protocol.Framing
import io.github.ichpity.phonewebcam.protocol.Orientation
import io.github.ichpity.phonewebcam.protocol.PictureSize
import io.github.ichpity.phonewebcam.protocol.angle
import io.github.ichpity.phonewebcam.protocol.fillScale
import io.github.ichpity.phonewebcam.protocol.fitScale
import io.github.ichpity.phonewebcam.protocol.pictureRotation
import io.github.ichpity.phonewebcam.ui.position

/** Draws a room with a person the way a real camera would see it, with all the settings of the picture. */
class Preview(private val surface: Surface, private val width: Int, private val height: Int) {
    fun draw(state: EngineState) {
        if (!surface.isValid || width == 0 || height == 0) return
        val canvas = surface.lockHardwareCanvas()
        try {
            canvas.drawColor(Color.BLACK)
            if (state.cameraActive && state.problem == null) canvas.drawPicture(state)
        } finally {
            surface.unlockCanvasAndPost(canvas)
        }
    }

    private fun Canvas.drawPicture(state: EngineState) {
        val settings = state.settings
        val facing = state.cameras.find { it.id == settings.camera }?.facing ?: Facing.BACK
        val sensorOrientation = if (facing == Facing.FRONT) 270 else 90
        val real = state.angle ?: state.position.angle ?: 0.0
        val followed = when (settings.orientation) {
            Orientation.AUTO -> state.position.angle ?: 0.0
            Orientation.LEVEL -> real
            else -> settings.orientation.position?.angle ?: 0.0
        }
        val sceneInCamera = -pictureRotation(facing, sensorOrientation, real, 0.0)
        val rotation = pictureRotation(facing, sensorOrientation, followed, settings.tilt)
        val output = PictureSize(width, height)

        fun Canvas.camera(scale: Double) = withSave {
            translate(width / 2f, height / 2f)
            if (settings.mirror) scale(-1f, 1f)
            rotate(rotation.toFloat())
            scale(scale.toFloat(), scale.toFloat())
            clipRect(-CAMERA.width / 2f, -CAMERA.height / 2f, CAMERA.width / 2f, CAMERA.height / 2f)
            rotate(sceneInCamera.toFloat())
            scale(settings.zoom.toFloat() * CAMERA.height, settings.zoom.toFloat() * CAMERA.height)
            drawRoom()
        }

        if (settings.framing == Framing.FILL) {
            camera(fillScale(CAMERA, output, rotation))
        } else {
            if (settings.framing == Framing.BLUR) {
                val blurred = blurred { camera(fillScale(CAMERA, output, rotation)) }
                val everything = RectF(0f, 0f, width.toFloat(), height.toFloat())
                drawBitmap(blurred, null, everything, Paint(Paint.FILTER_BITMAP_FLAG))
                drawColor(0x40000000)
            }
            camera(fitScale(CAMERA, output, rotation))
        }
        val light = settings.exposure / 4
        drawColor(if (light > 0) Color.argb(light.toFloat(), 1f, 1f, 1f) else Color.argb(-light.toFloat(), 0f, 0f, 0f))
    }

    /** Enlarging a tiny picture is the simplest way to blur it. */
    private fun blurred(draw: Canvas.() -> Unit): Bitmap {
        val small = createBitmap(24, 14)
        Canvas(small).apply {
            scale(small.width / width.toFloat(), small.height / height.toFloat())
            draw()
        }
        return small
    }

    private companion object {
        val CAMERA = PictureSize(1280, 720)
    }
}

private fun paint(color: Long) = Paint(Paint.ANTI_ALIAS_FLAG).also { it.color = color.toInt() }

private val wall = paint(0xFFD9DED8)
private val floor = paint(0xFFA98C6D)
private val frame = paint(0xFFF7F5EF)
private val sky = paint(0xFFA9D3E6)
private val wood = paint(0xFF8A6A4B)
private val leaves = paint(0xFF4E8A5B)
private val hair = paint(0xFF4A3428)
private val skin = paint(0xFFE8B792)
private val pullover = paint(0xFFC9583E)
private val books = listOf(paint(0xFF2F6F7E), paint(0xFFD9A441), paint(0xFF7A4B63), paint(0xFFEDE6D6))

/** A room around (0, 0) in which 1 is the short side of the camera picture. Shelf and window show what is level. */
private fun Canvas.drawRoom() {
    drawRect(-2f, -2f, 2f, 2f, wall)
    drawRect(-2f, 0.62f, 2f, 2f, floor)

    drawRect(-0.86f, -0.62f, -0.4f, 0.02f, frame)
    drawRect(-0.83f, -0.59f, -0.645f, -0.01f, sky)
    drawRect(-0.615f, -0.59f, -0.43f, -0.01f, sky)

    drawRect(0.36f, -0.3f, 0.86f, -0.27f, wood)
    books.plus(books).forEachIndexed { i, paint ->
        val left = 0.4f + i * 0.05f
        drawRect(left, -0.3f - 0.15f - 0.02f * (i % 3), left + 0.042f, -0.3f, paint)
    }

    drawRect(0.6f, 0.44f, 0.76f, 0.62f, frame)
    for (degrees in -60..60 step 30) {
        withSave {
            rotate(degrees.toFloat(), 0.68f, 0.44f)
            drawOval(0.65f, 0.16f, 0.71f, 0.44f, leaves)
        }
    }

    drawRoundRect(-0.27f, 0.13f, 0.27f, 1.2f, 0.17f, 0.17f, pullover)
    drawRoundRect(-0.055f, 0f, 0.055f, 0.19f, 0.05f, 0.05f, skin)
    drawOval(-0.135f, -0.225f, 0.135f, 0.09f, hair)
    drawOval(-0.11f, -0.16f, 0.11f, 0.1f, skin)
    drawCircle(-0.042f, -0.035f, 0.011f, hair)
    drawCircle(0.042f, -0.035f, 0.011f, hair)
    drawArc(-0.045f, -0.01f, 0.045f, 0.055f, 20f, 140f, false, smile)
}

private val smile = Paint(hair).apply {
    style = Paint.Style.STROKE
    strokeWidth = 0.009f
    strokeCap = Paint.Cap.ROUND
}
