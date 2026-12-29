package io.github.ichpity.phonewebcam.protocol

import java.io.DataInputStream
import java.io.InputStream
import java.nio.ByteBuffer

/** A message as it travels: the 8-byte header of protocol/PROTOCOL.md and its payload. */
class Packet(val type: Int, val flags: Int, val payload: ByteArray) {

    companion object {
        const val CONTROL = 1
        const val VIDEO = 2
        const val MAX_CONTROL_PAYLOAD = 65_536
        const val MAX_PAYLOAD = 4_194_304

        /** Size of everything in front of the access unit in a video packet. */
        const val VIDEO_OVERHEAD = 24

        private const val KEY_FRAME = 0x01

        /** A complete control packet, ready to send. */
        fun control(message: Message): ByteArray {
            val payload = message.toJsonBytes()
            return header(CONTROL, 0, payload.size).put(payload).array()
        }

        /** A complete video packet, ready to send. [accessUnit] parts are H.264 in Annex B format. */
        fun video(
            keyFrame: Boolean,
            sequence: Long,
            captureTime: Long,
            width: Int,
            height: Int,
            vararg accessUnit: ByteBuffer,
        ): ByteArray {
            val packet = header(VIDEO, if (keyFrame) KEY_FRAME else 0, VIDEO_OVERHEAD - HEADER + accessUnit.sumOf { it.remaining() })
                .putInt(sequence.toInt())
                .putLong(captureTime)
                .putShort(width.toShort())
                .putShort(height.toShort())
            accessUnit.forEach(packet::put)
            return packet.array()
        }

        internal const val HEADER = 8

        private fun header(type: Int, flags: Int, size: Int): ByteBuffer =
            ByteBuffer.allocate(HEADER + size).put(type.toByte()).put(flags.toByte()).putShort(0).putInt(size)
    }
}

/** Reads packets and enforces the limits of the framing. */
class PacketReader(input: InputStream) {
    private val input = DataInputStream(input.buffered(64 * 1024))

    /**
     * Returns the next packet, or null when the other side has closed the connection.
     * In a session, packets of an unknown type are skipped. Before that only control messages are allowed.
     */
    fun read(inSession: () -> Boolean): Packet? {
        while (true) {
            val type = input.read()
            if (type < 0) return null
            val flags = input.readUnsignedByte()
            input.readUnsignedShort()
            val size = input.readInt()
            if (size !in 0..if (type == Packet.CONTROL) Packet.MAX_CONTROL_PAYLOAD else Packet.MAX_PAYLOAD) {
                throw ProtocolException("Packet of type $type is too large")
            }
            if (type != Packet.CONTROL && !inSession()) throw ProtocolException("Packet of type $type before the session")
            if (type == Packet.CONTROL || type == Packet.VIDEO) {
                return Packet(type, flags, ByteArray(size).also(input::readFully))
            }
            skip(size)
        }
    }

    private fun skip(size: Int) {
        var left = size.toLong()
        while (left > 0) {
            val skipped = input.skip(left)
            if (skipped <= 0) {
                input.readByte()
                left--
            } else {
                left -= skipped
            }
        }
    }
}
