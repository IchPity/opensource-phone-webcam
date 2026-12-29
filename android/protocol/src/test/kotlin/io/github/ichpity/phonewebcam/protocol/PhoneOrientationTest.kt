package io.github.ichpity.phonewebcam.protocol

import kotlinx.serialization.json.double
import kotlinx.serialization.json.jsonPrimitive
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import kotlin.math.abs
import kotlin.math.sin
import kotlin.random.Random

class PhoneOrientationTest {
    private val phone = PhoneOrientation()
    private var time = 5_000L

    /** Holds the phone for a while; the sensor measures every 20 milliseconds. */
    private fun hold(ms: Int, angle: (elapsed: Int) -> Double) {
        for (elapsed in 0 until ms step SAMPLE_MS) {
            val radians = Math.toRadians(angle(elapsed))
            phone.onGravity(-sin(radians) * 9.81, Math.cos(radians) * 9.81, 0.0, time)
            time += SAMPLE_MS
        }
    }

    private fun lieFlat(ms: Int) = repeat(ms / SAMPLE_MS) {
        phone.onGravity(0.3, -0.2, 9.8, time)
        time += SAMPLE_MS
    }

    private fun shown(orientation: Orientation) = phone.angleForPicture(orientation, time)

    /** The angle after the picture has finished turning. */
    private fun PhoneOrientation.settled(orientation: Orientation, time: Long): Double {
        angleForPicture(orientation, time)
        return angleForPicture(orientation, time + 1000)
    }

    @Test
    fun `auto follows the phone as in the vectors`() {
        for (sequence in testVectors("geometry").objects("auto")) {
            val phone = PhoneOrientation()
            var time = 0L
            for (step in sequence.objects("steps")) {
                val (x, y, z) = step.list("accelerometer").map { it.jsonPrimitive.double }
                repeat(step.int("ms") / SAMPLE_MS) {
                    phone.onGravity(x, y, z, time)
                    time += SAMPLE_MS
                }
                val expected = Position.valueOf(step.text("expect").uppercase())
                assertEquals("${sequence.text("name")}: $step", expected.angle, phone.settled(Orientation.AUTO, time))
            }
        }
    }

    @Test
    fun `the first measurement counts at once`() {
        assertEquals(PhoneOrientation.Reading(Position.UNKNOWN, null), phone.reading)
        assertEquals(0.0, shown(Orientation.AUTO), 0.0)
        hold(SAMPLE_MS) { 265.0 }
        assertEquals(PhoneOrientation.Reading(Position.LEFT, 265.0), phone.reading)
        assertEquals(270.0, shown(Orientation.AUTO), 0.0)
    }

    @Test
    fun `a flat phone is reported as flat and keeps its angle`() {
        hold(1000) { 100.0 }
        shown(Orientation.LEVEL)
        lieFlat(2000)
        assertEquals(PhoneOrientation.Reading(Position.FLAT, null), phone.reading)
        assertEquals(100.0, shown(Orientation.LEVEL), 0.5)
        assertEquals(90.0, phone.settled(Orientation.AUTO, time), 0.0)
    }

    @Test
    fun `fixed positions ignore the sensor`() {
        hold(1000) { 200.0 }
        val angles = listOf(Orientation.UP, Orientation.RIGHT, Orientation.DOWN, Orientation.LEFT)
            .map { phone.settled(it, time) }
        assertEquals(listOf(0.0, 90.0, 180.0, 270.0), angles)
    }

    @Test
    fun `a new position turns the picture smoothly and the short way`() {
        hold(1000) { 0.0 }
        assertEquals(0.0, shown(Orientation.AUTO), 0.0)
        hold(320) { 270.0 }
        assertEquals(Position.LEFT, phone.reading.position)

        val angles = List(20) { shown(Orientation.AUTO).also { time += 16 } }
        assertEquals("starts without a jump", 0.0, angles.first(), 0.0)
        assertEquals("ends exactly", 270.0, angles.last(), 0.0)
        for ((before, after) in angles.zipWithNext()) {
            assertTrue("always in one direction, without jumps", shortestTurn(before, after) in -12.0..0.0)
        }
    }

    @Test
    fun `switching between level and a fixed position turns smoothly as well`() {
        hold(1000) { 30.0 }
        assertEquals(30.0, shown(Orientation.LEVEL), 0.5)
        assertEquals(30.0, shown(Orientation.UP), 0.5)
        time += 125
        assertEquals(15.0, shown(Orientation.UP), 0.5)
        time += 125
        assertEquals(0.0, shown(Orientation.UP), 0.0)
    }

    @Test
    fun `level stands still while the phone rests`() {
        val noise = Random(1)
        hold(3000) { 12.0 + noise.nextDouble(-0.5, 0.5) }
        val angles = List(500) {
            hold(SAMPLE_MS) { 12.0 + noise.nextDouble(-0.5, 0.5) }
            shown(Orientation.LEVEL)
        }
        assertEquals(12.0, angles.average(), 0.3)
        assertTrue("moved by ${angles.max() - angles.min()}", angles.max() - angles.min() < 0.1)
    }

    @Test
    fun `level takes most of the tremble out of the picture`() {
        fun angle(ms: Int) = 3 * sin(ms / 1000.0 * 4)
        hold(1000, ::angle)
        for (elapsed in 1000 until 5000 step SAMPLE_MS) {
            hold(SAMPLE_MS) { angle(elapsed) }
            assertEquals(0.0, shortestTurn(angle(elapsed), shown(Orientation.LEVEL)), 1.2)
        }
    }

    @Test
    fun `level follows a moving phone without a visible delay and across zero`() {
        // From 80 degrees through zero to 280 degrees and back, as fast as a hand turns a phone.
        fun angle(ms: Int) = 80 * sin(ms / 1000.0 * 3 + Math.PI / 2)
        hold(1000) { angle(0) }
        for (elapsed in 0 until 4000 step SAMPLE_MS) {
            hold(SAMPLE_MS) { angle(elapsed) }
            val late = abs(shortestTurn(angle(elapsed), shown(Orientation.LEVEL)))
            assertTrue("$late degrees behind", late < 5)
        }
    }

    @Test
    fun `level turns smoothly when a flat phone is picked up`() {
        hold(1000) { 0.0 }
        shown(Orientation.LEVEL)
        lieFlat(3000)
        hold(SAMPLE_MS) { 90.0 }
        val first = shown(Orientation.LEVEL)
        assertTrue("jumped to $first", first < 15)
        hold(500) { 90.0 }
        assertEquals(90.0, shown(Orientation.LEVEL), 0.5)
    }

    @Test
    fun `measurements out of order do no harm`() {
        hold(1000) { 45.0 }
        phone.onGravity(9.81, 0.0, 0.0, time - 500)
        phone.onGravity(Double.NaN, 0.0, 0.0, time)
        assertNull(phone.reading.angle)
        hold(1000) { 45.0 }
        assertEquals(45.0, shown(Orientation.LEVEL), 0.5)
    }

    private companion object {
        const val SAMPLE_MS = 20
    }
}
