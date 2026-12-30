package io.github.ichpity.phonewebcam.engine.video

import android.os.SystemClock
import androidx.test.ext.junit.runners.AndroidJUnit4
import io.github.ichpity.phonewebcam.engine.picture.CameraView
import io.github.ichpity.phonewebcam.engine.picture.Look
import io.github.ichpity.phonewebcam.engine.picture.PictureStage
import io.github.ichpity.phonewebcam.engine.picture.TestScene
import io.github.ichpity.phonewebcam.engine.picture.centered
import io.github.ichpity.phonewebcam.engine.picture.deliver
import io.github.ichpity.phonewebcam.engine.picture.differenceBetween
import io.github.ichpity.phonewebcam.engine.picture.waitUntil
import io.github.ichpity.phonewebcam.engine.picture.Place
import io.github.ichpity.phonewebcam.protocol.Facing
import io.github.ichpity.phonewebcam.protocol.Orientation
import io.github.ichpity.phonewebcam.protocol.Packet
import io.github.ichpity.phonewebcam.protocol.PacketReader
import io.github.ichpity.phonewebcam.protocol.PhoneOrientation
import io.github.ichpity.phonewebcam.protocol.PictureSize
import io.github.ichpity.phonewebcam.protocol.VideoFrame
import io.github.ichpity.phonewebcam.protocol.fillScale
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith
import java.nio.ByteBuffer
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.TimeUnit
import kotlin.math.abs

/** Encodes pictures with the encoder of the phone and decodes them again. */
@RunWith(AndroidJUnit4::class)
class VideoStreamTest {
    private class Link : VideoLink {
        val packets = LinkedBlockingQueue<ByteArray>()

        @Volatile
        var isOpen = true

        @Volatile
        override var bitrate = 6000

        override fun canTakePicture() = isOpen
        override fun sendVideo(packet: ByteArray) { packets += packet }

        fun next(): VideoFrame {
            val packet = checkNotNull(packets.poll(10, TimeUnit.SECONDS)) { "No video" }
            return VideoFrame.parse(PacketReader(packet.inputStream()).read { true }!!)
        }
    }

    private val camera = PictureSize(1280, 960)
    private val scene = TestScene(camera)
    private val stage = PictureStage(PhoneOrientation(), onPicture = {})
    private val input = stage.openInput(CameraView(camera, Facing.BACK, sensorOrientation = 90, usesBootTime = false))
    private val link = Link()
    private val failures = mutableListOf<Boolean>()
    private val stream = VideoStream(stage, link, onFailing = { failures += it })

    /** Raw pictures of a phone that is held upright. */
    private val picture = scene.photograph(90.0)

    @After
    fun close() {
        stream.close()
        stage.closeInput(input)
    }

    /** Delivers a picture and waits until it arrives encoded. */
    private fun send(): VideoFrame {
        input.surface.deliver(picture)
        return link.next()
    }

    /** The encoder starts in the background, so the first pictures can be too early. */
    private fun start(format: VideoFormat): VideoFrame {
        stage.look = Look(format.size, Orientation.UP)
        stream.use(format)
        while (link.packets.isEmpty()) {
            input.surface.deliver(picture)
            Thread.sleep(30)
        }
        return link.next()
    }

    @Test
    fun decodedPicturesAreUprightAndHaveTheRightColors() {
        for (size in listOf(PictureSize(640, 360), PictureSize(1280, 720), PictureSize(1920, 1080))) {
            stream.use(null)
            waitUntil("the encoder is off") { stream.format == null }
            link.packets.clear()
            val first = start(VideoFormat(size, 30))
            assertTrue(first.keyFrame)
            assertTrue("parameter sets", hasParameterSets(ByteBuffer.wrap(first.data)))
            assertEquals(size, PictureSize(first.width, first.height))
            // A few more, because rate control starts with a rough picture.
            val (_, result) = VideoDecoder(size).use { it.decode(listOf(first) + List(10) { send() }) }
            val scale = fillScale(camera, size, 90.0)
            for (y in 8 until size.height step size.height / 9) for (x in 8 until size.width step size.width / 16) {
                val place = centered(x, y, size)
                if (abs(place.x) < 20 || abs(place.y) < 20) continue
                val wanted = scene.colorAt(Place(place.x / scale, place.y / scale))
                val difference = differenceBetween(wanted, result.getPixel(x, y))
                assertTrue(
                    "$size at $x, $y: ${Integer.toHexString(result.getPixel(x, y))} instead of ${Integer.toHexString(wanted)}",
                    difference <= 16,
                )
            }
        }
    }

    @Test
    fun everyPictureLeavesTheEncoderAtOnce() {
        start(VideoFormat(PictureSize(1280, 720), 30))
        while (link.packets.poll(500, TimeUnit.MILLISECONDS) != null) Unit
        repeat(20) {
            val before = SystemClock.elapsedRealtimeNanos() / 1000
            val frame = send()
            val now = SystemClock.elapsedRealtimeNanos() / 1000
            assertTrue("capture time ${frame.captureTime} is not in $before..$now", frame.captureTime in before - 5000..now)
        }
    }

    @Test
    fun skippedPicturesLeaveNoGapAndAreCounted() {
        val first = start(VideoFormat(PictureSize(640, 360), 30))
        var last = first
        while (true) last = VideoFrame.parse(PacketReader((link.packets.poll(500, TimeUnit.MILLISECONDS) ?: break).inputStream()).read { true }!!)
        val before = stream.dropped
        link.isOpen = false
        repeat(5) {
            input.surface.deliver(picture)
            Thread.sleep(50)
        }
        assertNotNull(stream.format)
        link.isOpen = true
        val next = send()
        assertEquals(last.sequence + 1, next.sequence)
        assertFalse("no key frame is necessary", next.keyFrame)
        assertEquals(before + 5, stream.dropped)
        assertTrue(failures.isEmpty())
    }

    @Test
    fun keyFramesComeOnRequest() {
        start(VideoFormat(PictureSize(1280, 720), 30))
        Thread.sleep(400)
        while (link.packets.poll() != null) Unit
        repeat(10) { assertFalse(send().keyFrame) }
        stream.requestKeyFrame()
        val frames = List(10) { Thread.sleep(30); send() }
        assertEquals(1, frames.count { it.keyFrame })
        assertTrue(hasParameterSets(ByteBuffer.wrap(frames.first { it.keyFrame }.data)))
    }

    @Test
    fun theSizeChangesAtAKeyFrameAndTheNumbersGoOn() {
        var last = start(VideoFormat(PictureSize(640, 360), 30))
        repeat(5) { last = send() }
        stage.look = Look(PictureSize(1280, 720), Orientation.UP)
        stream.use(VideoFormat(PictureSize(1280, 720), 30))
        var next = last
        waitForSize@ while (next.width != 1280) {
            input.surface.deliver(picture)
            Thread.sleep(30)
            while (true) {
                next = VideoFrame.parse(PacketReader((link.packets.poll() ?: break).inputStream()).read { true }!!)
                assertEquals(last.sequence + 1, next.sequence)
                last = next
                if (next.width == 1280) break@waitForSize
            }
        }
        assertTrue(next.keyFrame)
        assertEquals(720, next.height)
    }
}
