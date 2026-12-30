package io.github.ichpity.phonewebcam.engine.video

import java.nio.ByteBuffer

private const val SEQUENCE_PARAMETERS = 7
private val SLICES = 1..5

/** Whether an H.264 access unit in Annex B format brings its sequence parameters (SPS) in front of the picture. */
internal fun hasParameterSets(accessUnit: ByteBuffer): Boolean {
    var zeros = 0
    for (index in accessUnit.position() until accessUnit.limit() - 1) {
        val byte = accessUnit[index].toInt()
        if (byte == 1 && zeros >= 2) {
            val type = accessUnit[index + 1].toInt() and 0x1F
            if (type == SEQUENCE_PARAMETERS) return true
            if (type in SLICES) return false
        }
        zeros = if (byte == 0) zeros + 1 else 0
    }
    return false
}
