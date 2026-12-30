package io.github.ichpity.phonewebcam.engine.picture

import android.graphics.Bitmap
import android.graphics.Color
import android.os.SystemClock
import android.view.Surface
import io.github.ichpity.phonewebcam.protocol.PictureSize
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.cos
import kotlin.math.hypot
import kotlin.math.roundToInt
import kotlin.math.sin

/** A place in a picture, seen from its center: to the right and down. */
internal data class Place(val x: Double, val y: Double) {
    /** Turns clockwise around the center. */
    fun turned(degrees: Double): Place {
        val c = cos(degrees * PI / 180)
        val s = sin(degrees * PI / 180)
        return Place(x * c - y * s, x * s + y * c)
    }
}

/**
 * What stands in front of the camera in tests. Red grows to the right and green to the bottom, blue marks the quarter
 * on the top right. So every way to turn or mirror it wrongly can be seen.
 */
internal class TestScene(private val camera: PictureSize) {
    private val reach = hypot(camera.width.toDouble(), camera.height.toDouble()) / 2

    /** @param place in the upright scene, in camera pixels */
    fun colorAt(place: Place): Int = Color.rgb(
        (128 + 110 * place.x / reach).roundToInt(),
        (128 + 110 * place.y / reach).roundToInt(),
        if (place.x > 0 && place.y < 0) 220 else 40,
    )

    /** What a camera delivers whose pictures have to be turned clockwise by [rotation] to be upright. */
    fun photograph(rotation: Double): Bitmap {
        val pixels = IntArray(camera.width * camera.height) { index ->
            colorAt(centered(index % camera.width, index / camera.width, camera).turned(rotation))
        }
        return Bitmap.createBitmap(pixels, camera.width, camera.height, Bitmap.Config.ARGB_8888)
    }
}

/** The center of a pixel, seen from the center of the picture. */
internal fun centered(x: Int, y: Int, size: PictureSize) = Place(x + 0.5 - size.width / 2.0, y + 0.5 - size.height / 2.0)

/** Delivers a picture like a camera does. */
internal fun Surface.deliver(picture: Bitmap) {
    val canvas = lockCanvas(null)
    canvas.drawBitmap(picture, 0f, 0f, null)
    unlockCanvasAndPost(canvas)
}

internal fun differenceBetween(a: Int, b: Int): Int = maxOf(
    abs(Color.red(a) - Color.red(b)),
    abs(Color.green(a) - Color.green(b)),
    abs(Color.blue(a) - Color.blue(b)),
)

internal fun waitUntil(what: String, timeoutMs: Long = 10_000, condition: () -> Boolean) {
    val end = SystemClock.elapsedRealtime() + timeoutMs
    while (!condition()) {
        check(SystemClock.elapsedRealtime() < end) {
            val waiting = Thread.getAllStackTraces().filterKeys { it.name in setOf("picture", "encoder", "camera", "engine") }
            "Timeout: $what\n" + waiting.entries.joinToString("\n") { (thread, stack) -> "${thread.name}: ${stack.take(8).joinToString(" < ")}" }
        }
        Thread.sleep(2)
    }
}
