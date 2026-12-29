package io.github.ichpity.phonewebcam.protocol

import org.junit.Assert.assertEquals
import org.junit.Test

class DisplayNameTest {
    @Test
    fun `normal names stay as they are`() {
        for (name in listOf("OFFICE-PC", "Büro PC & Co", "电脑", "PC 👋")) assertEquals(name, displayName(name))
    }

    @Test
    fun `invisible characters are removed`() {
        assertEquals("PC", displayName("\u202EP\u0000C\n\u200B\u2028 "))
        assertEquals("P C", displayName("\tP\u0007 C\uD800"))
        assertEquals("", displayName("\r\n"))
    }

    @Test
    fun `long names are cut between characters`() {
        assertEquals("a".repeat(64), displayName("a".repeat(65_000)))
        assertEquals("👋".repeat(64), displayName("👋".repeat(100)))
    }
}
