package io.github.ichpity.phonewebcam.protocol

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import kotlin.math.abs
import kotlin.math.cos
import kotlin.math.sin

class PictureLayoutTest {
    private val phone = PhoneOrientation()
    private val layout = PictureLayout(phone)
    private val setup = PictureSetup(
        facing = Facing.BACK,
        sensorOrientation = 90,
        camera = PictureSize(1920, 1440),
        output = PictureSize(1280, 720),
        orientation = Orientation.AUTO,
        tilt = 0.0,
        framing = Framing.FILL,
    )
    private var time = 0L

    private fun measure(angle: Double) {
        val radians = Math.toRadians(angle)
        phone.onGravity(-sin(radians), cos(radians), 0.0, time)
        time += 20
    }

    /** The largest coordinate that a corner of one rectangle reaches in another one that is turned against it; 1 is the edge. */
    private fun reach(corners: PictureSize, inside: PictureSize, rotation: Double, scale: Double): Double {
        val radians = Math.toRadians(rotation)
        return listOf(-1, 1).maxOf { side ->
            val x = corners.width / 2.0 * scale
            val y = corners.height / 2.0 * scale * side
            maxOf(
                abs(x * cos(radians) - y * sin(radians)) / (inside.width / 2.0),
                abs(x * sin(radians) + y * cos(radians)) / (inside.height / 2.0),
            )
        }
    }

    /** At most 1 if the output shows no border. */
    private fun borders(setup: PictureSetup, rotation: Double, scale: Double) =
        reach(setup.output, setup.camera, -rotation, 1 / scale)

    /** At most 1 if the output shows the whole camera picture. */
    private fun cut(setup: PictureSetup, placement: Placement) =
        reach(setup.camera, setup.output, placement.rotation, placement.scale)

    @Test
    fun `there is never a border or a cut edge, however the phone moves`() {
        for (orientation in listOf(Orientation.AUTO, Orientation.LEVEL)) {
            for (camera in listOf(PictureSize(1920, 1440), PictureSize(1920, 1080), PictureSize(720, 1280))) {
                val fill = PictureLayout(phone)
                val blur = PictureLayout(phone)
                val setup = setup.copy(camera = camera, orientation = orientation, tilt = 7.0)
                for (step in 0..600) {
                    measure(200 * sin(step / 60.0) + 3 * sin(step / 5.0))
                    val filled = fill.place(setup, time)
                    assertTrue(borders(setup, filled.rotation, filled.scale) <= 1 + 1e-9)
                    val fitted = blur.place(setup.copy(framing = Framing.BLUR), time)
                    assertTrue(cut(setup, fitted) <= 1 + 1e-9)
                    assertTrue(borders(setup, fitted.rotation, fitted.backgroundScale!!) <= 1 + 1e-9)
                }
            }
        }
    }

    @Test
    fun `a resting phone gets exactly the scale of the specification`() {
        for (orientation in Orientation.entries) {
            for (framing in Framing.entries) {
                val setup = setup.copy(orientation = orientation, framing = framing)
                for (step in 0..300) {
                    measure(if (step < 50) step * 2.0 else 100.0)
                    layout.place(setup, time)
                }
                val placement = layout.place(setup, time)
                val fill = fillScale(setup.camera, setup.output, placement.rotation)
                val fit = fitScale(setup.camera, setup.output, placement.rotation)
                assertEquals(if (framing == Framing.FILL) fill else fit, placement.scale, 0.001)
                if (framing == Framing.BLUR) assertEquals(fill, placement.backgroundScale!!, 0.001) else assertNull(placement.backgroundScale)
            }
        }
    }

    @Test
    fun `the zoom of level does not pump while the phone trembles`() {
        val setup = setup.copy(orientation = Orientation.LEVEL)
        val scales = (0..500).map { step ->
            measure(90 + 1.5 * sin(step * 0.45) + 0.8 * sin(step * 0.17))
            layout.place(setup, time).scale
        }.drop(100)
        assertTrue("zoom moved by ${scales.max() / scales.min()}", scales.max() / scales.min() < 1.01)

        val exact = fillScale(setup.camera, setup.output, 180.0)
        repeat(200) { measure(90.0); layout.place(setup, time) }
        assertEquals(exact, layout.place(setup, time).scale, 0.005)
    }

    @Test
    fun `the zoom of level does not lag behind a large turn`() {
        val setup = setup.copy(orientation = Orientation.LEVEL)
        for (step in 0..60) {
            measure(minOf(step * 3.0, 90.0))
            val placement = layout.place(setup, time)
            assertTrue(placement.scale <= fillScale(setup.camera, setup.output, placement.rotation) * 1.081)
        }
    }

    @Test
    fun `a front camera turns the other way and tilt comes on top`() {
        repeat(20) { measure(90.0) }
        val front = setup.copy(facing = Facing.FRONT, sensorOrientation = 270, tilt = 10.0)
        assertEquals(190.0, layout.place(front, time).rotation, 1e-9)
        assertEquals(190.0, layout.place(setup.copy(tilt = 10.0), time).rotation, 1e-9)
    }
}
