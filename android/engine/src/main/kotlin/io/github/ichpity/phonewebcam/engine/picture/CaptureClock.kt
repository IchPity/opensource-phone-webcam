package io.github.ichpity.phonewebcam.engine.picture

/**
 * Brings the timestamps of camera pictures to the clock of the protocol, [android.os.SystemClock.elapsedRealtimeNanos].
 *
 * Cameras use that clock or [System.nanoTime], which stands still while the phone sleeps. Not every camera is right
 * about which one it is.
 */
internal class CaptureClock(private val saysBootTime: Boolean) {
    private var last = 0L

    /**
     * Returns a time that is higher than all before.
     *
     * @param bootTimeNs the time now on the clock of the protocol
     * @param awakeTimeNs the time now on the clock that stands still in sleep
     */
    fun captureTime(timestampNs: Long, bootTimeNs: Long, awakeTimeNs: Long): Long {
        val converted = timestampNs + (bootTimeNs - awakeTimeNs)
        val said = if (saysBootTime) timestampNs else converted
        val other = if (saysBootTime) converted else timestampNs
        val time = when {
            bootTimeNs - said in PLAUSIBLE_AGE -> said
            bootTimeNs - other in PLAUSIBLE_AGE -> other
            else -> bootTimeNs
        }
        last = maxOf(last + SMALLEST_STEP, time)
        return last
    }

    private companion object {
        val PLAUSIBLE_AGE = 0..1_000_000_000L

        /** Encoders count in microseconds. */
        const val SMALLEST_STEP = 1000
    }
}
