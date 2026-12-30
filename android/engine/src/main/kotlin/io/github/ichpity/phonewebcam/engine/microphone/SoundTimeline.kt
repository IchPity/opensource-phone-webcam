package io.github.ichpity.phonewebcam.engine.microphone

internal const val SAMPLE_RATE = 48_000
private const val SAMPLE_NS = 1_000_000_000.0 / SAMPLE_RATE

/** Tells when a sample was recorded: the one with this [number], counted from the start, at [timeNs]. */
internal class SoundStamp(val number: Long, val timeNs: Long)

/**
 * Works out position and capture time of the recorded sound, on the clock of the protocol.
 *
 * The times of the system jump a little from one call to the next, which nobody must hear. When the phone was too busy
 * to fetch the sound in time, some of it is missing without any notice, which shows in the times. And a microphone that
 * delivers more sound than time has passed must not fill up the PC.
 */
internal class SoundTimeline {
    /** @property position of the first sample, with the missing ones counted */
    data class Place(val position: Long, val timeNs: Long)

    private var taken = 0L
    private var missing = 0L

    /** The time of position 0. */
    private var start: Double? = null
    private var startSetNs = 0L

    /**
     * Has to be called for the recorded blocks in the order in which they come.
     *
     * @param stamp what the system says, null if it does not know
     * @return null if there is too much sound, and this block has to be left out
     */
    fun place(samples: Int, stamp: SoundStamp?, nowNs: Long): Place? {
        val latest = nowNs - samples * SAMPLE_NS
        val measured = stamp?.let { it.timeNs + (taken - it.number) * SAMPLE_NS }?.takeIf { latest - it in PLAUSIBLE_AGE } ?: latest
        fun startFor(position: Long) = measured - position * SAMPLE_NS

        val before = start ?: startFor(taken).also { startSetNs = nowNs }
        val late = startFor(taken + missing) - before
        val isEarly = late < -GAP_NS
        // At the beginning, the system can still be wrong about the time.
        val isSettled = nowNs - startSetNs > SETTLED_NS
        if (isEarly && isSettled) {
            taken += samples
            missing -= samples
            return null
        }
        if (late > GAP_NS) missing += (late / SAMPLE_NS).toLong()
        val position = taken + missing
        val error = startFor(position) - before
        // The clocks of microphone and phone do not run at exactly the same speed, so the start moves along slowly.
        val now = before + when {
            isEarly -> error
            isSettled -> (error * CORRECTION).coerceIn(-LARGEST_STEP_NS, LARGEST_STEP_NS)
            else -> error * CORRECTION
        }
        start = now
        taken += samples
        return Place(position, (now + position * SAMPLE_NS).toLong())
    }

    private companion object {
        val PLAUSIBLE_AGE = -5e6..2e9
        const val GAP_NS = 40e6
        const val SETTLED_NS = 2_000_000_000L
        const val CORRECTION = 0.02

        /** Per block. This is still far more than two clocks ever differ. */
        const val LARGEST_STEP_NS = 20e3
    }
}
