package io.github.ichpity.phonewebcam.engine.device

import android.content.Context
import android.net.wifi.WifiManager
import android.os.Build
import android.os.PowerManager

/** Keeps the phone and its Wi-Fi awake while a PC is connected. */
internal class StayAwake(context: Context) {
    private val phone = context.getSystemService(PowerManager::class.java)
        .newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "phone-webcam:session").apply { setReferenceCounted(false) }

    private val wifi = context.getSystemService(WifiManager::class.java)?.run {
        @Suppress("DEPRECATION")
        val mode = if (Build.VERSION.SDK_INT >= 34) WifiManager.WIFI_MODE_FULL_LOW_LATENCY else WifiManager.WIFI_MODE_FULL_HIGH_PERF
        createWifiLock(mode, "phone-webcam:session").apply { setReferenceCounted(false) }
    }

    /** Has to be called again and again, so that nothing stays awake by mistake. */
    fun stayAwake(withWifi: Boolean) {
        phone.acquire(LONGEST_MS)
        if (withWifi) wifi?.acquire() else wifi?.release()
    }

    fun mayRest() {
        phone.release()
        wifi?.release()
    }

    private companion object {
        const val LONGEST_MS = 60_000L
    }
}
