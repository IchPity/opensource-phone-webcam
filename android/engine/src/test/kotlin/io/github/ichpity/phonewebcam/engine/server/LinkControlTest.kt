package io.github.ichpity.phonewebcam.engine.server

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import kotlin.random.Random

class LinkControlTest {

    /** A link that carries [capacity] kbit/s and keeps up to [buffer] bytes where the phone cannot see them. */
    private class Simulation(private val buffer: Int, private val delay: Int, limit: Int = 6000, private val answersPings: Boolean = true) {
        private class Item(val bytes: Int, val capturedAt: Long = -1, val ping: Long = -1, var left: Double = bytes.toDouble())

        val control = LinkControl(limit)
        var capacity = 50_000.0
        var extraDelay = 0
        val latencies = mutableListOf<Long>()
        var skipped = 0
        var time = 10_000L

        private val random = Random(7)
        private val phoneQueue = ArrayDeque<Item>()
        private val link = ArrayDeque<Item>()
        private val pongs = ArrayDeque<Pair<Long, Long>>()
        private var videoBytes = 0L

        fun run(seconds: Int, fps: Int = 30) {
            latencies.clear()
            skipped = 0
            repeat(seconds * 1000) {
                time++
                if (time % (1000 / fps) == 0L) {
                    if (control.canTakePicture(time, phoneQueue.firstOrNull { it.capturedAt >= 0 }?.capturedAt)) {
                        val bytes = control.bitrate * 1000 / 8 / fps * random.nextDouble(0.7, 1.3)
                        phoneQueue += Item(bytes.toInt(), capturedAt = time)
                    } else {
                        skipped++
                    }
                }
                control.nextPing(time, videoBytes)?.let { phoneQueue.addFirst(Item(80, ping = it)) }
                while (phoneQueue.isNotEmpty() && link.sumOf { it.left } < buffer) {
                    val item = phoneQueue.removeFirst()
                    if (item.capturedAt >= 0) videoBytes += item.bytes
                    link += item
                }
                var budget = capacity / 8
                while (budget > 0 && link.isNotEmpty()) {
                    val item = link.first()
                    val part = minOf(budget, item.left)
                    item.left -= part
                    budget -= part
                    if (item.left > 0) break
                    link.removeFirst()
                    if (item.capturedAt >= 0) latencies += time + delay - item.capturedAt
                    if (item.ping >= 0 && answersPings) pongs += item.ping to time + 2 * delay + extraDelay
                }
                while (pongs.isNotEmpty() && pongs.first().second <= time) control.onPong(pongs.removeFirst().first, time)
            }
        }

        override fun toString() =
            "worst ${latencies.max()} ms, 95 % ${percentile(0.95)} ms, median ${percentile(0.5)} ms, " +
                "${latencies.size} pictures, $skipped skipped, ${control.bitrate} kbit/s"

        fun percentile(share: Double) = latencies.sorted()[(latencies.size * share).toInt().coerceAtMost(latencies.size - 1)]
    }

    @Test
    fun `a good link gets the full bit rate and every picture`() {
        val simulation = Simulation(buffer = 100_000, delay = 3)
        simulation.run(20)
        assertEquals(6000, simulation.control.bitrate)
        assertEquals(0, simulation.skipped)
        assertTrue(simulation.latencies.max() < 20)
    }

    @Test
    fun `the bit rate goes down quickly and the delay stays low`() {
        // With the large buffer everything waits outside of the phone, like behind adb.
        for (buffer in listOf(50_000, 4_000_000)) {
            val simulation = Simulation(buffer, delay = 5)
            simulation.run(5)
            simulation.capacity = 1500.0
            simulation.run(3)
            assertTrue("$simulation", simulation.latencies.max() < 700)
            simulation.run(20)
            assertTrue("$simulation", simulation.control.bitrate in 700..1900)
            assertTrue("$simulation", simulation.percentile(0.95) < 150)
            assertTrue("$simulation", simulation.skipped < 30)
        }
    }

    @Test
    fun `the bit rate comes back slowly after the link has recovered`() {
        val simulation = Simulation(buffer = 50_000, delay = 5)
        simulation.capacity = 1500.0
        simulation.run(15)
        val low = simulation.control.bitrate
        simulation.capacity = 50_000.0
        simulation.run(5)
        assertTrue(simulation.control.bitrate < low * 1.6)
        simulation.run(40)
        assertEquals(6000, simulation.control.bitrate)
        assertEquals(0, simulation.skipped)
    }

    @Test
    fun `a very slow link shows fewer pictures instead of old ones`() {
        val simulation = Simulation(buffer = 50_000, delay = 5)
        simulation.capacity = 200.0
        simulation.run(10)
        simulation.run(20)
        assertTrue("$simulation", simulation.percentile(0.95) < 400)
        assertTrue("$simulation", simulation.latencies.size > 200)
    }

    @Test
    fun `the video continues when the way to the PC becomes longer`() {
        val simulation = Simulation(buffer = 50_000, delay = 2)
        simulation.run(5)
        simulation.extraDelay = 200
        simulation.run(3)
        simulation.run(5)
        assertEquals(0, simulation.skipped)
    }

    @Test
    fun `a short interruption costs little`() {
        val simulation = Simulation(buffer = 50_000, delay = 5)
        simulation.run(5)
        simulation.capacity = 0.0
        simulation.run(1)
        simulation.capacity = 50_000.0
        simulation.run(1)
        assertTrue("$simulation", simulation.skipped < 5)
        simulation.run(1)
        assertEquals(0, simulation.skipped)
        assertTrue(simulation.latencies.max() < 50)
    }

    @Test
    fun `a PC that does not answer pings still gets video`() {
        val simulation = Simulation(buffer = 50_000, delay = 5, answersPings = false)
        simulation.run(10)
        assertEquals(0, simulation.skipped)
        assertEquals(6000, simulation.control.bitrate)
    }

    @Test
    fun `a new limit counts at once, but does not hide congestion`() {
        val control = LinkControl(6000)
        control.limit = 10_000
        assertEquals(10_000, control.bitrate)
        assertFalse(control.canTakePicture(now = 5000, queuedSince = 4000))
        val lowered = control.bitrate
        assertTrue(lowered < 10_000)
        control.limit = 20_000
        assertEquals(lowered, control.bitrate)
        control.limit = 1000
        assertEquals(1000, control.bitrate)
    }
}
