package io.github.ichpity.phonewebcam.fake

import io.github.ichpity.phonewebcam.engine.ConnectedPc
import io.github.ichpity.phonewebcam.engine.EngineState
import io.github.ichpity.phonewebcam.engine.Link
import io.github.ichpity.phonewebcam.engine.PairedPc
import io.github.ichpity.phonewebcam.engine.PairingRequest
import io.github.ichpity.phonewebcam.engine.ServerProblem
import io.github.ichpity.phonewebcam.protocol.CameraInfo
import io.github.ichpity.phonewebcam.protocol.CameraKind
import io.github.ichpity.phonewebcam.protocol.ExposureRange
import io.github.ichpity.phonewebcam.protocol.Facing
import io.github.ichpity.phonewebcam.protocol.MicrophoneState
import io.github.ichpity.phonewebcam.protocol.Position
import io.github.ichpity.phonewebcam.protocol.StreamProblem
import io.github.ichpity.phonewebcam.protocol.Thermal
import io.github.ichpity.phonewebcam.protocol.VideoMode
import io.github.ichpity.phonewebcam.protocol.ZoomRange

/** What the webcam can be up to. */
object DemoStates {
    const val PC = "Office PC"
    const val ADDRESS = "192.168.0.23"
    private const val DAY_MILLIS = 86_400_000L

    val mainCamera = CameraInfo(
        id = "0",
        Facing.BACK,
        CameraKind.MAIN,
        focalLength = 26,
        ZoomRange(1.0, 8.0),
        ExposureRange(-2.0, 2.0, 0.1),
        torch = true,
        listOf(
            VideoMode(1280, 720, listOf(30, 60)),
            VideoMode(1920, 1080, listOf(30, 60)),
            VideoMode(3840, 2160, listOf(30)),
        ),
    )
    val wideCamera = mainCamera.copy(id = "2", kind = CameraKind.ULTRAWIDE, focalLength = 13, torch = false)

    /** Can do as little as possible. */
    val frontCamera = CameraInfo(
        id = "1",
        Facing.FRONT,
        CameraKind.FRONT,
        focalLength = 24,
        ZoomRange(1.0, 1.0),
        ExposureRange(0.0, 0.0, 0.0),
        torch = false,
        listOf(VideoMode(1280, 720, listOf(30))),
    )

    val off = EngineState(
        cameras = listOf(mainCamera, wideCamera, frontCamera),
        position = Position.UP,
        angle = 0.0,
        pairedPcs = listOf(
            PairedPc("office", PC, System.currentTimeMillis()),
            PairedPc("laptop", "Laptop in the living room", System.currentTimeMillis() - 12 * DAY_MILLIS),
        ),
    )
    val ready = off.copy(on = true, port = 47653, cameraActive = true)
    val wifi = ready.copy(wifiAllowed = true, addresses = listOf(ADDRESS))
    val connected = ready.copy(pc = ConnectedPc("office", PC, Link.USB))
    val live = connected.copy(streaming = true, measuredFps = 30.0, bitrate = 4000)
    val sound = live.copy(microphoneAllowed = true, microphone = MicrophoneState.ON, soundWanted = true)
    val pairing = wifi.copy(pairedPcs = emptyList(), pairing = PairingRequest(PC, "048213", Link.WIFI))

    /** By name, to open them from the command line, see [io.github.ichpity.phonewebcam.DemoActivity]. */
    val all: Map<String, EngineState> = mapOf(
        "off" to off,
        "no_permission" to off.copy(problem = StreamProblem.CAMERA_PERMISSION),
        "ready" to ready,
        "wifi" to wifi,
        "expected" to wifi.copy(expectedPc = PC),
        "connected" to connected,
        "live" to live,
        "sound" to sound,
        "sound_only" to sound.copy(streaming = false),
        "sound_wanted" to live.copy(soundWanted = true),
        "microphone_ready" to live.copy(microphoneAllowed = true, microphone = MicrophoneState.READY),
        "microphone_silenced" to sound.copy(microphone = MicrophoneState.SILENCED),
        "microphone_failed" to sound.copy(microphone = MicrophoneState.FAILED),
        "pairing" to pairing,
        "in_use" to live.copy(streaming = false, problem = StreamProblem.CAMERA_IN_USE),
        "disabled" to live.copy(streaming = false, problem = StreamProblem.CAMERA_DISABLED),
        "camera_failed" to live.copy(streaming = false, problem = StreamProblem.CAMERA_FAILED),
        "encoder_failed" to live.copy(streaming = false, problem = StreamProblem.ENCODER_FAILED),
        "too_hot" to live.copy(streaming = false, problem = StreamProblem.TOO_HOT, thermal = Thermal.HOT),
        "hot" to live.copy(thermal = Thermal.HOT),
        "ports_taken" to ready.copy(serverProblem = ServerProblem.PORTS_TAKEN, port = null),
        "no_network" to wifi.copy(serverProblem = ServerProblem.NO_LOCAL_NETWORK_PERMISSION, addresses = emptyList()),
    )
}
