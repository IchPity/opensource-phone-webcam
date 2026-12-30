package io.github.ichpity.phonewebcam.engine.device

import org.junit.Assert.assertEquals
import org.junit.Test

class HeatTest {
    @Test
    fun `the load goes down step by step, and after a pause the phone has to cool down first`() {
        var heat = Heat.NORMAL
        val steps = listOf(
            0 to Heat.NORMAL, 1 to Heat.NORMAL, 2 to Heat.WARM, 3 to Heat.HOT, 4 to Heat.TOO_HOT, 3 to Heat.TOO_HOT, 5 to Heat.TOO_HOT,
            2 to Heat.WARM, 3 to Heat.HOT, 2 to Heat.WARM, 0 to Heat.NORMAL,
        )
        for ((status, expected) in steps) {
            heat = heatOf(status, heat)
            assertEquals("thermal status $status", expected, heat)
        }
    }
}
