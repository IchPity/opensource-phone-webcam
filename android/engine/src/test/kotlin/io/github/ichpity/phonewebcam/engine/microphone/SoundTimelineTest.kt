package io.github.ichpity.phonewebcam.engine.microphone

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.util.Random
import kotlin.math.abs

class SoundTimelineTest {
    private val timeline = SoundTimeline()
    private val block = 960
    private val blockNs = 20_000_000L
    private val origin = 5_000_000_000L

    /** Places a block that was recorded at this time and fetched 12 ms after its end. */
    private fun place(taken: Long, recordedNs: Long, noiseNs: Long = 0, withStamp: Boolean = true) = timeline.place(
        block, if (withStamp) SoundStamp(taken + 5000, recordedNs + 5000 * 1_000_000_000L / 48_000 + noiseNs) else null,
        recordedNs + blockNs + 12_000_000,
    )!!

    @Test
    fun `positions go on and times are calm, whatever the clock of the system does`() {
        val random = Random(3)
        var last = 0L
        for (index in 0 until 3000) {
            val recorded = origin + index * blockNs
            val place = place(index * 960L, recorded, (random.nextGaussian() * 1_000_000).toLong())
            assertEquals(index * 960L, place.position)
            assertTrue("${place.timeNs - recorded} ns", abs(place.timeNs - recorded) < 5_000_000)
            if (index > 0) assertTrue("${place.timeNs - last} ns", abs(place.timeNs - last - blockNs) < 100_000)
            last = place.timeNs
        }
    }

    @Test
    fun `a microphone that runs a little too fast stays in time for hours`() {
        val realNs = blockNs * 0.9999
        for (index in 0 until 540_000) {
            val recorded = origin + (index * realNs).toLong()
            val place = place(index * 960L, recorded)
            assertEquals(index * 960L, place.position)
            if (index > 1000) assertTrue("${place.timeNs - recorded} ns after $index", abs(place.timeNs - recorded) < 1_000_000)
        }
    }

    @Test
    fun `missing sound leaves a gap in the positions and not in the times`() {
        repeat(100) { place(it * 960L, origin + it * blockNs) }
        // 300 ms are lost. The system only counts what was fetched, but the times show it.
        for (index in 100 until 200) {
            val recorded = origin + index * blockNs + 300_000_000
            val place = place(index * 960L, recorded)
            assertTrue("${place.position - index * 960L} samples", abs(place.position - index * 960L - 14_400) < 50)
            assertTrue(abs(place.timeNs - recorded) < 1_000_000)
        }
    }

    @Test
    fun `it works without the help of the system`() {
        for (index in 0 until 100) {
            val recorded = origin + index * blockNs
            val place = place(index * 960L, recorded, withStamp = false)
            assertEquals(index * 960L, place.position)
            assertEquals(12e6, (place.timeNs - recorded).toDouble(), 1e6)
        }
    }

    @Test
    fun `nonsense from the system is ignored`() {
        val place = timeline.place(block, SoundStamp(0, 1), origin)
        assertEquals(SoundTimeline.Place(0, origin - blockNs), place)
    }

    @Test
    fun `a microphone that delivers too much does not get ahead of the time`() {
        repeat(200) { place(it * 960L, origin + it * blockNs) }
        // From now on a block takes only 5 ms, as seen in the emulator of Android 17.
        val places = List(4000) { index ->
            val now = origin + 200 * blockNs + (index + 1) * 5_000_000L
            timeline.place(block, SoundStamp((201 + index) * 960L, now), now)?.also {
                assertTrue("${now - it.timeNs} ns old", now - it.timeNs in -45_000_000..100_000_000)
            }
        }.filterNotNull()
        assertEquals(1000.0, places.size.toDouble(), 5.0)
        places.zipWithNext { a, b -> assertEquals(a.position + 960, b.position) }
    }

    @Test
    fun `a wrong time at the beginning is corrected`() {
        val late = 100_000_000L
        timeline.place(block, null, origin + blockNs + late)
        val place = place(960, origin + blockNs)
        assertEquals(960, place.position)
        assertEquals((origin + blockNs).toDouble(), place.timeNs.toDouble(), 1e6)
    }
}
