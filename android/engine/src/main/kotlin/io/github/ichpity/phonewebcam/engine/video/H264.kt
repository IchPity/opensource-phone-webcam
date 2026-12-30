package io.github.ichpity.phonewebcam.engine.video

import java.nio.ByteBuffer

private const val SEQUENCE_PARAMETERS = 7
private val SLICES = 1..5

/** Whether an H.264 access unit in Annex B format brings its sequence parameters (SPS) in front of the picture. */
internal fun hasParameterSets(accessUnit: ByteBuffer): Boolean = findSequenceParameters(accessUnit) != null

/**
 * Which matrix the sequence parameters name for converting the colors, as a number from the H.264 standard: 1 is BT.709,
 * 5 and 6 are BT.601. Null if they do not say anything.
 */
internal fun colorMatrix(accessUnit: ByteBuffer): Int? {
    val start = findSequenceParameters(accessUnit) ?: return null
    return try {
        readColorMatrix(BitReader(accessUnit, start + 1))
    } catch (_: IndexOutOfBoundsException) {
        null
    }
}

/** Returns where the sequence parameters begin, or null if a picture or the end comes first. */
private fun findSequenceParameters(accessUnit: ByteBuffer): Int? {
    var zeros = 0
    for (index in accessUnit.position() until accessUnit.limit() - 1) {
        val byte = accessUnit[index].toInt()
        if (byte == 1 && zeros >= 2) {
            val type = accessUnit[index + 1].toInt() and 0x1F
            if (type == SEQUENCE_PARAMETERS) return index + 1
            if (type in SLICES) return null
        }
        zeros = if (byte == 0) zeros + 1 else 0
    }
    return null
}

/** Reads the fields of the standard (7.3.2.1.1 and E.1.1) one after the other up to the matrix. */
private fun readColorMatrix(bits: BitReader): Int? = bits.run {
    val profile = read(8)
    read(16)
    readNumber()
    if (profile in PROFILES_WITH_CHROMA_FORMAT) {
        if (readNumber() == 3) read(1)
        repeat(2) { readNumber() }
        read(1)
        // Scaling matrices are not worth reading, no encoder for live pictures uses them.
        if (read(1) == 1) return null
    }
    readNumber()
    when (readNumber()) {
        0 -> readNumber()
        1 -> {
            read(1)
            repeat(2) { readNumber() }
            repeat(readNumber()) { readNumber() }
        }
    }
    readNumber()
    read(1)
    repeat(2) { readNumber() }
    val onlyFrames = read(1) == 1
    if (!onlyFrames) read(1)
    read(1)
    if (read(1) == 1) repeat(4) { readNumber() }
    val hasUsabilityInformation = read(1) == 1
    if (!hasUsabilityInformation) return null
    if (read(1) == 1 && read(8) == CUSTOM_ASPECT_RATIO) read(32)
    if (read(1) == 1) read(1)
    val hasVideoSignal = read(1) == 1
    if (!hasVideoSignal) return null
    read(4)
    val hasColors = read(1) == 1
    if (!hasColors) return null
    read(16)
    read(8)
}

private const val CUSTOM_ASPECT_RATIO = 255
private val PROFILES_WITH_CHROMA_FORMAT = setOf(100, 110, 122, 244, 44, 83, 86, 118, 128)

/** Reads numbers bit by bit and leaves out the bytes that only prevent start codes. */
private class BitReader(private val data: ByteBuffer, private var index: Int) {
    private var bit = 0
    private var zeros = 0

    fun read(count: Int): Int = (1..count).fold(0) { value, _ -> value shl 1 or readBit() }

    /** An Exp-Golomb code. */
    fun readNumber(): Int {
        var length = 0
        while (readBit() == 0) if (++length > 31) throw IndexOutOfBoundsException()
        return (1 shl length) - 1 + read(length)
    }

    private fun readBit(): Int {
        if (index >= data.limit()) throw IndexOutOfBoundsException()
        if (bit == 0) {
            if (zeros >= 2 && data[index].toInt() == 3) {
                index++
                zeros = 0
            }
            if (index >= data.limit()) throw IndexOutOfBoundsException()
            zeros = if (data[index].toInt() == 0) zeros + 1 else 0
        }
        val value = data[index].toInt() shr (7 - bit) and 1
        if (++bit == 8) {
            bit = 0
            index++
        }
        return value
    }
}
