package io.github.ichpity.phonewebcam.protocol

import java.nio.ByteBuffer
import java.nio.ByteOrder

/** An audio packet as the PC reads it. */
class AudioFrame(val position: Long, val captureTime: Long, val samples: ShortArray) {
    companion object {
        fun parse(packet: Packet): AudioFrame {
            val size = packet.payload.size - 16
            if (size < 2 || size % 2 != 0) throw ProtocolException("Audio packet without whole samples")
            val content = ByteBuffer.wrap(packet.payload)
            return AudioFrame(
                position = content.getLong(),
                captureTime = content.getLong(),
                samples = ShortArray(size / 2).also(content.order(ByteOrder.LITTLE_ENDIAN).asShortBuffer()::get),
            )
        }
    }
}
