package io.github.ichpity.phonewebcam

import android.hardware.Sensor
import android.hardware.SensorEvent
import android.hardware.SensorEventListener
import android.hardware.SensorManager
import android.os.Bundle
import androidx.activity.ComponentActivity
import io.github.ichpity.phonewebcam.fake.DemoStates
import io.github.ichpity.phonewebcam.fake.FakeWebcamEngine
import io.github.ichpity.phonewebcam.protocol.PhoneOrientation
import io.github.ichpity.phonewebcam.ui.Memory

/**
 * Shows the app in any state without a PC, for example with
 * `adb shell am start -S -n io.github.ichpity.phonewebcam/.DemoActivity --es state live`. The names of the states are in
 * [DemoStates], `welcome` is the first start. Only the position of the phone is real.
 */
class DemoActivity : ComponentActivity(), SensorEventListener {
    private lateinit var engine: FakeWebcamEngine
    private val orientation = PhoneOrientation()

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val name = intent.getStringExtra("state") ?: "off"
        engine = FakeWebcamEngine(DemoStates.all[name] ?: DemoStates.off)
        val memory = Memory(this, "demo")
        memory.welcomed = name != "welcome"
        showApp(engine, memory)
    }

    override fun onStart() {
        super.onStart()
        val sensors = getSystemService(SensorManager::class.java)
        val accelerometer = sensors.getDefaultSensor(Sensor.TYPE_ACCELEROMETER)
        sensors.registerListener(this, accelerometer, SensorManager.SENSOR_DELAY_UI)
    }

    override fun onStop() {
        getSystemService(SensorManager::class.java).unregisterListener(this)
        super.onStop()
    }

    override fun onSensorChanged(event: SensorEvent) {
        val (x, y, z) = event.values.map(Float::toDouble)
        orientation.onGravity(x, y, z, event.timestamp / 1_000_000)
        val (position, angle) = orientation.reading
        engine.play { copy(position = position, angle = angle) }
    }

    override fun onAccuracyChanged(sensor: Sensor, accuracy: Int) = Unit
}
