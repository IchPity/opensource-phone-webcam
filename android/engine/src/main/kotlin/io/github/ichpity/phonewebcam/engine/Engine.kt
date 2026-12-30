package io.github.ichpity.phonewebcam.engine

import android.Manifest
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.hardware.camera2.CameraManager
import android.os.Build
import android.os.Handler
import android.os.HandlerThread
import android.os.SystemClock
import android.provider.Settings
import android.util.Log
import android.view.Surface
import io.github.ichpity.phonewebcam.engine.camera.Camera
import io.github.ichpity.phonewebcam.engine.camera.CameraControls
import io.github.ichpity.phonewebcam.engine.camera.CameraSource
import io.github.ichpity.phonewebcam.engine.camera.CameraWish
import io.github.ichpity.phonewebcam.engine.camera.catalog
import io.github.ichpity.phonewebcam.engine.camera.readLenses
import io.github.ichpity.phonewebcam.engine.device.DeviceMonitor
import io.github.ichpity.phonewebcam.engine.device.GravitySensor
import io.github.ichpity.phonewebcam.engine.device.Heat
import io.github.ichpity.phonewebcam.engine.device.StayAwake
import io.github.ichpity.phonewebcam.engine.microphone.Microphone
import io.github.ichpity.phonewebcam.engine.microphone.PhoneMicrophone
import io.github.ichpity.phonewebcam.engine.microphone.SoundSource
import io.github.ichpity.phonewebcam.engine.picture.Look
import io.github.ichpity.phonewebcam.engine.picture.PictureStage
import io.github.ichpity.phonewebcam.engine.server.Announcement
import io.github.ichpity.phonewebcam.engine.server.Announcer
import io.github.ichpity.phonewebcam.engine.server.PcConnection
import io.github.ichpity.phonewebcam.engine.server.ServerHost
import io.github.ichpity.phonewebcam.engine.server.TAG
import io.github.ichpity.phonewebcam.engine.server.TlsServer
import io.github.ichpity.phonewebcam.engine.server.WebcamServer
import io.github.ichpity.phonewebcam.engine.server.keepBuffersShort
import io.github.ichpity.phonewebcam.engine.server.loadIdentity
import io.github.ichpity.phonewebcam.engine.server.localAddresses
import io.github.ichpity.phonewebcam.engine.server.mayUseLocalNetwork
import io.github.ichpity.phonewebcam.engine.video.Encoders
import io.github.ichpity.phonewebcam.engine.video.VideoFormat
import io.github.ichpity.phonewebcam.engine.video.VideoStream
import io.github.ichpity.phonewebcam.engine.video.automaticBitrate
import io.github.ichpity.phonewebcam.protocol.ByeReason
import io.github.ichpity.phonewebcam.protocol.ErrorCode
import io.github.ichpity.phonewebcam.protocol.Facing
import io.github.ichpity.phonewebcam.protocol.Fingerprint
import io.github.ichpity.phonewebcam.protocol.Message
import io.github.ichpity.phonewebcam.protocol.MicrophoneState
import io.github.ichpity.phonewebcam.protocol.Pairing
import io.github.ichpity.phonewebcam.protocol.PhoneOrientation
import io.github.ichpity.phonewebcam.protocol.PictureSize
import io.github.ichpity.phonewebcam.protocol.Position
import io.github.ichpity.phonewebcam.protocol.QrCode
import io.github.ichpity.phonewebcam.protocol.SettingsChange
import io.github.ichpity.phonewebcam.protocol.StreamProblem
import io.github.ichpity.phonewebcam.protocol.Thermal
import io.github.ichpity.phonewebcam.protocol.VersionRange
import io.github.ichpity.phonewebcam.protocol.apply
import io.github.ichpity.phonewebcam.protocol.displayName
import io.github.ichpity.phonewebcam.protocol.fitTo
import io.github.ichpity.phonewebcam.protocol.readChange
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import java.io.File
import java.security.GeneralSecurityException
import java.security.ProviderException
import java.util.concurrent.atomic.AtomicInteger
import kotlin.math.abs

/**
 * Puts all parts together. Everything that is decided here is decided on one thread, and [update] is the only place
 * that switches camera, encoder and microphone on and off.
 */
internal class Engine(private val context: Context) : WebcamEngine {
    private val thread = HandlerThread("engine").apply { start() }
    private val handler = Handler(thread.looper)
    private val currentState = MutableStateFlow(EngineState())
    override val state: StateFlow<EngineState> = currentState.asStateFlow()

    /** Lets tests use a sound of their own instead of recording a room. */
    @Volatile
    var openMicrophone: () -> SoundSource = ::PhoneMicrophone
    private val microphone = Microphone({ openMicrophone() }, onChanged = { handler.post(::publish) })
    override val microphoneLevel by microphone::level

    /** What the user wants. Set on the main thread, and without any detour: off is off. */
    @Volatile
    var isOn = false
        private set

    // Everything below belongs to the thread.
    private val store by lazy { Store(File(context.noBackupFilesDir, "engine.json")) }
    private val phone = PhoneOrientation()
    private val stage = PictureStage(phone, onPicture = { source.onPicture() })
    private val source: CameraSource = CameraSource(context, stage) { handler.post { onCameraChanged(it) } }
    private val gravity = GravitySensor(context, phone, handler)
    private val device = DeviceMonitor(context, handler, onChanged = ::update)
    private val awake = StayAwake(context)
    private val announcer = Announcer(context, handler)

    private var cameras = emptyList<Camera>()
    private var camera = CameraSource.State()
    private var isPermissionMissing = false
    private var isAppVisible = false
    private var preview: Surface? = null

    private var server: WebcamServer? = null
    private var port: Int? = null
    private var serverProblem: ServerProblem? = null
    private var addresses = emptyList<String>()
    private var pairing: PairingRequest? = null
    private var invitation: QrCode.Invitation? = null

    private var session: PcConnection? = null
    private val waitingRequests = AtomicInteger()

    /** The PC has sent `start`. */
    private var isStarted = false

    /** The PC has sent `start_audio`. */
    private var isSoundWanted = false

    /** Switched on by the user, and Android agrees. */
    private var mayUseMicrophone = false
    private var stream: VideoStream? = null
    private var isEncoderFailing = false
    private var measuredFps = 0.0

    private var sentStatus: Message.Status? = null
    private var statusSentMs = 0L
    private var secondStartedMs = 0L

    init {
        handler.post {
            readCameras()
            update()
        }
    }

    // What the user interface calls.

    override fun switchOn() {
        if (isOn) return
        if (!isGranted(Manifest.permission.CAMERA)) {
            handler.post {
                isPermissionMissing = true
                publish()
            }
            return
        }
        try {
            context.startForegroundService(Intent(context, WebcamService::class.java))
        } catch (e: IllegalStateException) {
            Log.w(TAG, "Cannot switch on while the app is not visible: ${e.message}")
            return
        }
        isOn = true
        handler.post(::start)
    }

    private fun isGranted(permission: String) = context.checkSelfPermission(permission) == PackageManager.PERMISSION_GRANTED

    override fun switchOff() {
        isOn = false
        handler.post(::stop)
    }

    override fun setWifiAllowed(allowed: Boolean) {
        handler.post {
            if (allowed == store.wifiAllowed && serverProblem == null) return@post
            store.wifiAllowed = allowed
            save()
            if (!allowed) session?.let { if (it.link == Link.WIFI) server?.disconnect(it.fingerprint, ByeReason.OFF) }
            if (isOn) listen()
            publish()
        }
    }

    override fun setMicrophoneAllowed(allowed: Boolean) {
        handler.post {
            if (allowed != store.microphoneAllowed) {
                store.microphoneAllowed = allowed
                save()
            }
            // Even without a change: the user may just have given the permission.
            update()
        }
    }

    override fun change(change: SettingsChange) {
        handler.post { applyChange(change) }
    }

    override fun attachPreview(surface: Surface, width: Int, height: Int) {
        stage.attachPreview(surface)
        handler.post {
            preview = surface
            update()
        }
    }

    override fun detachPreview(surface: Surface) {
        stage.detachPreview(surface)
        handler.post {
            if (preview === surface) preview = null
            update()
        }
    }

    override fun setAppVisible(visible: Boolean) {
        handler.post {
            isAppVisible = visible
            server?.pairing?.setAppVisible(visible)
            update()
        }
    }

    override fun answerPairing(request: PairingRequest, allow: Boolean) {
        handler.post { server?.pairing?.answer(request, allow) }
    }

    override fun acceptQrCode(text: String): QrCodeResult = when (val code = QrCode.parse(text)) {
        is QrCode.Invitation -> {
            handler.post { if (isOn) server?.pairing?.expect(code) }
            QrCodeResult.ACCEPTED
        }
        QrCode.NotOurs -> QrCodeResult.NOT_OURS
        QrCode.NewerVersion -> QrCodeResult.NEWER_VERSION
    }

    override fun cancelQrCode() {
        handler.post { server?.pairing?.expect(null) }
    }

    override fun disconnectPc() {
        handler.post { session?.let { server?.disconnect(it.fingerprint, ByeReason.USER) } }
    }

    override fun forgetPc(id: String) {
        handler.post {
            store.removePc(id)
            save()
            server?.disconnect(Fingerprint(id), ByeReason.UNPAIRED)
            publish()
        }
    }

    // On and off.

    private fun start() {
        if (!isOn) return
        isPermissionMissing = false
        if (cameras.isEmpty()) readCameras()
        listen()
        update()
    }

    private fun stop() {
        if (isOn) return
        isPermissionMissing = false
        server?.stop()
        port = null
        serverProblem = null
        announce()
        update()
    }

    private fun readCameras() {
        val manager = context.getSystemService(CameraManager::class.java)
        cameras = catalog(readLenses(manager), canEncode = { Encoders.forFormat(it).isNotEmpty() })
        store.settings = store.settings.fitTo(cameras.map { it.info })
    }

    private fun listen() {
        val isNetworkMissing = store.wifiAllowed && !mayUseLocalNetwork(context)
        val server = server ?: createServer()
        val result = server?.listen(network = store.wifiAllowed && !isNetworkMissing)
        port = result?.port
        serverProblem = when {
            result == null -> ServerProblem.FAILED
            result.problem != null -> result.problem
            isNetworkMissing -> ServerProblem.NO_LOCAL_NETWORK_PERMISSION
            else -> null
        }
        addresses = localAddresses()
        announce()
        continueTicking()
    }

    private fun createServer(): WebcamServer? = try {
        WebcamServer(TlsServer(loadIdentity(), null), host, tune = ::keepBuffersShort).also {
            it.pairing.setAppVisible(isAppVisible)
            server = it
        }
    } catch (e: GeneralSecurityException) {
        Log.w(TAG, "The key store does not work: ${e.message}")
        null
    } catch (e: ProviderException) {
        Log.w(TAG, "The key store does not work: ${e.message}")
        null
    }

    private fun announce() {
        val port = port
        val isInNetwork = isOn && store.wifiAllowed && serverProblem == null && port != null
        announcer.announce(
            if (isInNetwork) Announcement(name, port, server!!.tls.fingerprint.discoveryId, invitation?.let { Pairing.tag(it.secret) }) else null,
        )
    }

    // The way of the pictures.

    private val heat get() = device.heat
    private val format get() = store.settings.run { VideoFormat(PictureSize(width, height), fps) }

    /** Somebody wants to see something. Android takes the surface away only seconds after the app was left. */
    private val isWanted get() = isOn && (isStarted || preview != null && isAppVisible)

    /** The side of the phone where the picture is taken, because this is where somebody speaks. */
    private val side get() = cameras.find { it.info.id == store.settings.camera }?.info?.facing ?: Facing.BACK

    /** Brings everything in line with what is wanted now. */
    private fun update() {
        val settings = store.settings
        val format = format
        device.isOn = isOn
        gravity.isOn = isAppVisible || isWanted
        stage.look = Look(format.size, settings.orientation, settings.tilt, settings.framing, settings.mirror)
        source.want(if (isWanted && heat != Heat.TOO_HOT) wish(format) else null)

        val session = session
        if (isOn && isStarted && session != null) {
            val bitrate = if (settings.bitrate > 0) settings.bitrate else automaticBitrate(format)
            session.bitrateLimit = (bitrate * heat.bitrateShare).toInt()
            val stream = stream ?: VideoStream(stage, session, onFailing = { handler.post { onEncoderChanged(it) } }).also { stream = it }
            stream.use(format.takeIf { heat != Heat.TOO_HOT }, heat.maxFps)
        } else {
            stream?.close()
            stream = null
            isEncoderFailing = false
            measuredFps = 0.0
        }
        mayUseMicrophone = isOn && store.microphoneAllowed && isGranted(Manifest.permission.RECORD_AUDIO)
        microphone.want(session.takeIf { mayUseMicrophone && isSoundWanted }, side)
        publish()
        continueTicking()
    }

    private fun wish(format: VideoFormat): CameraWish? {
        val settings = store.settings
        val camera = cameras.find { it.info.id == settings.camera } ?: return null
        val capture = camera.capture(format) ?: return null
        val fps = if (capture.fps.last <= heat.maxFps) capture.fps else camera.lens.slowerFps(heat.maxFps) ?: capture.fps
        return CameraWish(camera.lens, capture.size, CameraControls(fps, settings.zoom, settings.exposure, settings.torch, settings.focus))
    }

    private fun onCameraChanged(state: CameraSource.State) {
        camera = state
        publish()
    }

    private fun onEncoderChanged(isFailing: Boolean) {
        isEncoderFailing = isFailing && stream != null
        publish()
    }

    /** Returns the names of the settings that are not available. */
    private fun applyChange(change: SettingsChange): List<String> {
        val (settings, unsupported) = store.settings.apply(change, cameras.map { it.info })
        if (settings != store.settings) {
            store.settings = settings
            save()
            update()
        }
        session?.send(Message.Settings(settings))
        return unsupported
    }

    // The connected PC.

    private val name by lazy {
        displayName(Settings.Global.getString(context.contentResolver, Settings.Global.DEVICE_NAME) ?: Build.MODEL).ifEmpty { "Phone" }
    }

    /** The calls come from the threads of the server and are only passed on, in the right order. */
    private val host = object : ServerHost {
        override val hello by lazy {
            val version = context.packageManager.getPackageInfo(context.packageName, 0).versionName.orEmpty()
            Message.Hello(VersionRange.SUPPORTED, name, version, "${Build.MANUFACTURER} ${Build.MODEL}", "Android ${Build.VERSION.RELEASE}")
        }

        override fun microseconds() = SystemClock.elapsedRealtimeNanos() / 1000

        override fun isPaired(pc: Fingerprint) = store.pairedPcs.any { it.id == pc.hex }

        override fun onPaired(pc: Fingerprint, name: String) {
            store.addPc(PairedPc(pc.hex, name, lastConnected = null))
            handler.post(::savePcs)
        }

        override fun onUnpaired(pc: Fingerprint) {
            store.removePc(pc.hex)
            handler.post(::savePcs)
        }

        override fun onPairingChanged(request: PairingRequest?, invitation: QrCode.Invitation?) {
            handler.post {
                pairing = request
                this@Engine.invitation = invitation
                announce()
                publish()
            }
        }

        override fun onSessionStarted(session: PcConnection) {
            handler.post { welcome(session) }
        }

        override fun onRequest(session: PcConnection, message: Message) {
            if (waitingRequests.incrementAndGet() > MOST_WAITING_REQUESTS) {
                session.end(Message.Error(ErrorCode.INTERNAL, "Too many requests at once", fatal = true))
            }
            handler.post {
                waitingRequests.decrementAndGet()
                if (session === this@Engine.session) answer(session, message)
            }
        }

        override fun onSessionEnded(session: PcConnection) {
            handler.post { if (session === this@Engine.session) dismiss() }
        }
    }

    private fun savePcs() {
        save()
        publish()
    }

    private fun welcome(session: PcConnection) {
        if (!isOn) return
        dismiss()
        this.session = session
        store.addPc(session.pc.run { PairedPc(id, name, System.currentTimeMillis()) })
        save()
        session.send(Message.Capabilities(gravity.isAvailable, cameras.map { it.info }))
        session.send(Message.Settings(store.settings))
        update()
    }

    private fun dismiss() {
        session = null
        sentStatus = null
        isStarted = false
        isSoundWanted = false
        awake.mayRest()
        update()
    }

    private fun answer(session: PcConnection, message: Message) {
        when (message) {
            Message.Start, Message.Stop -> {
                isStarted = message == Message.Start
                sentStatus = null
                update()
            }
            Message.StartAudio, Message.StopAudio -> {
                isSoundWanted = message == Message.StartAudio
                sentStatus = null
                update()
            }
            Message.KeyFrame -> stream?.requestKeyFrame()
            is Message.ChangeSettings -> {
                val (change, unknown) = readChange(message.settings)
                val unsupported = unknown + applyChange(change)
                if (unsupported.isNotEmpty()) {
                    session.send(Message.Error(ErrorCode.UNSUPPORTED_SETTING, "Not available: ${unsupported.joinToString()}", fatal = false))
                }
            }
            else -> Unit
        }
    }

    // What the others get to know.

    private val problem: StreamProblem?
        get() = when {
            isPermissionMissing -> StreamProblem.CAMERA_PERMISSION
            !isWanted -> null
            heat == Heat.TOO_HOT -> StreamProblem.TOO_HOT
            cameras.isEmpty() -> StreamProblem.CAMERA_FAILED
            camera.problem != null -> camera.problem
            isEncoderFailing -> StreamProblem.ENCODER_FAILED
            else -> null
        }

    private val isStreaming get() = isOn && isStarted && problem == null

    private val microphoneState get() = if (mayUseMicrophone) microphone.state else MicrophoneState.OFF

    private val thermal
        get() = when (heat) {
            Heat.NORMAL -> Thermal.NORMAL
            Heat.WARM -> Thermal.WARM
            Heat.HOT, Heat.TOO_HOT -> Thermal.HOT
        }

    private fun publish() {
        val reading = if (gravity.isOn) phone.reading else PhoneOrientation.Reading(Position.UNKNOWN, null)
        currentState.value = EngineState(
            on = isOn,
            wifiAllowed = store.wifiAllowed,
            serverProblem = serverProblem,
            addresses = if (isOn && store.wifiAllowed && serverProblem == null) addresses else emptyList(),
            port = port,
            pc = session?.pc,
            pairing = pairing,
            expectedPc = invitation?.pcName,
            pairedPcs = store.pairedPcs,
            cameras = cameras.map { it.info },
            settings = store.settings,
            streaming = isStreaming,
            cameraActive = camera.isOpen,
            problem = problem,
            microphoneAllowed = store.microphoneAllowed,
            microphone = microphoneState,
            soundWanted = isSoundWanted,
            measuredFps = measuredFps,
            bitrate = if (isStreaming) session?.bitrate ?: 0 else 0,
            position = reading.position,
            angle = reading.angle,
            thermal = thermal,
        )
        sendStatus()
    }

    /** Changes that matter are sent at once, the angle while it changes, and everything else once per second. */
    private fun sendStatus() {
        val session = session ?: return
        val new = status(session)
        val old = sentStatus
        val age = SystemClock.elapsedRealtime() - statusSentMs
        val isDue = when {
            old == null || age >= STATUS_MS -> true
            new.streaming != old.streaming || new.problem != old.problem || new.position != old.position || new.thermal != old.thermal -> true
            new.width != old.width || new.height != old.height || new.fps != old.fps -> true
            new.microphone != old.microphone -> true
            age < TURNING_STATUS_MS -> false
            else -> differs(new.angle, old.angle) || differs(new.rotation, old.rotation)
        }
        if (!isDue) return
        session.send(new)
        sentStatus = new
        statusSentMs = SystemClock.elapsedRealtime()
    }

    private fun status(session: PcConnection): Message.Status {
        val format = stream?.format ?: format
        val reading = phone.reading
        return Message.Status(
            streaming = isStreaming,
            width = format.size.width,
            height = format.size.height,
            fps = minOf(format.fps, heat.maxFps),
            bitrate = session.bitrate,
            measuredFps = measuredFps,
            dropped = stream?.dropped ?: 0,
            position = reading.position,
            angle = reading.angle?.round(),
            rotation = stage.rotation.round(),
            battery = device.battery,
            charging = device.isCharging,
            thermal = thermal,
            problem = problem,
            microphone = microphoneState,
        )
    }

    private fun differs(a: Double?, b: Double?) = if (a == null || b == null) a != b else abs(a - b) >= 1

    private fun Double.round() = Math.round(this * 10) / 10.0

    // Regular work.

    /** Keeps [tick] running as long as there is something to do. */
    private fun continueTicking() {
        if (!isTicking) {
            isTicking = true
            handler.post(tick)
        }
    }

    private var isTicking = false

    private val tick = object : Runnable {
        override fun run() {
            val isBusy = session != null || isAppVisible || camera.isOpen
            isTicking = isBusy || serverProblem != null
            if (!isTicking) return
            val now = SystemClock.elapsedRealtime()
            if (now - secondStartedMs >= 1000) {
                secondStartedMs = now
                everySecond()
            }
            publish()
            handler.postDelayed(this, if (isBusy) TICK_MS else RETRY_MS)
        }
    }

    private fun everySecond() {
        measuredFps = stream?.measuredFps?.round() ?: 0.0
        session?.let { awake.stayAwake(withWifi = it.link == Link.WIFI) }
        if (!isOn) return
        if (serverProblem != null) retryListening() else if (store.wifiAllowed && isAppVisible) addresses = localAddresses()
    }

    private fun retryListening() {
        // Listening again would not help as long as the user has not allowed it.
        if (serverProblem != ServerProblem.NO_LOCAL_NETWORK_PERMISSION || mayUseLocalNetwork(context)) listen()
    }

    private fun save() {
        handler.removeCallbacks(writeStore)
        handler.postDelayed(writeStore, SAVE_DELAY_MS)
    }

    private val writeStore = Runnable { store.save() }

    private companion object {
        const val STATUS_MS = 1000
        const val TURNING_STATUS_MS = 100
        const val TICK_MS = 66L
        const val RETRY_MS = 3000L

        /** Far more than somebody with a mouse can cause while the engine is busy for a moment. */
        const val MOST_WAITING_REQUESTS = 300

        /** While a slider moves there are many changes in a row. */
        const val SAVE_DELAY_MS = 300L
    }
}
