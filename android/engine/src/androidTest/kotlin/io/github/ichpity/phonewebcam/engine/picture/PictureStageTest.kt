package io.github.ichpity.phonewebcam.engine.picture

import android.graphics.Bitmap
import android.graphics.Color
import android.os.SystemClock
import androidx.test.ext.junit.runners.AndroidJUnit4
import io.github.ichpity.phonewebcam.protocol.Facing
import io.github.ichpity.phonewebcam.protocol.Framing
import io.github.ichpity.phonewebcam.protocol.Orientation
import io.github.ichpity.phonewebcam.protocol.PhoneOrientation
import io.github.ichpity.phonewebcam.protocol.PictureSize
import io.github.ichpity.phonewebcam.protocol.fillScale
import io.github.ichpity.phonewebcam.protocol.fitScale
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Assert.fail
import org.junit.Test
import org.junit.runner.RunWith
import kotlin.math.abs

/** Sends pictures through the real OpenGL stage and looks at what comes out, pixel by pixel. */
@RunWith(AndroidJUnit4::class)
class PictureStageTest {
    private val camera = PictureSize(640, 480)
    private val output = PictureSize(320, 180)
    private val scene = TestScene(camera)
    private val phone = PhoneOrientation()
    private val stage = PictureStage(phone, onPicture = {})
    private val opened = mutableListOf<Setup>()

    private inner class Setup(facing: Facing, sensorOrientation: Int, size: PictureSize = camera) {
        val input = stage.openInput(CameraView(size, facing, sensorOrientation, usesBootTime = false))
        val catcher = PictureCatcher(output)

        init {
            stage.setSink(catcher)
            opened += this
        }

        fun close() {
            stage.removeSink(catcher)
            stage.closeInput(input)
            catcher.close()
            opened -= this
        }

        fun show(look: Look, picture: Bitmap): Bitmap {
            stage.look = look
            input.surface.deliver(picture)
            return catcher.next()
        }
    }

    @After
    fun close() = opened.toList().forEach(Setup::close)

    /**
     * Compares the whole picture with the upright scene.
     *
     * @param rotation from the raw camera picture to the finished one
     */
    private fun check(what: String, result: Bitmap, look: Look, rotation: Double) {
        val scale = if (look.framing == Framing.FILL) fillScale(camera, look.output, rotation) else fitScale(camera, look.output, rotation)
        val backgroundScale = fillScale(camera, look.output, rotation)

        fun expected(x: Int, y: Int): Int? {
            val place = centered(x, y, look.output).let { if (look.mirror) it.copy(x = -it.x) else it }
            val upright = place.turned(-look.tilt)
            val raw = place.turned(-rotation)
            val distance = maxOf(abs(raw.x) / scale - camera.width / 2, abs(raw.y) / scale - camera.height / 2) * scale
            fun colorAt(scale: Double) = scene.colorAt(Place(upright.x / scale, upright.y / scale))
            // Colors mix where the picture ends and where the marked quarter begins.
            val mixed = if (distance > 0 && look.framing == Framing.BLUR) 45 else 2
            return when {
                abs(distance) < 2 || abs(upright.x) < mixed || abs(upright.y) < mixed -> null
                distance < 0 -> colorAt(scale)
                look.framing == Framing.FIT -> Color.BLACK
                else -> colorAt(backgroundScale).let {
                    Color.rgb((Color.red(it) * 0.6).toInt(), (Color.green(it) * 0.6).toInt(), (Color.blue(it) * 0.6).toInt())
                }
            }
        }
        for (y in 0 until look.output.height step 3) for (x in 0 until look.output.width step 3) {
            val wanted = expected(x, y) ?: continue
            val difference = differenceBetween(wanted, result.getPixel(x, y))
            if (difference > 8) {
                fail("$what: at $x, $y ${Integer.toHexString(result.getPixel(x, y))} instead of ${Integer.toHexString(wanted)}")
            }
        }
    }

    @Test
    fun picturesAreUprightInEveryPosition() {
        // The sensor orientation S, and the rotation R that the positions up, right, down and left need.
        val cases = listOf(
            Triple(Facing.BACK, 90, listOf(90, 180, 270, 0)),
            Triple(Facing.BACK, 270, listOf(270, 0, 90, 180)),
            Triple(Facing.BACK, 0, listOf(0, 90, 180, 270)),
            Triple(Facing.FRONT, 270, listOf(270, 180, 90, 0)),
            Triple(Facing.FRONT, 90, listOf(90, 0, 270, 180)),
        )
        val positions = listOf(Orientation.UP, Orientation.RIGHT, Orientation.DOWN, Orientation.LEFT)
        for ((facing, sensorOrientation, rotations) in cases) for ((position, rotation) in positions zip rotations) {
            val picture = scene.photograph(rotation.toDouble())
            Setup(facing, sensorOrientation).run {
                val looks = listOf(
                    Look(output, position, tilt = 0.0, Framing.FILL, mirror = false),
                    Look(output, position, tilt = -45.0, Framing.FILL, mirror = true),
                    Look(output, position, tilt = 0.0, Framing.FIT, mirror = true),
                    Look(output, position, tilt = 12.0, Framing.FIT, mirror = false),
                    Look(output, position, tilt = 0.0, Framing.BLUR, mirror = false),
                    Look(output, position, tilt = 12.0, Framing.BLUR, mirror = true),
                )
                waitUntil("the picture has turned") {
                    show(looks.first(), picture)
                    stage.rotation == rotation.toDouble()
                }
                for (look in looks) check("$facing $sensorOrientation $look", show(look, picture), look, rotation + look.tilt)
                close()
            }
        }
    }

    @Test
    fun thePreviewShowsTheSamePictureWithoutDistortingIt() {
        val setup = Setup(Facing.BACK, 90)
        val look = Look(output, Orientation.RIGHT, tilt = 5.0, Framing.BLUR)
        val picture = scene.photograph(180.0)
        PictureCatcher(output).use { same ->
            stage.attachPreview(same.surface)
            val sent = setup.show(look, picture)
            assertTrue(sent.sameAs(same.next()))
            stage.detachPreview(same.surface)
        }
        // Higher than the picture, so there have to be black bars above and below it.
        PictureCatcher(PictureSize(320, 240)).use { high ->
            stage.attachPreview(high.surface)
            val sent = setup.show(look, picture)
            val shown = high.next()
            for (y in 0 until 240 step 7) for (x in 0 until 320 step 7) {
                val expected = if (y in 30 until 210) sent.getPixel(x, y - 30) else Color.BLACK
                assertTrue("at $x, $y", differenceBetween(expected, shown.getPixel(x, y)) <= 1)
            }
            stage.detachPreview(high.surface)
        }
        // Without a preview everything goes on.
        setup.show(look, picture)
    }

    @Test
    fun finePatternsTurnIntoAnEvenGray() {
        // Every other pixel is white. Pictures that are only made smaller without care would show stripes or flicker.
        val large = PictureSize(960, 720)
        val pattern = Bitmap.createBitmap(
            IntArray(large.width * large.height) { if ((it % large.width + it / large.width) % 2 == 0) Color.WHITE else Color.BLACK },
            large.width, large.height, Bitmap.Config.ARGB_8888,
        )
        val setup = Setup(Facing.BACK, 90, large)
        for ((tilt, rest) in listOf(0.0 to 15, 7.0 to 20, 45.0 to 25)) {
            val result = setup.show(Look(output, Orientation.LEFT, tilt), pattern)
            for (y in 10 until 170) for (x in 10 until 310) {
                val level = Color.green(result.getPixel(x, y))
                assertTrue("tilt $tilt: $level at $x, $y", abs(level - 128) <= rest)
            }
        }
    }

    @Test
    fun theOrientationFollowsTheSensor() {
        val setup = Setup(Facing.BACK, 90)
        fun hold(x: Double, y: Double) = phone.onGravity(x, y, 0.0, SystemClock.elapsedRealtime())
        val look = Look(output, Orientation.AUTO)
        hold(0.0, 9.81)
        check("upright", setup.show(look, scene.photograph(90.0)), look, 90.0)

        // On its left side, the top edge points to the left.
        val picture = scene.photograph(0.0)
        waitUntil("the picture has turned") {
            hold(9.81, 0.0)
            setup.show(look, picture)
            stage.rotation == 0.0
        }
        check("on its side", setup.show(look, picture), look, 0.0)
    }

    @Test
    fun theNewestPictureIsShownInTheEnd() {
        val setup = Setup(Facing.BACK, 0)
        val plain = listOf(Color.RED, Color.GREEN, Color.BLUE).map { color ->
            Bitmap.createBitmap(camera.width, camera.height, Bitmap.Config.ARGB_8888).apply { eraseColor(color) }
        }
        val catcher = setup.catcher
        plain.forEach { setup.input.surface.deliver(it) }
        var last = 0
        while (last != Color.BLUE) last = catcher.next().getPixel(100, 100)
        assertEquals("capture times grow", catcher.times.sorted().distinct(), catcher.times.toList())
    }
}
