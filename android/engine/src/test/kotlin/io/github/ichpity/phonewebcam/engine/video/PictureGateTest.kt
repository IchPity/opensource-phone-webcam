package io.github.ichpity.phonewebcam.engine.video

import io.github.ichpity.phonewebcam.protocol.PictureSize
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.nio.ByteBuffer
import java.util.Random

class PictureGateTest {
    /** Lets ten seconds of pictures through and returns the pauses between them in milliseconds. */
    private fun pauses(cameraFps: Double, maxFps: Int): List<Double> {
        val limit = RateLimit()
        val random = Random(1)
        val times = (0 until (cameraFps * 10).toInt()).map { ((it / cameraFps + random.nextGaussian() * 0.001) * 1e9).toLong() }
        return times.filter { limit.allows(it, maxFps) }.zipWithNext { a, b -> (b - a) / 1e6 }
    }

    @Test
    fun `a lower rate is spread evenly`() {
        pauses(30.0, 15).let {
            assertEquals(150.0, it.size.toDouble(), 2.0)
            assertTrue(it.all { pause -> pause in 59.0..74.0 })
        }
        pauses(60.0, 30).let {
            assertEquals(300.0, it.size.toDouble(), 3.0)
            assertTrue(it.all { pause -> pause in 27.0..40.0 })
        }
        pauses(30.0, 24).let {
            assertEquals(240.0, it.size.toDouble(), 3.0)
            assertTrue(it.all { pause -> pause in 27.0..74.0 })
        }
    }

    @Test
    fun `after a pause pictures come at the normal rate again`() {
        val limit = RateLimit()
        assertTrue(limit.allows(0, 15))
        val later = 10_000_000_000L
        val allowed = (0 until 30).count { limit.allows(later + it * 33_333_333L, 15) }
        assertTrue("$allowed in one second", allowed in 15..16)
    }

    @Test
    fun `only two pictures wait in a fast encoder`() {
        val backlog = EncoderBacklog()
        assertTrue(backlog.hasRoom(0))
        backlog.add(1, 0)
        assertTrue(backlog.hasRoom(10))
        backlog.add(2, 10)
        assertFalse(backlog.hasRoom(20))
        backlog.remove(1, 25)
        assertTrue(backlog.hasRoom(30))
        assertFalse(backlog.isStuck)
    }

    @Test
    fun `an encoder that leaves out a picture does not lose room`() {
        val backlog = EncoderBacklog()
        backlog.add(1, 0)
        backlog.add(2, 0)
        backlog.remove(2, 10)
        backlog.add(3, 20)
        assertTrue(backlog.hasRoom(30))
    }

    @Test
    fun `an encoder that needs more pictures gets them, a dead one is noticed`() {
        val slow = EncoderBacklog()
        var next = 0L
        val depth = 4
        for (now in 0L until 10_000 step 33) {
            if (!slow.hasRoom(now)) continue
            slow.add(++next, now)
            if (next > depth) slow.remove(next - depth, now)
        }
        assertFalse(slow.isStuck)
        assertTrue("$next pictures", next > 200)

        val dead = EncoderBacklog()
        var noticedAt = 0L
        for (now in 0L until 10_000 step 33) {
            if (dead.hasRoom(now)) dead.add(now, now)
            if (dead.isStuck && noticedAt == 0L) noticedAt = now
        }
        assertTrue("noticed after $noticedAt ms", noticedAt in 1000..4000)
    }

    @Test
    fun `a slow encoder does not get more and more pictures`() {
        for (needed in listOf(100, 400, 1000)) {
            val backlog = EncoderBacklog()
            val waiting = ArrayDeque<Long>()
            var doneAt = 0L
            val ages = mutableListOf<Long>()
            for (now in 0L until 30_000) {
                if (waiting.isNotEmpty() && now >= doneAt) {
                    val time = waiting.removeFirst()
                    backlog.remove(time, now)
                    if (now > 10_000) ages += now - time
                    doneAt = now + needed
                }
                if (now % 33 == 0L && backlog.hasRoom(now)) {
                    if (waiting.isEmpty()) doneAt = now + needed
                    backlog.add(now, now)
                    waiting += now
                }
            }
            assertTrue("up to ${ages.max()} ms old with $needed ms per picture", ages.max() <= 2 * needed + 33)
            assertTrue("${ages.size} pictures with $needed ms each", ages.size >= 20_000 / needed - 1)
            assertFalse(backlog.isStuck)
        }
    }

    @Test
    fun `an encoder that was slow for a moment does not add delay for good`() {
        val backlog = EncoderBacklog()
        val waiting = ArrayDeque<Long>()
        var most = 0
        for (now in 0L until 20_000 step 33) {
            // It stands still for two seconds, and then finishes a picture whenever a new one comes.
            if (now > 2000 && waiting.isNotEmpty()) backlog.remove(waiting.removeFirst(), now)
            if (backlog.hasRoom(now)) {
                backlog.add(now, now)
                waiting += now
            }
            if (now == 1980L) assertTrue("${waiting.size} are waiting", waiting.size > 5)
            if (now > 10_000) most = maxOf(most, waiting.size)
        }
        assertEquals(2, most)
    }

    @Test
    fun `the rate is measured over the last pictures`() {
        val meter = RateMeter()
        assertEquals(0.0, meter.rate(0), 0.0)
        for (now in 0L..5000 step 40) meter.count(now)
        assertEquals(25.0, meter.rate(5010), 0.1)
        assertEquals(0.0, meter.rate(6500), 0.0)
    }

    @Test
    fun `parameter sets are found in front of the picture`() {
        fun unit(vararg types: Int) = ByteBuffer.wrap(types.flatMap { listOf(0, 0, 0, 1, it, 7, 0, 0, 3, 1) }.map(Int::toByte).toByteArray())
        assertTrue(hasParameterSets(unit(0x67, 0x68, 0x65)))
        assertTrue(hasParameterSets(unit(0x09, 0x67, 0x68, 0x65)))
        assertFalse(hasParameterSets(unit(0x65, 0x67)))
        assertFalse(hasParameterSets(unit(0x06, 0x41)))
        assertFalse(hasParameterSets(ByteBuffer.allocate(0)))
        assertTrue(hasParameterSets(ByteBuffer.wrap(byteArrayOf(9, 9, 0, 0, 1, 0x67, 1)).apply { position(2) }))
    }

    @Test
    fun `the color matrix is read from the sequence parameters`() {
        fun matrix(hex: String) = colorMatrix(ByteBuffer.wrap(hex.hexToByteArray()))
        // The encoder of Android 17 at 1280x720.
        assertEquals(1, matrix("000000016742c0298d6805005ba420202020f08846a0"))
        // High with BT.709, Baseline with BT.601, and Main with a list of reference pictures and BT.470BG.
        assertEquals(1, matrix("0000000167640029acca80780227e5ffc00040005a80808081"))
        assertEquals(6, matrix("0000000167420029e5403c0113f2ffe00020002d4040418080"))
        assertEquals(5, matrix("00000001674d0029d369201e0089f97ff000100016a02020a040"))
        // With bytes that prevent a start code.
        assertEquals(1, matrix("0000000167420029e5403c0113f2ffe0000003000d4040404080"))
        // Nothing about colors, nothing beyond the size, cut off, and something else.
        assertNull(matrix("0000000167420029e5403c0113f2ffe00020002010"))
        assertNull(matrix("0000000167640029acb403c0113f2a"))
        assertNull(matrix("0000000167420029e540"))
        assertNull(matrix("00000001674200290000000000000000000000"))
        assertNull(matrix("0000000165888400"))
    }

    @Test
    fun `larger and faster pictures get more bits`() {
        fun bitrate(width: Int, height: Int, fps: Int) = automaticBitrate(VideoFormat(PictureSize(width, height), fps))
        assertEquals(6000, bitrate(1280, 720, 30))
        assertEquals(11_022, bitrate(1920, 1080, 30))
        assertEquals(18_537, bitrate(1920, 1080, 60))
        assertTrue(bitrate(640, 360, 24) in 1500..2000)
    }
}
