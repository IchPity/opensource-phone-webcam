package io.github.ichpity.phonewebcam.engine.server

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import kotlin.random.Random

class LinkControlTest {

    /**
     * A link that carries [capacity] kbit/s and keeps up to [buffer] bytes where the phone cannot see them.
     *
     * @param jitter up to so many milliseconds are added to the delay, now more and now less
     */
    private class Simulation(
        private val buffer: Int,
        private val delay: Int,
        limit: Int = 6000,
        private val answersPings: Boolean = true,
        private val jitter: Int = 0,
        private val withSound: Boolean = false,
    ) {
        private class Item(val bytes: Int, val capturedAt: Long = -1, val ping: Long = -1, val soundAt: Long = -1, var left: Double = bytes.toDouble())

        val control = LinkControl(limit).apply { hasSound = withSound }
        var capacity = 50_000.0
        var extraDelay = 0
        val latencies = mutableListOf<Long>()

        /** From the end of each block of sound to its arrival. */
        val soundLatencies = mutableListOf<Long>()
        var skipped = 0
        var time = 10_000L

        private val random = Random(7)
        private val phoneQueue = ArrayDeque<Item>()
        private val soundQueue = ArrayDeque<Item>()
        private val link = ArrayDeque<Item>()
        private val pongs = ArrayDeque<Pair<Long, Long>>()
        private var videoBytes = 0L
        private var lateness = 0
        private var arrivedAt = 0L

        /** Nothing overtakes on the way. */
        private fun arrival(): Long {
            if (time % 80 == 0L && jitter > 0) lateness = random.nextInt(jitter + 1)
            arrivedAt = maxOf(arrivedAt, time + delay + lateness)
            return arrivedAt
        }

        fun run(seconds: Int, fps: Int = 30) {
            latencies.clear()
            soundLatencies.clear()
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
                if (withSound && time % 20 == 0L) {
                    while (soundQueue.isNotEmpty() && time - soundQueue.first().soundAt >= 500) soundQueue.removeFirst()
                    if (control.canTakeSound(time)) soundQueue += Item(1945, soundAt = time)
                }
                while ((soundQueue.isNotEmpty() || phoneQueue.isNotEmpty()) && link.sumOf { it.left } < buffer) {
                    val item = soundQueue.removeFirstOrNull() ?: phoneQueue.removeFirst()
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
                    val arrival = arrival()
                    if (item.capturedAt >= 0) latencies += arrival - item.capturedAt
                    if (item.soundAt >= 0) soundLatencies += arrival - item.soundAt
                    if (item.ping >= 0 && answersPings) pongs += item.ping to arrival + delay + extraDelay
                }
                while (pongs.isNotEmpty() && pongs.first().second <= time) control.onPong(pongs.removeFirst().first, time)
            }
        }

        override fun toString() =
            "worst ${latencies.max()} ms, 95 % ${percentile(0.95)} ms, median ${percentile(0.5)} ms, " +
                "${latencies.size} pictures, $skipped skipped, ${control.bitrate} kbit/s"

        fun percentile(share: Double) = percentile(latencies, share)

        fun percentile(values: List<Long>, share: Double) = values.sorted()[(values.size * share).toInt().coerceAtMost(values.size - 1)]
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

    @Test
    fun `sound stays in time with the picture on a narrow link with jitter`() {
        for (limit in listOf(3000, 6000, 9000, 14_000)) {
            val simulation = Simulation(BUFFER, delay = 5, limit = limit, jitter = 50, withSound = true)
            simulation.capacity = 10_000.0
            simulation.run(5)
            simulation.run(60)
            // The PC delays the sound by a fixed time. That has to be enough for the slowest sound, without leaving it
            // more than 125 ms behind the fastest pictures. Blocks of sound are 20 ms long.
            val worst = simulation.soundLatencies.max() + 20
            assertTrue("sound $worst ms, pictures: $simulation", worst <= simulation.percentile(0.05) + 125)
        }
    }

    @Test
    fun `on a slow link the pictures give way to the sound`() {
        for (capacity in listOf(1000.0, 1200.0, 2000.0, 4000.0)) {
            val simulation = Simulation(BUFFER, delay = 5, withSound = true)
            simulation.capacity = capacity
            simulation.run(10)
            simulation.run(30)
            assertTrue("${simulation.soundLatencies.max()} ms at $capacity", simulation.soundLatencies.max() < 250)
            assertTrue("${simulation.soundLatencies.size} at $capacity", simulation.soundLatencies.size >= 1499)
            assertTrue("$simulation", simulation.latencies.size > 200)
        }
    }

    @Test
    fun `sound that a link cannot carry does not pile up`() {
        val simulation = Simulation(BUFFER, delay = 5, withSound = true)
        simulation.capacity = 600.0
        simulation.run(10)
        simulation.run(30)
        assertTrue("${simulation.soundLatencies.max()} ms", simulation.soundLatencies.max() < 1000)
        simulation.capacity = 50_000.0
        simulation.run(1)
        simulation.run(1)
        assertTrue("${simulation.soundLatencies.max()} ms", simulation.soundLatencies.max() < 20)
    }

    @Test
    fun `the video continues when the way becomes longer while there is sound`() {
        val simulation = Simulation(BUFFER, delay = 2, withSound = true)
        simulation.run(5)
        simulation.extraDelay = 200
        simulation.run(5)
        simulation.run(5)
        assertEquals(0, simulation.skipped)
    }

    private companion object {
        /** Linux doubles the 256 KiB that the server asks for. */
        const val BUFFER = 512 * 1024
    }
}
