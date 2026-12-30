package io.github.ichpity.phonewebcam.engine

import android.content.Context
import android.view.Surface
import io.github.ichpity.phonewebcam.protocol.CameraInfo
import io.github.ichpity.phonewebcam.protocol.MicrophoneState
import io.github.ichpity.phonewebcam.protocol.Position
import io.github.ichpity.phonewebcam.protocol.SettingsChange
import io.github.ichpity.phonewebcam.protocol.StreamProblem
import io.github.ichpity.phonewebcam.protocol.StreamSettings
import io.github.ichpity.phonewebcam.protocol.Thermal
import kotlinx.coroutines.flow.StateFlow

/**
 * Everything the user interface needs. Call it from the main thread; no call blocks.
 *
 * The camera runs while the engine is on and either a PC streams or a preview is attached.
 * The microphone only runs while the engine is on, the user has allowed it and a PC asks for sound.
 */
interface WebcamEngine {
    val state: StateFlow<EngineState>

    /** How loud the microphone is right now, from 0 to 1. Made for a level display: cheap enough to be read for every frame. */
    val microphoneLevel: Float

    /** Starts the foreground service and the server. Needs the camera permission and a visible app. */
    fun switchOn()

    fun switchOff()

    /** Also listen on the local network, not only on USB. Needs ACCESS_LOCAL_NETWORK from Android 17 on. */
    fun setWifiAllowed(allowed: Boolean)

    /** Lets the PC use the microphone. To allow it, the app needs RECORD_AUDIO and has to be visible. */
    fun setMicrophoneAllowed(allowed: Boolean)

    fun change(change: SettingsChange)

    /** Shows exactly the picture the PC gets. Call again when the size of the surface changes. */
    fun attachPreview(surface: Surface, width: Int, height: Int)

    /** Returns after the engine has stopped drawing to the surface. */
    fun detachPreview(surface: Surface)

    /** Pairing is only possible while the app is on the screen. */
    fun setAppVisible(visible: Boolean)

    /** Answers the [request] that was shown to the user. Has no effect if [EngineState.pairing] is another one by now. */
    fun answerPairing(request: PairingRequest, allow: Boolean)

    /** Takes the text of a scanned QR code and waits for that PC, see [EngineState.expectedPc]. */
    fun acceptQrCode(text: String): QrCodeResult

    fun cancelQrCode()

    fun disconnectPc()

    /** Removes a PC from [EngineState.pairedPcs] and disconnects it. */
    fun forgetPc(id: String)

    companion object {
        private var engine: Engine? = null

        /** The app has one engine, which lives as long as its process. */
        @Synchronized
        fun get(context: Context): WebcamEngine = engine ?: Engine(context.applicationContext).also { engine = it }
    }
}

/** A complete picture of the engine. Replaced as a whole on every change. */
data class EngineState(
    val on: Boolean = false,
    val wifiAllowed: Boolean = false,
    /** Set when the server cannot listen, for example because all ports are taken. */
    val serverProblem: ServerProblem? = null,
    /** Addresses the user can type in on the PC, for example "192.168.0.23". Empty without Wi-Fi. */
    val addresses: List<String> = emptyList(),
    val port: Int? = null,
    val pc: ConnectedPc? = null,
    val pairing: PairingRequest? = null,
    /** Name of the PC whose QR code was scanned and that has not connected yet. */
    val expectedPc: String? = null,
    val pairedPcs: List<PairedPc> = emptyList(),
    val cameras: List<CameraInfo> = emptyList(),
    val settings: StreamSettings = StreamSettings(),
    /** A PC receives video right now. */
    val streaming: Boolean = false,
    /** The camera is open, for a PC or for the preview. */
    val cameraActive: Boolean = false,
    val problem: StreamProblem? = null,
    /** The user has switched the microphone on. Stays as it is when the engine is switched off. */
    val microphoneAllowed: Boolean = false,
    val microphone: MicrophoneState = MicrophoneState.OFF,
    /** The PC asks for sound, even if the user has not allowed the microphone. */
    val soundWanted: Boolean = false,
    val measuredFps: Double = 0.0,
    /** kbit/s the encoder is currently aiming for. */
    val bitrate: Int = 0,
    val position: Position = Position.UNKNOWN,
    /** Measured clockwise rotation of the phone in degrees, null when flat or without a sensor. */
    val angle: Double? = null,
    val thermal: Thermal = Thermal.NORMAL,
)

data class ConnectedPc(val id: String, val name: String, val link: Link)

enum class Link { USB, WIFI }

data class PairedPc(val id: String, val name: String, val lastConnected: Long?)

/** A PC that wants to be paired. [code] has six digits; the PC shows the same one. */
data class PairingRequest(val pcName: String, val code: String, val link: Link)

enum class ServerProblem { PORTS_TAKEN, NO_LOCAL_NETWORK_PERMISSION, FAILED }

enum class QrCodeResult { ACCEPTED, NOT_OURS, NEWER_VERSION }
