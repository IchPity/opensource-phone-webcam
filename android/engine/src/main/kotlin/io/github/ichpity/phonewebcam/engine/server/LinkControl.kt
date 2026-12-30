package io.github.ichpity.phonewebcam.engine.server

import kotlin.math.max
import kotlin.math.min

/**
 * Keeps the delay of the link low. It lowers the bit rate quickly as soon as data starts to queue up, raises it slowly
 * again, and skips pictures before they are encoded while the link is behind.
 *
 * Regular pings travel along with the video. The PC answers at once, so a late answer means that data is waiting on the
 * way, even where the phone cannot see it, for example in the buffers of adb or of a router.
 *
 * Sound has a fixed bit rate and priority. Only the video gives way to it, so all bit rates and bytes mean the video.
 *
 * Times are in milliseconds, bit rates in kbit/s. Not thread-safe.
 */
internal class LinkControl(limit: Int) {
    /** What the encoder should aim for. */
    var bitrate = limit
        private set

    /** The highest allowed bit rate. */
    var limit = limit
        set(value) {
            // Without congestion so far, a new limit is reached at once.
            bitrate = if (bitrate == field) value else min(bitrate, value)
            field = value
        }

    private class Ping(val id: Long, val sentAt: Long, val bytesBefore: Long, val linkWasEmpty: Boolean)

    private class Delivery(val time: Long, val bytes: Long)

    private val pings = ArrayDeque<Ping>()
    private val deliveries = ArrayDeque<Delivery>()
    private var nextPingAt = 0L
    private var nextPingId = 0L
    private var roundTrip = 0L

    /** Round trip without any data in the way, or null before the first answer. */
    private var emptyRoundTrip: Long? = null

    /** Sound is on the way all the time, not only video. */
    var hasSound = false
        set(value) {
            field = value
            onlySoundSince = null
        }

    /** Since when no video is in the way any more, and the shortest round trip since then. */
    private var onlySoundSince: Long? = null
    private var shortestRoundTrip = 0L

    private var loweredAt = 0L
    private var raisedAt = 0L
    private var lastCongestedAt = 0L
    private var congestedBitrate = Int.MAX_VALUE

    /** Returns the id of a ping that has to be sent now, or null if it is not time yet. */
    fun nextPing(now: Long, bytesSent: Long): Long? {
        if (now < nextPingAt) return null
        nextPingAt = now + PING_INTERVAL
        while (pings.isNotEmpty() && now - pings.first().sentAt > PING_LOST) pings.removeFirst()
        val linkIsEmpty = deliveries.lastOrNull()?.bytes == bytesSent
        pings += Ping(nextPingId, now, bytesSent, linkIsEmpty)
        return nextPingId++
    }

    fun onPong(id: Long, now: Long) {
        val ping = pings.find { it.id == id } ?: return
        while (pings.first().id <= id) {
            pings.removeFirst()
            if (pings.isEmpty()) break
        }
        roundTrip = now - ping.sentAt
        val isEmpty = ping.linkWasEmpty && (!hasSound || isSoundCaughtUp(now))
        emptyRoundTrip = when {
            !isEmpty -> min(roundTrip, emptyRoundTrip ?: roundTrip)
            hasSound -> shortestRoundTrip
            else -> roundTrip
        }
        if (!ping.linkWasEmpty || isEmpty) onlySoundSince = null
        deliveries += Delivery(now, ping.bytesBefore)
        while (deliveries.size > 2 && now - deliveries.first().time > RATE_WINDOW) deliveries.removeFirst()
    }

    /** On a slow link, sound that has waited behind a picture needs a while until it is in time again. */
    private fun isSoundCaughtUp(now: Long): Boolean {
        val since = onlySoundSince
        if (since == null) onlySoundSince = now
        shortestRoundTrip = if (since == null) roundTrip else min(shortestRoundTrip, roundTrip)
        return since != null && now - since >= SOUND_CATCHES_UP
    }

    /** Whether new sound would arrive in time to be of any use. */
    fun canTakeSound(now: Long): Boolean = hiddenDelay(now) <= MAX_SOUND_DELAY

    /**
     * Has to be called for every picture. Returns whether the link can take it, and adapts [bitrate].
     *
     * @param queuedSince when the oldest packet that is still waiting on the phone was queued, null if there is none
     */
    fun canTakePicture(now: Long, queuedSince: Long?): Boolean {
        val delay = max(if (queuedSince == null) 0 else now - queuedSince, hiddenDelay(now))
        if (delay > CONGESTED) {
            lastCongestedAt = now
            if (now - loweredAt >= LOWER_INTERVAL) lower(now)
        } else if (now - lastCongestedAt >= CALM_TIME && now - raisedAt >= RAISE_INTERVAL) {
            raise(now)
        }
        return delay <= MAX_DELAY
    }

    /** How long data waits somewhere behind the phone. */
    private fun hiddenDelay(now: Long): Long {
        val empty = emptyRoundTrip ?: return 0
        val unanswered = pings.firstOrNull()?.let { now - it.sentAt } ?: 0
        return max(roundTrip, unanswered) - empty
    }

    private fun lower(now: Long) {
        congestedBitrate = bitrate
        loweredAt = now
        val target = carriedBitrate()?.let { (it * SAFETY).toInt() } ?: (bitrate * BLIND_STEP).toInt()
        bitrate = target.coerceIn((bitrate * LARGEST_STEP).toInt(), (bitrate * SMALLEST_STEP).toInt()).coerceAtLeast(min(MINIMUM, limit))
    }

    private fun raise(now: Long) {
        raisedAt = now
        // Slowly past the point where it went wrong before, faster everywhere else.
        val step = if (bitrate in (congestedBitrate * 0.8).toInt()..(congestedBitrate * 1.1).toInt()) 1.01 else 1.04
        bitrate = min((bitrate * step).toInt() + 1, limit)
    }

    /** What the link has carried recently, null if that is not known. */
    private fun carriedBitrate(): Int? {
        val first = deliveries.firstOrNull() ?: return null
        val last = deliveries.last()
        val time = last.time - first.time
        return if (time >= RATE_WINDOW / 4) ((last.bytes - first.bytes) * 8 / time).toInt() else null
    }

    private companion object {
        /** Extra delay that starts to lower the bit rate, and the one at which pictures are skipped. */
        const val CONGESTED = 90
        const val MAX_DELAY = 120
        const val MAX_SOUND_DELAY = 500
        const val SOUND_CATCHES_UP = 3000

        const val PING_INTERVAL = 66
        const val PING_LOST = 3000
        const val RATE_WINDOW = 1000

        const val LOWER_INTERVAL = 400
        const val SAFETY = 0.8
        const val SMALLEST_STEP = 0.85
        const val BLIND_STEP = 0.7
        const val LARGEST_STEP = 0.5
        const val MINIMUM = 400

        const val CALM_TIME = 2000
        const val RAISE_INTERVAL = 500
    }
}
