package io.github.ichpity.phonewebcam.fake

import android.view.Surface
import io.github.ichpity.phonewebcam.engine.ConnectedPc
import io.github.ichpity.phonewebcam.engine.EngineState
import io.github.ichpity.phonewebcam.engine.PairedPc
import io.github.ichpity.phonewebcam.engine.PairingRequest
import io.github.ichpity.phonewebcam.engine.QrCodeResult
import io.github.ichpity.phonewebcam.engine.WebcamEngine
import io.github.ichpity.phonewebcam.protocol.MicrophoneState
import io.github.ichpity.phonewebcam.protocol.SettingsChange
import io.github.ichpity.phonewebcam.protocol.apply
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.update
import kotlin.math.sin

/** Behaves like the webcam, but without a camera, a server or a PC. For tests and for looking at the user interface. */
class FakeWebcamEngine(start: EngineState = DemoStates.off) : WebcamEngine {
    override val state = MutableStateFlow(start)

    private var preview: Preview? = null

    /** A made-up voice that speaks and pauses, as long as the microphone is on. */
    override val microphoneLevel: Float
        get() {
            if (state.value.microphone != MicrophoneState.ON) return 0f
            val seconds = System.nanoTime() / 1e9
            val speaking = sin(seconds * 1.3).coerceAtLeast(0.0)
            return (speaking * (0.6 + 0.4 * sin(seconds * 17))).toFloat()
        }

    /** Changes the state like something that happens outside of the app. */
    fun play(change: EngineState.() -> EngineState) {
        val before = state.value
        state.update { it.change() }
        if (state.value != before) preview?.draw(state.value)
    }

    override fun switchOn() = play { copy(on = true, problem = null, cameraActive = preview != null) }

    override fun switchOff() = play {
        withoutPc().copy(on = false, pairing = null, expectedPc = null, cameraActive = false)
    }

    override fun setWifiAllowed(allowed: Boolean) = play {
        copy(wifiAllowed = allowed, addresses = if (allowed) listOf(DemoStates.ADDRESS) else emptyList())
    }

    override fun setMicrophoneAllowed(allowed: Boolean) = play {
        val running = on && pc != null && soundWanted
        val microphone = when {
            !allowed -> MicrophoneState.OFF
            running -> MicrophoneState.ON
            else -> MicrophoneState.READY
        }
        copy(microphoneAllowed = allowed, microphone = microphone)
    }

    override fun change(change: SettingsChange) = play { copy(settings = settings.apply(change, cameras).settings) }

    override fun attachPreview(surface: Surface, width: Int, height: Int) {
        play { copy(cameraActive = on) }
        preview = Preview(surface, width, height).also { it.draw(state.value) }
    }

    override fun detachPreview(surface: Surface) {
        preview = null
        play { copy(cameraActive = streaming) }
    }

    override fun setAppVisible(visible: Boolean) = Unit

    override fun answerPairing(request: PairingRequest, allow: Boolean) = play {
        if (request != pairing) return@play this
        if (!allow) return@play copy(pairing = null)
        val pc = PairedPc(id = request.code, request.pcName, System.currentTimeMillis())
        copy(pairing = null, pc = ConnectedPc(pc.id, pc.name, request.link), pairedPcs = pairedPcs + pc)
    }

    override fun acceptQrCode(text: String): QrCodeResult {
        if (!text.startsWith("phonewebcam:")) return QrCodeResult.NOT_OURS
        play { copy(expectedPc = DemoStates.PC) }
        return QrCodeResult.ACCEPTED
    }

    override fun cancelQrCode() = play { copy(expectedPc = null) }

    override fun disconnectPc() = play { withoutPc() }

    override fun forgetPc(id: String) = play {
        (if (pc?.id == id) withoutPc() else this).copy(pairedPcs = pairedPcs.filter { it.id != id })
    }

    private fun EngineState.withoutPc() = copy(
        pc = null,
        streaming = false,
        soundWanted = false,
        microphone = if (microphoneAllowed) MicrophoneState.READY else MicrophoneState.OFF,
    )
}
