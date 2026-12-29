package io.github.ichpity.phonewebcam.protocol

import java.nio.ByteBuffer

/** A video packet as the PC reads it. */
class VideoFrame(
    val keyFrame: Boolean,
    val sequence: Long,
    val captureTime: Long,
    val width: Int,
    val height: Int,
    val data: ByteArray,
) {
    companion object {
        fun parse(packet: Packet): VideoFrame {
            if (packet.payload.size < 16) throw ProtocolException("Video packet is too short")
            val content = ByteBuffer.wrap(packet.payload)
            return VideoFrame(
                keyFrame = packet.flags and 1 != 0,
                sequence = content.getInt().toLong() and 0xFFFFFFFF,
                captureTime = content.getLong(),
                width = content.getShort().toInt() and 0xFFFF,
                height = content.getShort().toInt() and 0xFFFF,
                data = ByteArray(content.remaining()).also(content::get),
            )
        }
    }
}
