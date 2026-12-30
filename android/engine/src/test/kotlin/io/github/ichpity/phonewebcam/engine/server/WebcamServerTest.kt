package io.github.ichpity.phonewebcam.engine.server

import io.github.ichpity.phonewebcam.engine.Link
import io.github.ichpity.phonewebcam.engine.PairingRequest
import io.github.ichpity.phonewebcam.engine.ServerProblem
import io.github.ichpity.phonewebcam.protocol.ByeReason
import io.github.ichpity.phonewebcam.protocol.ErrorCode
import io.github.ichpity.phonewebcam.protocol.Fingerprint
import io.github.ichpity.phonewebcam.protocol.Message
import io.github.ichpity.phonewebcam.protocol.Packet
import io.github.ichpity.phonewebcam.protocol.Pairing
import io.github.ichpity.phonewebcam.protocol.QrCode
import io.github.ichpity.phonewebcam.protocol.StreamSettings
import io.github.ichpity.phonewebcam.protocol.TestIdentity
import io.github.ichpity.phonewebcam.protocol.TestPc
import io.github.ichpity.phonewebcam.protocol.VersionRange
import io.github.ichpity.phonewebcam.protocol.toBase64
import org.junit.After
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.IOException
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.ServerSocket
import java.net.Socket
import java.nio.ByteBuffer
import java.util.concurrent.CopyOnWriteArrayList
import java.util.concurrent.CopyOnWriteArraySet
import java.util.concurrent.atomic.AtomicInteger
import kotlin.concurrent.thread

/** Talks to the real server over real sockets with TLS. */
class WebcamServerTest {
    private class Host : ServerHost {
        val paired = CopyOnWriteArraySet<Fingerprint>()
        val sessions = CopyOnWriteArrayList<PcConnection>()
        val sessionsSoFar = AtomicInteger()
        val pairingChanges = AtomicInteger()
        val requests = CopyOnWriteArrayList<Message>()

        @Volatile
        var request: PairingRequest? = null

        @Volatile
        var invitation: QrCode.Invitation? = null

        override val hello = Message.Hello(VersionRange.SUPPORTED, "Test phone", "1.0.0", "Test", "Android", null)
        override fun microseconds() = System.nanoTime() / 1000
        override fun isPaired(pc: Fingerprint) = pc in paired
        override fun onPaired(pc: Fingerprint, name: String) { paired += pc }
        override fun onUnpaired(pc: Fingerprint) { paired -= pc }

        override fun onPairingChanged(request: PairingRequest?, invitation: QrCode.Invitation?) {
            this.request = request
            this.invitation = invitation
            pairingChanges.incrementAndGet()
        }

        override fun onSessionStarted(session: PcConnection) {
            sessions += session
            sessionsSoFar.incrementAndGet()
            session.send(Message.Settings(StreamSettings()))
        }

        override fun onRequest(session: PcConnection, message: Message) { requests += message }
        override fun onSessionEnded(session: PcConnection) { sessions -= session }
    }

    private val host = Host()
    private var server = WebcamServer(TestIdentity().let { TlsServer(it.keyStore, it.password) }, host, ports = 0..0)
    private var port = 0
    private val pcs = mutableListOf<TestPc>()

    private fun start(limits: PcConnection.TimeLimits = PcConnection.TimeLimits()) {
        server = WebcamServer(server.tls, host, ports = 0..0, limits)
        server.pairing.setAppVisible(true)
        port = server.listen(network = false).port!!
    }

    private fun connect(identity: TestIdentity = TestIdentity()) = TestPc(port, identity).also { pcs += it }

    /** A paired PC with a session. */
    private fun connectPaired(identity: TestIdentity = TestIdentity()): TestPc {
        host.paired += identity.fingerprint
        return connect(identity).apply {
            assertEquals(true, greet().paired)
            await<Message.Settings>()
        }
    }

    private fun head(type: Int, size: Int): ByteArray =
        ByteBuffer.allocate(8).put(type.toByte()).put(0).putShort(0).putInt(size).array()

    private fun control(text: String): ByteArray = text.encodeToByteArray().let { head(1, it.size) + it }

    private fun waitUntil(what: String, condition: () -> Boolean) {
        val end = System.nanoTime() + 5_000_000_000
        while (!condition()) {
            assertTrue("Timeout: $what", System.nanoTime() < end)
            Thread.sleep(5)
        }
    }

    private fun assertClosed(pc: TestPc) {
        try {
            while (pc.read() != null) Unit
        } catch (e: IOException) {
            assertNotEquals("SocketTimeoutException", e.javaClass.simpleName)
        }
    }

    @After
    fun stop() {
        server.stop()
        pcs.forEach(TestPc::close)
    }

    @Test
    fun `pairing with a code starts the session`() {
        start()
        val pc = connect()
        assertEquals(server.tls.fingerprint, pc.phone)
        val hello = pc.greet(name = "OFFICE\u202E-PC")
        assertEquals(false, hello.paired)
        assertEquals("Test phone", hello.name)

        val code = pc.requestCode()
        waitUntil("code is shown") { host.request != null }
        val request = PairingRequest("OFFICE-PC", code, Link.USB)
        assertEquals(request, host.request)
        assertTrue(host.sessions.isEmpty())

        server.pairing.answer(request, allow = true)
        assertEquals(Message.PairResult(ok = true), pc.await<Message.PairResult>())
        pc.await<Message.Settings>()
        assertTrue(host.isPaired(pc.identity.fingerprint))
        assertNull(host.request)
        assertEquals(pc.identity.fingerprint.hex, host.sessions.single().pc.id)
    }

    @Test
    fun `the user can refuse a PC`() {
        start()
        val pc = connect()
        pc.greet()
        pc.requestCode()
        waitUntil("code is shown") { host.request != null }
        server.pairing.answer(host.request!!, allow = false)
        assertEquals(Message.PairResult(ok = false, reason = "rejected"), pc.await<Message.PairResult>())
        assertClosed(pc)
        assertFalse(host.isPaired(pc.identity.fingerprint))
        assertTrue(host.sessions.isEmpty())
    }

    @Test
    fun `an answer only counts for the PC whose code was shown`() {
        start()
        val first = connect().apply { greet(); requestCode() }
        waitUntil("first code is shown") { host.request != null }
        val shown = host.request!!
        first.close()
        waitUntil("first PC is gone") { host.request == null }
        val second = connect().apply { greet(); requestCode() }
        waitUntil("second code is shown") { host.request != null }

        server.pairing.answer(shown, allow = true)
        server.pairing.answer(shown, allow = false)
        assertTrue(host.paired.isEmpty())
        server.pairing.answer(host.request!!, allow = true)
        assertTrue(second.await<Message.PairResult>().ok)
        assertEquals(setOf(second.identity.fingerprint), host.paired)
    }

    @Test
    fun `pairing times out without an answer`() {
        start(PcConnection.TimeLimits(pairing = 300))
        val pc = connect()
        pc.greet()
        pc.requestCode()
        assertEquals(Message.PairResult(ok = false, reason = "timeout"), pc.await<Message.PairResult>())
        assertClosed(pc)
        assertNull(host.request)
    }

    @Test
    fun `a code that is asked for in a session has a time limit as well`() {
        start(PcConnection.TimeLimits(pairing = 300))
        val pc = connectPaired()
        pc.requestCode()
        waitUntil("code is shown") { host.request != null }
        val pings = thread { runCatching { repeat(1000) { pc.send(Message.Ping(it.toLong(), 0)); Thread.sleep(10) } } }
        assertEquals(Message.PairResult(ok = false, reason = "timeout"), pc.await<Message.PairResult>())
        assertNull(host.request)
        pc.close()
        pings.join()
    }

    @Test
    fun `a nonce that does not match the commitment ends the pairing`() {
        start()
        val pc = connect()
        pc.greet()
        pc.send(Message.PairRequest("code", commitment = ByteArray(32).toBase64()))
        pc.await<Message.PairChallenge>()
        pc.send(Message.PairReveal(ByteArray(32).toBase64()))
        val error = pc.await<Message.Error>()
        assertEquals(ErrorCode.PAIRING_FAILED, error.code)
        assertTrue(error.fatal)
        assertClosed(pc)
        assertNull(host.request)
    }

    @Test
    fun `pairing needs the app on the screen and works for one PC at a time`() {
        start()
        server.pairing.setAppVisible(false)
        val hidden = connect()
        hidden.greet()
        hidden.send(Message.PairRequest("code", commitment = ByteArray(32).toBase64()))
        assertEquals(ErrorCode.NOT_PAIRED, hidden.await<Message.Error>().code)

        server.pairing.setAppVisible(true)
        val first = connect().apply { greet(); requestCode() }
        waitUntil("code is shown") { host.request != null }
        val second = connect().apply { greet() }
        second.send(Message.PairRequest("code", commitment = ByteArray(32).toBase64()))
        assertEquals(ErrorCode.NOT_PAIRED, second.await<Message.Error>().code)

        first.close()
        waitUntil("code disappears with the PC") { host.request == null }
        connect().apply { greet(); requestCode() }
        waitUntil("next PC") { host.request != null }
    }

    @Test
    fun `a scanned QR code pairs exactly the PC that showed it`() {
        start()
        val secret = ByteArray(32) { it.toByte() }
        val pc = connect()
        pc.greet()
        assertEquals("expired", pc.requestWithProof(secret).reason)

        server.pairing.expect(QrCode.parse(pc.qrCode(secret)) as QrCode.Invitation)
        assertEquals("TEST-PC", host.invitation?.pcName)
        val stranger = connect().apply { greet() }
        assertEquals("mismatch", stranger.requestWithProof(secret).reason)
        assertEquals("mismatch", pc.requestWithProof(ByteArray(32)).reason)

        val result = pc.requestWithProof(secret)
        assertTrue(result.ok)
        assertEquals(Pairing.phoneProof(secret, pc.phone, pc.identity.fingerprint).toBase64(), result.proof)
        pc.await<Message.Settings>()
        assertNull(host.invitation)
        assertEquals(setOf(pc.identity.fingerprint), host.paired)
        assertEquals("expired", stranger.requestWithProof(secret).reason)
    }

    @Test
    fun `a PC that is not paired can do nothing else`() {
        start()
        for (message in listOf(Message.Start, Message.KeyFrame, Message.Stop)) {
            val pc = connect()
            pc.greet()
            pc.send(Message.Ping(1, 2))
            assertEquals(1, pc.await<Message.Pong>().id)
            pc.send(message)
            val error = pc.await<Message.Error>()
            assertEquals(ErrorCode.NOT_PAIRED, error.code)
            assertTrue(error.fatal)
            assertClosed(pc)
        }
        assertTrue(host.requests.isEmpty())
    }

    @Test
    fun `without a common version the phone still introduces itself`() {
        start()
        val pc = connect()
        assertEquals(VersionRange(1, 1), pc.greet(VersionRange(2, 3)).protocol)
        val error = pc.await<Message.Error>()
        assertEquals(ErrorCode.INCOMPATIBLE_VERSION, error.code)
        assertTrue(error.fatal)
        assertClosed(pc)
    }

    @Test
    fun `requests of the session reach the engine in order`() {
        start()
        val pc = connectPaired()
        val messages = listOf(Message.Start, Message.KeyFrame, Message.Stop, Message.Start)
        messages.forEach(pc::send)
        waitUntil("all requests") { host.requests.size == 4 }
        assertEquals(messages, host.requests.toList())
    }

    @Test
    fun `pings are answered with the clock of the phone`() {
        start()
        val pc = connectPaired()
        val before = host.microseconds()
        pc.send(Message.Ping(7, 81234567))
        val pong = pc.await<Message.Pong>()
        assertEquals(7, pong.id)
        assertEquals(81234567, pong.time)
        assertTrue(pong.received in before..host.microseconds())
    }

    @Test
    fun `another PC gets busy, the same PC takes over`() {
        start()
        val identity = TestIdentity()
        val first = connectPaired(identity)

        val stranger = connect().apply { greet() }
        assertEquals(ErrorCode.BUSY, stranger.await<Message.Error>().code)
        assertClosed(stranger)
        val other = TestIdentity().also { host.paired += it.fingerprint }
        val friend = connect(other).apply { assertEquals(true, greet().paired) }
        assertEquals(ErrorCode.BUSY, friend.await<Message.Error>().code)

        val again = connectPaired(identity)
        assertEquals(ByeReason.REPLACED, first.await<Message.Bye>().reason)
        assertClosed(first)
        again.send(Message.Start)
        waitUntil("new connection works") { host.requests.size == 1 }
        assertEquals(1, host.sessions.size)
    }

    @Test
    fun `a PC that only looks who is there leaves no trace`() {
        start()
        val streaming = connectPaired()
        val session = host.sessions.single()
        val changes = host.pairingChanges.get()
        val known = host.paired.toSet()
        // The PC on the cable does that every few seconds, a paired one as well as a stranger.
        for (identity in List(10) { TestIdentity() } + streaming.identity) {
            assertEquals(server.tls.fingerprint, connect(identity).also(TestPc::close).phone)
        }
        session.sendVideo(Packet.video(true, 0, 0, 640, 360, ByteBuffer.allocate(100)))
        assertEquals(0, streaming.awaitVideo().sequence)
        assertEquals(listOf(session), host.sessions.toList())
        assertEquals(changes, host.pairingChanges.get())
        assertEquals(known, host.paired.toSet())
        assertTrue(host.requests.isEmpty())
        // All places for waiting PCs are free again.
        repeat(4) { waitUntil("there is room for PC $it") { runCatching { connect().greet() }.isSuccess } }
    }

    @Test
    fun `a silent connection is closed, one with pings stays`() {
        start(PcConnection.TimeLimits(greeting = 300, silence = 500))
        val silent = Socket("127.0.0.1", port).apply { soTimeout = 5000 }
        assertEquals(-1, silent.getInputStream().read())
        assertClosed(connect())

        val pc = connectPaired()
        repeat(8) {
            Thread.sleep(100)
            pc.send(Message.Ping(it.toLong(), 0))
        }
        assertEquals(1, host.sessions.size)
        assertClosed(pc)
        waitUntil("session ends") { host.sessions.isEmpty() }
    }

    @Test
    fun `a slow greeting does not extend the time limit`() {
        start(PcConnection.TimeLimits(greeting = 500))
        val pc = connect()
        val hello = Packet.control(Message.Hello(VersionRange.SUPPORTED, "SLOW", "1"))
        assertThrows(IOException::class.java) {
            for (byte in hello) {
                pc.send(byteArrayOf(byte))
                Thread.sleep(50)
            }
        }
    }

    @Test
    fun `waiting connections from the network do not block the cable`() {
        // Another address of the same computer plays the part of the network.
        val outside = InetAddress.getByName("127.0.0.2")
        server = WebcamServer(server.tls, host, ports = 0..0, linkOf = { if (it == outside) Link.WIFI else Link.USB })
        port = server.listen(network = false).port!!
        val waiting = List(4) { Socket("127.0.0.1", port, outside, 0) }
        val fifth = Socket("127.0.0.1", port, outside, 0).apply { soTimeout = 5000 }
        assertEquals(-1, fifth.getInputStream().read())
        connect().greet()
        waiting.forEach(Socket::close)
    }

    @Test
    fun `only four connections may wait at the same time`() {
        start()
        val waiting = List(4) { Socket("127.0.0.1", port) }
        val fifth = Socket("127.0.0.1", port).apply { soTimeout = 5000 }
        assertEquals(-1, fifth.getInputStream().read())
        waiting.forEach(Socket::close)
        waitUntil("room again") {
            try {
                connect().greet()
                true
            } catch (_: IOException) {
                false
            }
        }
    }

    @Test
    fun `hostile input ends the connection, not the server`() {
        start()
        val garbage = listOf(
            head(1, 65_537),
            head(1, -1),
            head(2, 0),
            head(9, 0),
            head(1, 100) + ByteArray(100) { -1 },
            control("""{"type":"hello","x":${"[".repeat(60_000)}"""),
        )
        for (bytes in garbage) connect().run { send(bytes); assertClosed(this) }
        Socket("127.0.0.1", port).use { socket ->
            socket.soTimeout = 5000
            socket.getOutputStream().write("GET / HTTP/1.1\r\n\r\n".encodeToByteArray())
            runCatching { while (socket.getInputStream().read() >= 0) Unit }
        }
        connectPaired()
    }

    @Test
    fun `a malformed greeting is answered, an unknown message before it is ignored`() {
        start()
        for (text in listOf("{", """{"type":"hello"}""", """{"type":"start"}""")) {
            val pc = connect()
            pc.send(control("""{"type":"future"}"""))
            pc.send(control(text))
            val error = pc.readMessage() as Message.Error
            assertEquals(ErrorCode.BAD_MESSAGE, error.code)
            assertTrue(error.fatal)
            assertClosed(pc)
        }
        connect().run { send(control("""{"type":"future"}""")); greet() }
    }

    @Test
    fun `a malformed message in a session is answered and does not end it`() {
        start()
        val pc = connectPaired()
        for (text in listOf("""{"type":"set"}""", "{", "[]", """{"type":"ping","id":"x"}""")) {
            pc.send(control(text))
            val error = pc.await<Message.Error>()
            assertEquals(ErrorCode.BAD_MESSAGE, error.code)
            assertFalse(error.fatal)
        }
        pc.send(byteArrayOf(9, 0, 0, 0, 0, 0, 0, 3, 1, 2, 3))
        pc.send(Message.Start)
        waitUntil("session goes on") { host.requests.toList() == listOf(Message.Start) }
    }

    @Test
    fun `a PC can remove its own pairing`() {
        start()
        val other = TestIdentity().also { host.paired += it.fingerprint }
        val pc = connectPaired()
        pc.send(Message.Bye(ByeReason.UNPAIRED))
        assertClosed(pc)
        waitUntil("pairing is removed") { host.paired.toSet() == setOf(other.fingerprint) }
        assertTrue(host.sessions.isEmpty())
    }

    @Test
    fun `the phone says good-bye with a reason`() {
        start()
        val identity = TestIdentity()
        for (reason in listOf(ByeReason.USER, ByeReason.UNPAIRED)) {
            val pc = connectPaired(identity)
            server.disconnect(identity.fingerprint, reason)
            assertEquals(reason, pc.await<Message.Bye>().reason)
            assertClosed(pc)
        }
        val pc = connectPaired(identity)
        server.stop()
        assertEquals(ByeReason.OFF, pc.await<Message.Bye>().reason)
        assertClosed(pc)
        assertThrows(IOException::class.java) { Socket("127.0.0.1", port) }
    }

    @Test
    fun `switching off is final, no matter how far a greeting is`() {
        start()
        val identity = TestIdentity().also { host.paired += it.fingerprint }
        val beforeTls = Socket("127.0.0.1", port)
        val afterTls = connect(identity)
        server.stop()
        // Whatever still arrives in the time for the good-bye must not have any effect.
        afterTls.send(Message.Hello(VersionRange.SUPPORTED, "LATE", "1.0.0"))
        afterTls.send(Message.Start)
        assertEquals(ByeReason.OFF, afterTls.await<Message.Bye>().reason)
        assertClosed(afterTls)
        assertEquals(0, host.sessionsSoFar.get())
        assertTrue(host.requests.isEmpty())

        server.disconnect(identity.fingerprint, ByeReason.UNPAIRED)
        beforeTls.close()
    }

    @Test
    fun `video arrives complete and control messages overtake it`() {
        start()
        val pc = connectPaired()
        val session = host.sessions.single()
        val pictures = List(20) { number -> ByteArray(300_000) { (it * 31 + number).toByte() } }
        pictures.forEachIndexed { number, data ->
            session.sendVideo(Packet.video(number == 0, number.toLong(), 1000L * number, 1280, 720, ByteBuffer.wrap(data)))
        }
        session.send(Message.Pong(99, 0, 0))

        val received = mutableListOf<Int>()
        var overtaken = 0
        while (received.size < pictures.size) {
            val packet = pc.read()!!
            if (packet.type == Packet.VIDEO) {
                assertArrayEquals(pictures[received.size], packet.payload.copyOfRange(16, packet.payload.size))
                received += packet.payload.size
            } else if (Message.parse(packet.payload) is Message.Pong) {
                overtaken = pictures.size - received.size
            }
        }
        assertTrue("control message overtook $overtaken pictures", overtaken > 5)
    }

    @Test
    fun `a PC that stops reading is disconnected`() {
        start()
        val pc = connectPaired()
        val session = host.sessions.single()
        repeat(40) { session.sendVideo(ByteArray(300_000)) }
        waitUntil("link is behind") { !session.canTakePicture() }
        repeat(500) { session.send(Message.Settings(StreamSettings())) }
        waitUntil("session ends") { host.sessions.isEmpty() }
        assertClosed(pc)
    }

    @Test
    fun `without the network only this device can connect`() {
        start()
        val outside = InetAddress.getLocalHost()
        if (!outside.isLoopbackAddress) {
            assertThrows(IOException::class.java) { Socket().connect(InetSocketAddress(outside, port), 1000) }
        }
    }

    @Test
    fun `listening anew keeps the port and the session`() {
        start()
        val pc = connectPaired()
        assertEquals(port, server.listen(network = false).port)
        pc.send(Message.Start)
        waitUntil("the session survives") { host.requests.isNotEmpty() }
        connect().greet()
    }

    @Test
    fun `a taken port is skipped, and all taken ports are reported`() {
        val loopback = InetAddress.getByAddress(byteArrayOf(127, 0, 0, 1))
        val taken = generateSequence { ServerSocket(0, 1, loopback) }.first { it.localPort < 65_000 }
        val next = taken.localPort + 1
        val pair = WebcamServer(server.tls, host, ports = taken.localPort..next)
        assertEquals(WebcamServer.Listening(next, null), pair.listen(network = false))
        val none = WebcamServer(server.tls, host, ports = taken.localPort..next)
        assertEquals(WebcamServer.Listening(null, ServerProblem.PORTS_TAKEN), none.listen(network = false))
        pair.stop()
        taken.close()
    }
}
