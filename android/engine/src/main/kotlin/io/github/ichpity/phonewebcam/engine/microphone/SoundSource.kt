package io.github.ichpity.phonewebcam.engine.microphone

import io.github.ichpity.phonewebcam.protocol.Facing
import java.io.IOException

/** Something that delivers sound as it happens: 48,000 samples per second, mono. Used by one thread. */
internal interface SoundSource : AutoCloseable {
    /** Android delivers silence instead of the sound, for example during a phone call. */
    val isSilenced: Boolean

    /**
     * Waits until the array is full.
     *
     * @throws IOException if there will be no more sound
     */
    fun read(samples: ShortArray)

    /** Returns null if the system does not know it. */
    fun stamp(): SoundStamp?

    /** Prefers what happens on this side of the phone, if it can. */
    fun turnTo(side: Facing)
}
