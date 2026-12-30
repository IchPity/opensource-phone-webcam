package io.github.ichpity.phonewebcam.engine.video

/** Lets pictures through at a lower rate than they come, evenly spread. */
internal class RateLimit {
    private var due = 0L

    fun allows(timeNs: Long, fps: Int): Boolean {
        val interval = 1_000_000_000L / fps
        // Cameras are not perfectly regular.
        if (timeNs < due - interval / 4) return false
        due = (if (timeNs - due < interval) due else timeNs) + interval
        return true
    }
}

/**
 * Counts the pictures inside of the encoder and keeps them few, because each one that waits there adds delay.
 *
 * Some encoders only give a picture back after they have got a few more. They get as many as they need. Because an
 * encoder can also just have been slow for a moment, it is tried again and again whether fewer are enough.
 */
internal class EncoderBacklog {
    private val waiting = ArrayDeque<Long>()
    private var room = LEAST_ROOM
    private var lastProgressMs = 0L
    private var roomChangedMs = 0L
    private var isTryingLess = false
    private var pauseMs = FIRST_PAUSE_MS

    /** The encoder does not give anything back. */
    @get:Synchronized
    var isStuck = false
        private set

    @Synchronized
    fun hasRoom(nowMs: Long): Boolean {
        if (waiting.size < room) return true
        if (nowMs - lastProgressMs > PATIENCE_MS) {
            lastProgressMs = nowMs
            if (isTryingLess && nowMs - roomChangedMs < FIRST_PAUSE_MS) pauseMs = minOf(pauseMs * 4, LONGEST_PAUSE_MS)
            isTryingLess = false
            if (room < MOST_ROOM) room++ else isStuck = true
            roomChangedMs = nowMs
        }
        return waiting.size < room
    }

    @Synchronized
    fun add(timeUs: Long, nowMs: Long) {
        if (waiting.isEmpty()) lastProgressMs = nowMs
        waiting += timeUs
    }

    /** The encoder has finished this picture. It has left out older ones that are still waiting. */
    @Synchronized
    fun remove(timeUs: Long, nowMs: Long) {
        while (waiting.isNotEmpty() && waiting.first() <= timeUs) waiting.removeFirst()
        lastProgressMs = nowMs
        if (room > LEAST_ROOM && nowMs - roomChangedMs > pauseMs) {
            room--
            isTryingLess = true
            roomChangedMs = nowMs
        }
    }

    private companion object {
        const val PATIENCE_MS = 300
        const val LEAST_ROOM = 2
        const val MOST_ROOM = 8
        const val FIRST_PAUSE_MS = 1000
        const val LONGEST_PAUSE_MS = 300_000
    }
}

/** Measures how many pictures per second come, from the times of the last ones. */
internal class RateMeter {
    private val times = ArrayDeque<Long>()

    @Synchronized
    fun count(nowMs: Long) {
        times += nowMs
        while (nowMs - times.first() > WINDOW_MS) times.removeFirst()
    }

    @Synchronized
    fun rate(nowMs: Long): Double {
        if (times.size < 2 || nowMs - times.last() > WINDOW_MS / 2) return 0.0
        return (times.size - 1) * 1000.0 / maxOf(1, times.last() - times.first())
    }

    private companion object {
        const val WINDOW_MS = 2000
    }
}
