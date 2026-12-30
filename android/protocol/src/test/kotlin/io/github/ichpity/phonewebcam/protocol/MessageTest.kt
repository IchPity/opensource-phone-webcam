package io.github.ichpity.phonewebcam.protocol

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test

class MessageTest {
    private fun parse(json: String) = Message.parse(json.encodeToByteArray())

    /** What the other side receives. */
    private fun sent(message: Message) = Packet.control(message).decodeToString(startIndex = 8)

    @Test
    fun `messages look exactly like in the specification`() {
        val expected = mapOf(
            Message.Hello(VersionRange(1, 1), "Pixel 8", "1.0.0", "Google Pixel 8", "Android 16", true) to
                """{"type":"hello","protocol":{"min":1,"max":1},"name":"Pixel 8","app":"1.0.0","model":"Google Pixel 8","os":"Android 16","paired":true}""",
            Message.Hello(VersionRange(1, 1), "OFFICE-PC", "1.0.0") to
                """{"type":"hello","protocol":{"min":1,"max":1},"name":"OFFICE-PC","app":"1.0.0"}""",
            Message.Settings(StreamSettings()) to
                """{"type":"settings","settings":{"camera":"0","width":1280,"height":720,"fps":30,"bitrate":0,"zoom":1.0,"exposure":0.0,"torch":false,"focus":"auto","mirror":false,"framing":"fill","orientation":"auto","tilt":0.0}}""",
            Message.Status(true, 1280, 720, 30, 6000, 29.9, 0, Position.RIGHT, 88.4, 180.0, 81, true, Thermal.NORMAL, null, MicrophoneState.ON) to
                """{"type":"status","streaming":true,"width":1280,"height":720,"fps":30,"bitrate":6000,"measuredFps":29.9,"dropped":0,"position":"right","angle":88.4,"rotation":180.0,"battery":81,"charging":true,"thermal":"normal","problem":null,"microphone":"on"}""",
            Message.Status(false, 1280, 720, 30, 0, 0.0, 3, Position.FLAT, null, 90.0, 8, false, Thermal.HOT, StreamProblem.CAMERA_IN_USE) to
                """{"type":"status","streaming":false,"width":1280,"height":720,"fps":30,"bitrate":0,"measuredFps":0.0,"dropped":3,"position":"flat","angle":null,"rotation":90.0,"battery":8,"charging":false,"thermal":"hot","problem":"camera_in_use","microphone":"off"}""",
            Message.Pong(7, 81234567, 99887766) to """{"type":"pong","id":7,"time":81234567,"received":99887766}""",
            Message.Error(ErrorCode.BUSY, "Another PC is connected", true) to
                """{"type":"error","code":"busy","message":"Another PC is connected","fatal":true}""",
            Message.PairResult(true) to """{"type":"pair_result","ok":true}""",
            Message.PairResult(false, reason = "rejected") to """{"type":"pair_result","ok":false,"reason":"rejected"}""",
            Message.Start to """{"type":"start"}""",
            Message.StartAudio to """{"type":"start_audio"}""",
            Message.StopAudio to """{"type":"stop_audio"}""",
        )
        for ((message, json) in expected) {
            assertEquals(json, sent(message))
            assertEquals(message, parse(json))
        }
    }

    @Test
    fun `capabilities describe the cameras like in the specification`() {
        val camera = CameraInfo(
            "0", Facing.BACK, CameraKind.MAIN, 26, ZoomRange(0.6, 8.0), ExposureRange(-2.0, 2.0, 0.1667), true,
            listOf(VideoMode(1280, 720, listOf(24, 30, 60))),
        )
        assertEquals(
            """{"type":"capabilities","orientationSensor":true,"cameras":[{"id":"0","facing":"back","kind":"main","focalLength":26,"zoom":{"min":0.6,"max":8.0},"exposure":{"min":-2.0,"max":2.0,"step":0.1667},"torch":true,"modes":[{"width":1280,"height":720,"fps":[24,30,60]}]}]}""",
            sent(Message.Capabilities(true, listOf(camera))),
        )
    }

    @Test
    fun `unknown types and fields are ignored`() {
        assertEquals(Message.Unknown, parse("""{"type":"future","data":[1,{"a":null}]}"""))
        assertEquals(Message.Ping(1, 2), parse("""{"x":{"y":[]},"time":2,"id":1,"type":"ping","note":"new"}"""))
    }

    @Test
    fun `missing and malformed fields are refused`() {
        for (json in listOf(
            """{"type":"ping","id":7}""",
            """{"type":"ping","id":"seven","time":1}""",
            """{"type":"ping","id":99999999999999999999,"time":1}""",
            """{"type":"hello","protocol":1,"name":"PC","app":"1"}""",
            """{"type":"hello","protocol":{"min":1,"max":1},"name":null,"app":"1"}""",
            """{"type":"set"}""",
            """{"type":"set","settings":[]}""",
            """{"type":null}""",
            """{"type":["ping"]}""",
            """{"type":"start"}{"type":"stop"}""",
            """"start"""",
            "",
        )) {
            assertThrows(json, ProtocolException::class.java) { parse(json) }
        }
    }

    @Test
    fun `deeply nested messages do not overflow the stack`() {
        for (json in listOf(
            """{"type":"start","x":${"[".repeat(30_000)}${"]".repeat(30_000)}}""",
            """{"type":"start","x":${"{\"x\":".repeat(10_000)}1${"}".repeat(10_000)}}""",
            "[".repeat(65_536),
        )) {
            assertThrows(ProtocolException::class.java) { parse(json) }
        }
        assertEquals(Message.Bye("[[[[[[[[[[[[[[[[[[[\\\"{"), parse("""{"type":"bye","reason":"[[[[[[[[[[[[[[[[[[[\\\"{"}"""))
    }

    @Test
    fun `errors do not repeat what was received`() {
        for (json in listOf("""{"type":"hello","name":"SECRET"}""", """{"type":"hello","name":SECRET""", """SECRET""")) {
            val error = assertThrows(ProtocolException::class.java) { parse(json) }
            assertTrue(!error.stackTraceToString().contains("SECRET"))
        }
    }

    @Test
    fun `the highest common version is used`() {
        assertEquals(1, VersionRange(1, 1).common(VersionRange(1, 1)))
        assertEquals(3, VersionRange(1, 3).common(VersionRange(2, 5)))
        assertNull(VersionRange(1, 1).common(VersionRange(2, 3)))
        assertNull(VersionRange(1, 1).common(VersionRange(5, 1)))
    }
}
