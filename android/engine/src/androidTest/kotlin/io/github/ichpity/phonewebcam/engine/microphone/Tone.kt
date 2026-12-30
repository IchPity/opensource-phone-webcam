package io.github.ichpity.phonewebcam.engine.microphone

import android.os.SystemClock
import io.github.ichpity.phonewebcam.protocol.Facing
import kotlin.math.PI
import kotlin.math.sin

/** A made-up microphone that hears a tone, in the time a real one would need. */
internal class Tone : SoundSource {
    private val startNs = SystemClock.elapsedRealtimeNanos()
    private var taken = 0L

    override val isSilenced = false

    private fun timeOf(sample: Long) = startNs + sample * 1_000_000_000 / SAMPLE_RATE

    override fun read(samples: ShortArray) {
        samples(taken, samples.size).forEachIndexed { index, sample -> samples[index] = sample }
        taken += samples.size
        SystemClock.sleep(maxOf(0, (timeOf(taken) - SystemClock.elapsedRealtimeNanos()) / 1_000_000 + 1))
    }

    override fun stamp() = SoundStamp(taken, timeOf(taken))

    override fun turnTo(side: Facing) = Unit

    override fun close() = Unit

    companion object {
        fun samples(position: Long, count: Int) = List(count) { index ->
            (sin(2 * PI * 440 * (position + index) / SAMPLE_RATE) * Short.MAX_VALUE / 2).toInt().toShort()
        }
    }
}
