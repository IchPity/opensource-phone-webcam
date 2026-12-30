package io.github.ichpity.phonewebcam.ui

import com.google.zxing.BarcodeFormat
import com.google.zxing.qrcode.QRCodeWriter
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test
import java.nio.ByteBuffer
import kotlin.math.PI
import kotlin.math.cos
import kotlin.math.roundToInt
import kotlin.math.sin
import kotlin.random.Random

class QrReaderTest {
    private val reader = QrReader()

    /** As long as a real one. */
    private val text = "phonewebcam://pair?v=1&n=Office%20PC&f=${"a7".repeat(32)}&s=${"3c".repeat(32)}"

    @Test
    fun readsACodeAtAnyAngle() {
        for (degrees in listOf(0, 90, 180, 270, 20, 200)) {
            assertEquals("$degrees degrees", text, reader.read(cameraPicture(degrees), WIDTH, WIDTH, HEIGHT))
        }
    }

    @Test
    fun readsPicturesWithRoomAtTheEndOfEachLine() {
        assertEquals(text, reader.read(cameraPicture(degrees = 0, rowStride = 1344), 1344, WIDTH, HEIGHT))
    }

    @Test
    fun findsNothingInAPictureWithoutACode() {
        val noise = Random(1).nextBytes(WIDTH * HEIGHT)
        assertNull(reader.read(ByteBuffer.wrap(noise), WIDTH, WIDTH, HEIGHT))
        assertNull(reader.read(ByteBuffer.allocate(WIDTH * HEIGHT), WIDTH, WIDTH, HEIGHT))
    }

    @Test
    fun survivesDamagedCodes() {
        val random = Random(2)
        repeat(20) {
            val picture = cameraPicture(degrees = 0)
            repeat(200) {
                val left = random.nextInt(WIDTH - 20)
                val top = random.nextInt(HEIGHT - 20)
                val color = if (random.nextBoolean()) BLACK else WHITE
                for (y in top until top + 20) for (x in left until left + 20) picture.put(y * WIDTH + x, color)
            }
            val found = reader.read(picture, WIDTH, WIDTH, HEIGHT)
            assertEquals("a wrong text must never come out", true, found == null || found == text)
        }
    }

    /** The code in the middle of a grey picture, turned around its center. */
    private fun cameraPicture(degrees: Int, rowStride: Int = WIDTH): ByteBuffer {
        val code = QRCodeWriter().encode(text, BarcodeFormat.QR_CODE, CODE, CODE)
        val (c, s) = (degrees * PI / 180).let { cos(it) to sin(it) }
        val picture = ByteBuffer.allocate(rowStride * HEIGHT)
        for (y in 0 until HEIGHT) for (x in 0 until WIDTH) {
            val dx = x - WIDTH / 2
            val dy = y - HEIGHT / 2
            val column = (dx * c + dy * s).roundToInt() + CODE / 2
            val row = (dy * c - dx * s).roundToInt() + CODE / 2
            val inside = column in 0 until CODE && row in 0 until CODE
            picture.put(y * rowStride + x, if (!inside) GREY else if (code[column, row]) BLACK else WHITE)
        }
        return picture
    }

    private companion object {
        const val WIDTH = 1280
        const val HEIGHT = 720
        const val CODE = 480
        const val BLACK: Byte = 20
        const val WHITE: Byte = -20
        const val GREY: Byte = 120
    }
}
