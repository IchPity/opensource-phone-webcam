package io.github.ichpity.phonewebcam

import android.content.Context
import io.github.ichpity.phonewebcam.engine.WebcamEngine
import io.github.ichpity.phonewebcam.fake.FakeWebcamEngine

private val fake = FakeWebcamEngine()

@Suppress("UNUSED_PARAMETER")
fun webcamEngine(context: Context): WebcamEngine = fake
