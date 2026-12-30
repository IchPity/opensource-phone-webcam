package io.github.ichpity.phonewebcam.engine.device

import android.content.Context
import android.hardware.Sensor
import android.hardware.SensorEvent
import android.hardware.SensorEventListener
import android.hardware.SensorManager
import android.os.Handler
import android.os.SystemClock
import io.github.ichpity.phonewebcam.protocol.PhoneOrientation

/** Tells [phone] how it is held, no matter whether the screen may turn. */
internal class GravitySensor(context: Context, private val phone: PhoneOrientation, private val handler: Handler) : SensorEventListener {
    private val manager = context.getSystemService(SensorManager::class.java)
    private val sensor = manager.getDefaultSensor(Sensor.TYPE_GRAVITY) ?: manager.getDefaultSensor(Sensor.TYPE_ACCELEROMETER)

    val isAvailable: Boolean get() = sensor != null

    /** Only costs power while it is on. */
    var isOn = false
        set(value) {
            if (value == field) return
            field = value
            if (value) manager.registerListener(this, sensor, SensorManager.SENSOR_DELAY_GAME, handler) else manager.unregisterListener(this)
        }

    override fun onSensorChanged(event: SensorEvent) {
        val (x, y, z) = event.values
        phone.onGravity(x.toDouble(), y.toDouble(), z.toDouble(), SystemClock.elapsedRealtime())
    }

    override fun onAccuracyChanged(sensor: Sensor, accuracy: Int) = Unit
}
