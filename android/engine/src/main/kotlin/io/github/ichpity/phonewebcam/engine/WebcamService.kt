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
import io.github.ichpity.phonewebcam.protocol.StreamProblem
import kotlinx.coroutines.MainScope
import kotlinx.coroutines.cancel
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.takeWhile
import kotlinx.coroutines.launch

/** Lets the camera work while the app is not on the screen, and shows in a notification what is going on. */
internal class WebcamService : Service() {
    private val engine by lazy { WebcamEngine.get(this) as Engine }
    private val notifications by lazy { getSystemService(NotificationManager::class.java) }
    private val scope = MainScope()
    private var isInForeground = false

    /** Switched off properly. The user can already have switched on again, which starts a new service. */
    private var isDone = false

    override fun onBind(intent: Intent): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (intent?.action == SWITCH_OFF) engine.switchOff()
        if (!isInForeground) enterForeground()
        return START_NOT_STICKY
    }

    private fun enterForeground() {
        isInForeground = true
        val channel = NotificationChannel(CHANNEL, getString(R.string.webcam_channel), NotificationManager.IMPORTANCE_LOW)
        channel.setShowBadge(false)
        notifications.createNotificationChannel(channel)
        try {
            ServiceCompat.startForeground(this, NOTIFICATION, describe(engine.state.value), ServiceInfo.FOREGROUND_SERVICE_TYPE_CAMERA)
        } catch (e: RuntimeException) {
            // The app was left at the same moment, or the user has just taken back the permission.
            Log.w(TAG, "The service cannot run: ${e.message}")
            return stopSelf()
        }
        scope.launch {
            // The camera needs the service until it is closed.
            engine.state.map { it.copy(measuredFps = 0.0, bitrate = 0, angle = null) }.distinctUntilChanged()
                .takeWhile { engine.isOn || it.cameraActive }
                .collect { notifications.notify(NOTIFICATION, describe(it)) }
            isDone = true
            stopSelf()
        }
    }

    private fun describe(state: EngineState): Notification {
        val pc = state.pc?.name
        val problem = state.problem
        val (title, text) = when {
            problem != null && state.pc != null -> getString(R.string.webcam_no_picture) to getString(textOf(problem))
            state.streaming && pc != null -> getString(R.string.webcam_live) to getString(R.string.webcam_live_text, pc)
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

    /** Whoever swipes the app away expects that the camera is off. */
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
