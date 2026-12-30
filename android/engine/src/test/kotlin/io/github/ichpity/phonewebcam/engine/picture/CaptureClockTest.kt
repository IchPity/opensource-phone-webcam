package io.github.ichpity.phonewebcam.engine.picture

import org.junit.Assert.assertEquals
import org.junit.Test

class CaptureClockTest {
    private val ms = 1_000_000L

    /** The phone has slept for one hour, and the picture was taken 40 ms ago. */
    private val bootTime = 5_000_000 * ms
    private val awakeTime = bootTime - 3_600_000 * ms
    private val captured = bootTime - 40 * ms

    @Test
    fun `both clocks lead to the same capture time`() {
        assertEquals(captured, CaptureClock(saysBootTime = true).captureTime(bootTime - 40 * ms, bootTime, awakeTime))
        assertEquals(captured, CaptureClock(saysBootTime = false).captureTime(awakeTime - 40 * ms, bootTime, awakeTime))
    }

    @Test
    fun `a camera that names the wrong clock is seen through`() {
        assertEquals(captured, CaptureClock(saysBootTime = true).captureTime(awakeTime - 40 * ms, bootTime, awakeTime))
        assertEquals(captured, CaptureClock(saysBootTime = false).captureTime(bootTime - 40 * ms, bootTime, awakeTime))
    }

    @Test
    fun `without a usable timestamp the arrival counts`() {
        assertEquals(bootTime, CaptureClock(saysBootTime = true).captureTime(0, bootTime, awakeTime))
        assertEquals(bootTime, CaptureClock(saysBootTime = false).captureTime(Long.MAX_VALUE / 2, bootTime, awakeTime))
    }

    @Test
    fun `times always grow by at least a microsecond`() {
        val clock = CaptureClock(saysBootTime = true)
        val first = clock.captureTime(captured, bootTime, awakeTime)
        assertEquals(first + 1000, clock.captureTime(captured, bootTime, awakeTime))
        assertEquals(first + 2000, clock.captureTime(captured - 5 * ms, bootTime, awakeTime))
        assertEquals(first + 33 * ms, clock.captureTime(captured + 33 * ms, bootTime + 33 * ms, awakeTime + 33 * ms))
    }
}
