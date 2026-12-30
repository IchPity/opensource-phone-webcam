package io.github.ichpity.phonewebcam.engine

import io.github.ichpity.phonewebcam.engine.server.takeBytes
import io.github.ichpity.phonewebcam.protocol.Framing
import io.github.ichpity.phonewebcam.protocol.Orientation
import io.github.ichpity.phonewebcam.protocol.StreamSettings
import org.junit.Assert.assertEquals
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder

class StoreTest {
    @get:Rule
    val folder = TemporaryFolder()

    private val file by lazy { folder.root.resolve("engine.json") }

    @Test
    fun `everything is there again after a restart`() {
        Store(file).run {
            assertEquals(StreamSettings(), settings)
            settings = StreamSettings(camera = "3", zoom = 2.5, orientation = Orientation.LEVEL, framing = Framing.BLUR)
            wifiAllowed = true
            microphoneAllowed = true
            addPc(PairedPc("aa", "OFFICE", null))
            addPc(PairedPc("bb", "LAPTOP", 5))
            addPc(PairedPc("aa", "OFFICE", 7))
            addPc(PairedPc("cc", "OLD", 1))
            removePc("cc")
            save()
        }
        Store(file).run {
            assertEquals(StreamSettings(camera = "3", zoom = 2.5, orientation = Orientation.LEVEL, framing = Framing.BLUR), settings)
            assertEquals(true, wifiAllowed)
            assertEquals(true, microphoneAllowed)
            assertEquals(listOf(PairedPc("aa", "OFFICE", 7), PairedPc("bb", "LAPTOP", 5)), pairedPcs)
        }
        assertEquals(listOf("engine.json"), folder.root.list()!!.toList())
    }

    @Test
    fun `damage in one part does not reach the others`() {
        file.writeText("""{"settings":{"zoom":"far"},"wifiAllowed":7,"microphoneAllowed":"yes","pairedPcs":[{"id":"aa","name":"OFFICE"}],"future":1}""")
        Store(file).run {
            assertEquals(StreamSettings(), settings)
            assertEquals(false, wifiAllowed)
            assertEquals(false, microphoneAllowed)
            assertEquals(listOf(PairedPc("aa", "OFFICE", null)), pairedPcs)
        }
        file.writeText("""{"settings":{"zoom":2,"orientation":"diagonal","new":[]},"wifiAllowed":true,"pairedPcs":{}}""")
        Store(file).run {
            assertEquals(StreamSettings(zoom = 2.0), settings)
            assertEquals(true, wifiAllowed)
            assertEquals(emptyList<PairedPc>(), pairedPcs)
        }
        for (garbage in listOf("", "{", "[]", "\u0000")) {
            file.writeText(garbage)
            assertEquals(StreamSettings(), Store(file).settings)
        }
    }

    @Test
    fun `long names are cut between two characters`() {
        assertEquals("Pixel 8", "Pixel 8".takeBytes(63))
        assertEquals("ää", "äää".takeBytes(5))
        assertEquals("a", "a\uD83D\uDE00".takeBytes(4))
        assertEquals("", "ä".takeBytes(1))
    }
}
