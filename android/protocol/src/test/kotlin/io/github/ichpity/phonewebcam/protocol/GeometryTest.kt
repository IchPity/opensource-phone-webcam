package io.github.ichpity.phonewebcam.protocol

import kotlinx.serialization.json.int
import kotlinx.serialization.json.jsonPrimitive
import org.junit.Assert.assertEquals
import org.junit.Test

class GeometryTest {
    private val vectors = testVectors("geometry")

    @Test
    fun `angles are measured as in the vectors`() {
        for (case in vectors.objects("measuredAngle")) {
            val (x, y, z) = listOf("x", "y", "z").map(case::number)
            assertEquals(0.0, shortestTurn(case.number("angle"), measuredAngle(x, y)), 0.06)
            assertEquals(case.number("inPlaneShare"), inPlaneShare(x, y, z), 0.0001)
        }
    }

    @Test
    fun `the picture is turned as in the vectors`() {
        for (case in vectors.objects("rotation")) {
            val facing = Facing.valueOf(case.text("facing").uppercase())
            val rotation = pictureRotation(facing, case.int("sensorOrientation"), case.number("angle"), case.number("tilt"))
            assertEquals(case.toString(), case.number("rotation"), rotation, 0.0001)
        }
    }

    @Test
    fun `the picture is scaled as in the vectors`() {
        for (case in vectors.objects("scale")) {
            val (camera, output) = listOf("source", "output").map { name ->
                val (width, height) = case.list(name).map { it.jsonPrimitive.int }
                PictureSize(width, height)
            }
            val rotation = case.number("rotation")
            assertEquals(case.toString(), case.number("fill"), fillScale(camera, output, rotation), 0.000001)
            assertEquals(case.toString(), case.number("fit"), fitScale(camera, output, rotation), 0.000001)
        }
    }

    @Test
    fun `angles stay below 360 degrees`() {
        assertEquals(0.0, normalizeDegrees(360.0), 0.0)
        assertEquals(0.0, normalizeDegrees(-1e-20), 0.0)
        assertEquals(350.0, normalizeDegrees(-370.0), 1e-9)
    }

    @Test
    fun `turns take the short way`() {
        assertEquals(20.0, shortestTurn(350.0, 10.0), 1e-9)
        assertEquals(-20.0, shortestTurn(10.0, 350.0), 1e-9)
        assertEquals(90.0, shortestTurn(270.0, 0.0), 1e-9)
    }

    @Test
    fun `a phone without gravity counts as flat`() {
        assertEquals(0.0, inPlaneShare(0.0, 0.0, 0.0), 0.0)
    }
}
