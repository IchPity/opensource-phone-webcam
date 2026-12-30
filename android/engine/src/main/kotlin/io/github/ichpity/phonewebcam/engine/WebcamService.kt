package io.github.ichpity.phonewebcam.engine

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.IBinder
import android.util.Log
import androidx.core.app.NotificationCompat
import androidx.core.app.ServiceCompat
import io.github.ichpity.phonewebcam.engine.server.TAG
import io.github.ichpity.phonewebcam.protocol.MicrophoneState
import io.github.ichpity.phonewebcam.protocol.StreamProblem
import kotlinx.coroutines.MainScope
import kotlinx.coroutines.cancel
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.takeWhile
import kotlinx.coroutines.launch

/** Lets camera and microphone work while the app is not on the screen, and shows in a notification what is going on. */
internal class WebcamService : Service() {
    private val engine by lazy { WebcamEngine.get(this) as Engine }
    private val notifications by lazy { getSystemService(NotificationManager::class.java) }
    private val scope = MainScope()

    /** What Android lets the service do in the background, 0 before the start. */
    private var types = 0

    /** Switched off properly. The user can already have switched on again, which starts a new service. */
    private var isDone = false

    override fun onBind(intent: Intent): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (intent?.action == SWITCH_OFF) engine.switchOff()
        if (types == 0) enterForeground()
        return START_NOT_STICKY
    }

    private fun enterForeground() {
        val channel = NotificationChannel(CHANNEL, getString(R.string.webcam_channel), NotificationManager.IMPORTANCE_LOW)
        channel.setShowBadge(false)
        notifications.createNotificationChannel(channel)
        if (!show(engine.state.value, ServiceInfo.FOREGROUND_SERVICE_TYPE_CAMERA)) return stopSelf()
        scope.launch {
            // The camera needs the service until it is closed.
            engine.state.map { it.copy(measuredFps = 0.0, bitrate = 0, angle = null) }.distinctUntilChanged()
                .takeWhile { engine.isOn || it.cameraActive }
                .collect(::show)
            isDone = true
            stopSelf()
        }
    }

    /** The microphone is only added while the user has switched it on. Without it, the camera goes on. */
    private fun show(state: EngineState) {
        val microphone = if (state.microphone == MicrophoneState.OFF) 0 else ServiceInfo.FOREGROUND_SERVICE_TYPE_MICROPHONE
        val wanted = ServiceInfo.FOREGROUND_SERVICE_TYPE_CAMERA or microphone
        if (wanted == types || !show(state, wanted)) notifications.notify(NOTIFICATION, describe(state))
    }

    /** Returns whether Android allows it. */
    private fun show(state: EngineState, types: Int): Boolean = try {
        ServiceCompat.startForeground(this, NOTIFICATION, describe(state), types)
        this.types = types
        true
    } catch (e: RuntimeException) {
        // The app was left at the same moment, or the user has just taken back the permission.
        Log.w(TAG, "The service cannot run: ${e.message}")
        false
    }

    private fun describe(state: EngineState): Notification {
        val pc = state.pc?.name
        val problem = state.problem
        val isListening = state.microphone == MicrophoneState.ON
        val (title, text) = when {
            problem != null && pc != null && isListening ->
                getString(R.string.webcam_no_picture_but_sound) to getString(textOf(problem))
            problem != null && pc != null -> getString(R.string.webcam_no_picture) to getString(textOf(problem))
            state.streaming && pc != null && isListening ->
                getString(R.string.webcam_live_with_sound) to getString(R.string.webcam_live_with_sound_text, pc)
            state.streaming && pc != null -> getString(R.string.webcam_live) to getString(R.string.webcam_live_text, pc)
            pc != null && isListening -> getString(R.string.webcam_sound) to getString(R.string.webcam_sound_text, pc)
            state.cameraActive -> getString(R.string.webcam_live) to getString(R.string.webcam_preview_text)
            pc != null -> getString(R.string.webcam_connected, pc) to getString(R.string.webcam_connected_text)
            else -> getString(R.string.webcam_waiting) to getString(R.string.webcam_waiting_text)
        }
        val open = packageManager.getLaunchIntentForPackage(packageName)
        val switchOff = Intent(this, WebcamService::class.java).setAction(SWITCH_OFF)
        return NotificationCompat.Builder(this, CHANNEL)
            .setSmallIcon(R.drawable.ic_notification)
            .setContentTitle(title)
            .setContentText(text)
            .setContentIntent(open?.let { PendingIntent.getActivity(this, 0, it, PendingIntent.FLAG_IMMUTABLE) })
            .addAction(0, getString(R.string.webcam_switch_off), PendingIntent.getService(this, 0, switchOff, PendingIntent.FLAG_IMMUTABLE))
            .setCategory(NotificationCompat.CATEGORY_SERVICE)
            .setForegroundServiceBehavior(NotificationCompat.FOREGROUND_SERVICE_IMMEDIATE)
            .setOngoing(true)
            .setSilent(true)
            .build()
    }

    private fun textOf(problem: StreamProblem) = when (problem) {
        StreamProblem.CAMERA_IN_USE -> R.string.webcam_camera_in_use
        StreamProblem.CAMERA_DISABLED -> R.string.webcam_camera_disabled
        StreamProblem.CAMERA_PERMISSION -> R.string.webcam_camera_permission
        StreamProblem.TOO_HOT -> R.string.webcam_too_hot
        StreamProblem.CAMERA_FAILED, StreamProblem.ENCODER_FAILED -> R.string.webcam_failed
    }

    /** Whoever swipes the app away expects that camera and microphone are off. */
    override fun onTaskRemoved(rootIntent: Intent?) = engine.switchOff()

    override fun onDestroy() {
        scope.cancel()
        if (!isDone) engine.switchOff()
    }

    private companion object {
        const val SWITCH_OFF = "io.github.ichpity.phonewebcam.SWITCH_OFF"
        const val CHANNEL = "webcam"
        const val NOTIFICATION = 1
    }
}
