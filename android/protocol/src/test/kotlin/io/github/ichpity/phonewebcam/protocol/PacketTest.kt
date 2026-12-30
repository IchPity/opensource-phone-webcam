package io.github.ichpity.phonewebcam.protocol

import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.boolean
import kotlinx.serialization.json.int
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonPrimitive
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Test
import java.io.EOFException
import java.nio.ByteBuffer

class PacketTest {
    private val vectors = testVectors("framing")
    private val ping = Message.Ping(7, 81234567)

    private fun reader(vararg parts: ByteArray) = PacketReader(parts.reduce(ByteArray::plus).inputStream())

    @Test
    fun `control packets of the vectors are read`() {
        for (case in vectors.objects("control")) {
            val packet = reader(case.bytes("hex")).read { false }!!
            assertEquals(Packet.CONTROL, packet.type)
            assertEquals(case.text("json"), packet.payload.decodeToString())
        }
        val (first, second) = vectors.objects("control").map { Message.parse(reader(it.bytes("hex")).read { false }!!.payload) }
        assertEquals(ping, first)
        assertEquals(Message.Bye("user"), second)
    }

    @Test
    fun `control packets are written as in the vectors`() {
        assertEquals(vectors.objects("control").first().text("hex"), Packet.control(ping).toHexString())
    }

    @Test
    fun `video packets are written as in the vectors`() {
        for (case in vectors.objects("video")) {
            val data = case.bytes("data")
            val packet = Packet.video(
                keyFrame = case.getValue("keyFrame").jsonPrimitive.boolean,
                sequence = case.long("sequence"),
                captureTime = case.long("captureTime"),
                width = case.int("width"),
                height = case.int("height"),
                ByteBuffer.wrap(data, 0, 4),
                ByteBuffer.wrap(data, 4, data.size - 4),
            )
            assertEquals(case.text("hex"), packet.toHexString())
        }
    }

    @Test
    fun `video packets are read as in the vectors`() {
        for (case in vectors.objects("video")) {
            val packet = reader(case.bytes("hex")).read { true }!!
            val video = VideoFrame.parse(packet)
            assertEquals(case.getValue("keyFrame").jsonPrimitive.boolean, video.keyFrame)
            assertEquals(case.long("sequence"), video.sequence)
            assertEquals(case.long("captureTime"), video.captureTime)
            assertEquals(case.int("width"), video.width)
            assertEquals(case.int("height"), video.height)
            assertArrayEquals(case.bytes("data"), video.data)
        }
    }

    private fun samples(case: JsonObject) = case.getValue("samples").jsonArray.map { it.jsonPrimitive.int.toShort() }.toShortArray()

    @Test
    fun `audio packets are written and read as in the vectors`() {
        for (case in vectors.objects("audio")) {
            assertEquals(case.text("hex"), Packet.audio(case.long("position"), case.long("captureTime"), samples(case)).toHexString())
            val audio = AudioFrame.parse(reader(case.bytes("hex")).read { true }!!)
            assertEquals(case.long("position"), audio.position)
            assertEquals(case.long("captureTime"), audio.captureTime)
            assertArrayEquals(samples(case), audio.samples)
        }
        for (case in vectors.objects("invalidAudio")) {
            assertThrows(case.text("why"), ProtocolException::class.java) { AudioFrame.parse(reader(case.bytes("hex")).read { true }!!) }
        }
        assertEquals(4800, AudioFrame.parse(reader(Packet.audio(0, 0, ShortArray(4800))).read { true }!!).samples.size)
        assertThrows(ProtocolException::class.java) { reader(Packet.audio(0, 0, ShortArray(1))).read { false } }
    }

    @Test
    fun `unknown flags and unknown types are ignored in a session`() {
        val (flags, type) = vectors.objects("ignored").map { it.bytes("hex") }
        val input = reader(type, flags, type, Packet.control(Message.Start))
        assertEquals(ping, Message.parse(input.read { true }!!.payload))
        assertEquals(Message.Start, Message.parse(input.read { true }!!.payload))
        assertNull(input.read { true })
    }

    @Test
    fun `only control packets are allowed before the session`() {
        val unknown = vectors.objects("ignored")[1].bytes("hex")
        val video = vectors.objects("video").first().bytes("hex")
        assertThrows(ProtocolException::class.java) { reader(unknown).read { false } }
        assertThrows(ProtocolException::class.java) { reader(video).read { false } }
    }

    @Test
    fun `everything invalid in the vectors is refused`() {
        for (case in vectors.objects("invalid")) {
            assertThrows(case.text("why"), ProtocolException::class.java) {
                val packet = reader(case.bytes("hex")).read { true }!!
                if (packet.type == Packet.VIDEO) VideoFrame.parse(packet) else Message.parse(packet.payload)
            }
        }
    }

    @Test
    fun `the largest allowed payloads are read`() {
        val header = ByteBuffer.allocate(8).put(1).put(0).putShort(0).putInt(Packet.MAX_CONTROL_PAYLOAD).array()
        assertEquals(65_536, reader(header, ByteArray(65_536)).read { false }!!.payload.size)
        val video = ByteBuffer.allocate(8).put(2).put(0).putShort(0).putInt(Packet.MAX_PAYLOAD).array()
        assertEquals(4_194_304, reader(video, ByteArray(4_194_304)).read { true }!!.payload.size)
    }

    @Test
    fun `a packet that ends too early is an error, a closed connection is not`() {
        val complete = Packet.control(ping)
        assertNull(reader(ByteArray(0)).read { true })
        for (length in listOf(1, 7, 8, complete.size - 1)) {
            assertThrows(EOFException::class.java) { reader(complete.copyOf(length)).read { true } }
        }
        val unknown = ByteBuffer.allocate(8).put(9).put(0).putShort(0).putInt(100).array()
        assertThrows(EOFException::class.java) { reader(unknown, ByteArray(99)).read { true } }
    }
}
