package io.github.ichpity.phonewebcam.protocol

import org.junit.Test
import java.io.File
import java.io.IOException
import java.net.SocketTimeoutException

/** Plays the PC for a session on the emulator. Logs what arrives every second. */
class PcForSession {
    private val folder = File(System.getenv("PC_FOLDER") ?: ".")
    private val log = File(folder, "pc.txt")
    private val started = System.nanoTime()
    private fun say(text: String) = log.appendText("%6.1f %s\n".format((System.nanoTime() - started) / 1e9, text))

    @Test
    fun play() {
        if (System.getenv("PC_FOLDER") == null) return
        val identity = TestIdentity("Office PC")
        val marks = File(folder, "marks")
        // With a QR code, the PC waits until the phone has scanned it.
        val secret = System.getenv("PC_QR")?.let { ByteArray(Pairing.SIZE).also(java.security.SecureRandom()::nextBytes) }
        if (secret != null) {
            val fingerprint = identity.fingerprint.bytes.toBase64()
            File(folder, "qr.txt").writeText("phonewebcam://pair?v=1&n=Office%20PC&f=$fingerprint&s=${secret.toBase64()}")
            while (!File(folder, "scanned").exists()) Thread.sleep(200)
        }
        val video = File(folder, "video.h264").outputStream().buffered()
        val end = System.nanoTime() + System.getenv("PC_SECONDS").toLong() * 1_000_000_000
        var frames = 0
        var marked = 0
        while (System.nanoTime() < end && !File(folder, "stop").exists()) {
            try {
                TestPc(47653, identity, timeoutMs = 60_000).use { pc ->
                    val hello = pc.greet(name = "Office PC")
                    say("connected, paired=${hello.paired}")
                    if (hello.paired != true && secret != null) {
                        say("answer to the QR code ${pc.requestWithProof(secret).ok}")
                    } else if (hello.paired != true) {
                        say("code ${pc.requestCode()}")
                        say("answer ${pc.await<Message.PairResult>()}")
                    }
                    say("settings ${pc.await<Message.Settings>().settings}")
                    pc.send(Message.Start)
                    var last = System.nanoTime()
                    var second = last
                    var count = 0
                    var bytes = 0
                    var longest = 0L
                    var sequence = -1L
                    var lost = 0L
                    var wantsSound = false
                    var samples = 0
                    var loudest = 0
                    while (System.nanoTime() < end && !File(folder, "stop").exists()) {
                        val packet = pc.read() ?: break
                        if (File(folder, "sound_on").exists() != wantsSound) {
                            wantsSound = !wantsSound
                            pc.send(if (wantsSound) Message.StartAudio else Message.StopAudio)
                            say(if (wantsSound) "asks for sound" else "wants no sound any more")
                        }
                        if (packet.type == Packet.AUDIO) {
                            val sound = AudioFrame.parse(packet).samples
                            samples += sound.size
                            loudest = maxOf(loudest, sound.maxOfOrNull { kotlin.math.abs(it.toInt()) } ?: 0)
                            continue
                        }
                        val now = System.nanoTime()
                        if (packet.type == Packet.VIDEO) {
                            val frame = VideoFrame.parse(packet)
                            video.write(frame.data)
                            if (sequence >= 0) lost += frame.sequence - sequence - 1
                            sequence = frame.sequence
                            count++
                            bytes += frame.data.size
                            longest = maxOf(longest, now - last)
                            last = now
                            val names = if (marks.exists()) marks.readLines() else emptyList()
                            while (marked < names.size) say("mark ${names[marked++]} frame $frames")
                            frames++
                        } else {
                            val message = Message.parse(packet.payload)
                            pc.answerPing(message)
                            if (message !is Message.Ping && message !is Message.Status) say("$message".take(200))
                        }
                        if (now - second > 1_000_000_000) {
                            say("$count pictures, ${bytes / 1000} kB, longest gap ${longest / 1_000_000} ms, lost $lost, $samples samples up to $loudest")
                            second = now; count = 0; bytes = 0; longest = 0; samples = 0; loudest = 0
                        }
                    }
                    say("end of the connection")
                }
            } catch (e: SocketTimeoutException) {
                say("nothing for a minute")
            } catch (e: IOException) {
                say("no connection: ${e.message}")
                Thread.sleep(1000)
            }
        }
        video.close()
        say("done")
    }
}
