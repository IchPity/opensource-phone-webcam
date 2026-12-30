package io.github.ichpity.phonewebcam.engine.device

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.os.BatteryManager
import android.os.Build
import android.os.Handler
import android.os.PowerManager

/** How much the phone has to be spared. */
internal enum class Heat(val maxFps: Int, val bitrateShare: Double) {
    NORMAL(Int.MAX_VALUE, 1.0),
    WARM(30, 1.0),
    HOT(15, 0.5),

    /** The camera has to pause. */
    TOO_HOT(15, 0.5),
}

/** Watches battery and temperature. Belongs to the thread of [handler], where [onChanged] is called as well. */
internal class DeviceMonitor(private val context: Context, private val handler: Handler, private val onChanged: () -> Unit) {
    /** In percent. */
    var battery = 100
        private set
    var isCharging = false
        private set
    var heat = Heat.NORMAL
        private set

    private val power = context.getSystemService(PowerManager::class.java)
    private var stopWatchingHeat = {}

    var isOn = false
        set(value) {
            if (value == field) return
            field = value
            if (value) start() else stop()
        }

    private fun start() {
        context.registerReceiver(batteryReceiver, IntentFilter(Intent.ACTION_BATTERY_CHANGED), null, handler)?.let(::readBattery)
        if (Build.VERSION.SDK_INT >= 29) {
            val listener = PowerManager.OnThermalStatusChangedListener { status -> readHeat(status) }
            power.addThermalStatusListener(handler::post, listener)
            stopWatchingHeat = { power.removeThermalStatusListener(listener) }
        }
    }

    private fun stop() {
        context.unregisterReceiver(batteryReceiver)
        stopWatchingHeat()
        heat = Heat.NORMAL
    }

    private val batteryReceiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) = readBattery(intent)
    }

    private fun readBattery(intent: Intent) {
        val level = intent.getIntExtra(BatteryManager.EXTRA_LEVEL, -1)
        val scale = intent.getIntExtra(BatteryManager.EXTRA_SCALE, -1)
        if (level >= 0 && scale > 0) battery = level * 100 / scale
        isCharging = intent.getIntExtra(BatteryManager.EXTRA_PLUGGED, 0) != 0
    }

    private fun readHeat(status: Int) {
        val new = heatOf(status, heat)
        if (new == heat || !isOn) return
        heat = new
        onChanged()
    }
}

/** After a pause the phone has to cool down properly before it goes on. */
internal fun heatOf(thermalStatus: Int, before: Heat): Heat = when {
    thermalStatus >= PowerManager.THERMAL_STATUS_CRITICAL -> Heat.TOO_HOT
    thermalStatus == PowerManager.THERMAL_STATUS_SEVERE -> if (before == Heat.TOO_HOT) Heat.TOO_HOT else Heat.HOT
    thermalStatus == PowerManager.THERMAL_STATUS_MODERATE -> Heat.WARM
    else -> Heat.NORMAL
}
