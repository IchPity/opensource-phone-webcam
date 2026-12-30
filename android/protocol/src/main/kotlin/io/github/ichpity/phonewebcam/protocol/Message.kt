package io.github.ichpity.phonewebcam.protocol

import kotlinx.serialization.EncodeDefault
import kotlinx.serialization.ExperimentalSerializationApi
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.SerializationException
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.modules.SerializersModule
import java.io.IOException

/** The other side broke the rules of the protocol. The text is for logs and contains nothing that was received. */
class ProtocolException(message: String, cause: Throwable? = null) : IOException(message, cause)

/** The control messages of protocol/PROTOCOL.md, in both directions. */
@OptIn(ExperimentalSerializationApi::class)
@Serializable
sealed interface Message {

    @Serializable
    @SerialName("hello")
    data class Hello(
        val protocol: VersionRange,
        val name: String,
        val app: String,
        @EncodeDefault(EncodeDefault.Mode.NEVER) val model: String? = null,
        @EncodeDefault(EncodeDefault.Mode.NEVER) val os: String? = null,
        @EncodeDefault(EncodeDefault.Mode.NEVER) val paired: Boolean? = null,
    ) : Message

    @Serializable
    @SerialName("capabilities")
    data class Capabilities(val orientationSensor: Boolean, val cameras: List<CameraInfo>) : Message

    @Serializable
    @SerialName("settings")
    data class Settings(val settings: StreamSettings) : Message

    /** Stays JSON at first, because one unknown word must not spoil the other settings. See [readChange]. */
    @Serializable
    @SerialName("set")
    data class ChangeSettings(val settings: JsonObject) : Message

    @Serializable
    @SerialName("start")
    data object Start : Message

    @Serializable
    @SerialName("stop")
    data object Stop : Message

    @Serializable
    @SerialName("start_audio")
    data object StartAudio : Message

    @Serializable
    @SerialName("stop_audio")
    data object StopAudio : Message

    @Serializable
    @SerialName("keyframe")
    data object KeyFrame : Message

    @Serializable
    @SerialName("status")
    data class Status(
        val streaming: Boolean,
        val width: Int,
        val height: Int,
        val fps: Int,
        val bitrate: Int,
        val measuredFps: Double,
        val dropped: Long,
        val position: Position,
        val angle: Double?,
        val rotation: Double,
        val battery: Int,
        val charging: Boolean,
        val thermal: Thermal,
        val problem: StreamProblem?,
        val microphone: MicrophoneState = MicrophoneState.OFF,
    ) : Message

    @Serializable
    @SerialName("ping")
    data class Ping(val id: Long, val time: Long) : Message

    @Serializable
    @SerialName("pong")
    data class Pong(val id: Long, val time: Long, val received: Long) : Message

    @Serializable
    @SerialName("error")
    data class Error(val code: String, val message: String, val fatal: Boolean) : Message

    @Serializable
    @SerialName("bye")
    data class Bye(val reason: String) : Message

    @Serializable
    @SerialName("pair_request")
    data class PairRequest(
        val method: String,
        @EncodeDefault(EncodeDefault.Mode.NEVER) val commitment: String? = null,
        @EncodeDefault(EncodeDefault.Mode.NEVER) val proof: String? = null,
    ) : Message

    @Serializable
    @SerialName("pair_challenge")
    data class PairChallenge(val nonce: String) : Message

    @Serializable
    @SerialName("pair_reveal")
    data class PairReveal(val nonce: String) : Message

    @Serializable
    @SerialName("pair_result")
    data class PairResult(
        val ok: Boolean,
        @EncodeDefault(EncodeDefault.Mode.NEVER) val reason: String? = null,
        @EncodeDefault(EncodeDefault.Mode.NEVER) val proof: String? = null,
    ) : Message

    /** Any type that this version does not know. */
    @Serializable
    data object Unknown : Message

    companion object {
        /** Reads the payload of a control message. */
        fun parse(payload: ByteArray): Message = try {
            val text = payload.decodeToString(throwOnInvalidSequence = true)
            checkNesting(text)
            val content = json.parseToJsonElement(text) as? JsonObject
                ?: throw ProtocolException("Control message is not an object")
            if ((content["type"] as? JsonPrimitive)?.isString != true) {
                throw ProtocolException("Control message without a type")
            }
            json.decodeFromJsonElement(serializer(), content)
        } catch (e: CharacterCodingException) {
            throw ProtocolException("Control message is not UTF-8", e)
        } catch (e: SerializationException) {
            // The original exception quotes the message, which must not get into logs.
            throw ProtocolException("Malformed control message")
        }
    }
}

object ErrorCode {
    const val INCOMPATIBLE_VERSION = "incompatible_version"
    const val BAD_MESSAGE = "bad_message"
    const val NOT_PAIRED = "not_paired"
    const val PAIRING_FAILED = "pairing_failed"
    const val BUSY = "busy"
    const val UNSUPPORTED_SETTING = "unsupported_setting"
    const val INTERNAL = "internal"
}

object ByeReason {
    const val USER = "user"
    const val OFF = "off"
    const val REPLACED = "replaced"
    const val UNPAIRED = "unpaired"
}

@Serializable
data class VersionRange(val min: Int, val max: Int) {
    /** The highest version that both sides support, or null. */
    fun common(other: VersionRange): Int? = minOf(max, other.max).takeIf { it >= maxOf(min, other.min) }

    companion object {
        val SUPPORTED = VersionRange(1, 1)
    }
}

internal val json = Json {
    ignoreUnknownKeys = true
    encodeDefaults = true
    serializersModule = SerializersModule {
        polymorphicDefaultDeserializer(Message::class) { Message.Unknown.serializer() }
    }
}

internal fun Message.toJsonBytes(): ByteArray =
    json.encodeToString(Message.serializer(), this).encodeToByteArray()

/** The JSON parser is recursive, so deep nesting would overflow the stack. */
private fun checkNesting(text: String) {
    var depth = 0
    var inString = false
    var escaped = false
    for (char in text) {
        when {
            escaped -> escaped = false
            inString -> when (char) {
                '\\' -> escaped = true
                '"' -> inString = false
            }
            char == '"' -> inString = true
            char == '{' || char == '[' -> if (++depth > MAX_NESTING) throw ProtocolException("Control message is nested too deeply")
            char == '}' || char == ']' -> depth--
        }
    }
}

private const val MAX_NESTING = 16
