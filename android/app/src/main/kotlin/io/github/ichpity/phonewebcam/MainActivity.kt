package io.github.ichpity.phonewebcam

import android.graphics.Color
import android.os.Build
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.SystemBarStyle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import io.github.ichpity.phonewebcam.engine.WebcamEngine
import io.github.ichpity.phonewebcam.ui.Memory
import io.github.ichpity.phonewebcam.ui.PhoneWebcamApp
import io.github.ichpity.phonewebcam.ui.PhoneWebcamTheme

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        showApp(WebcamEngine.get(this), Memory(this))
    }
}

fun ComponentActivity.showApp(engine: WebcamEngine, memory: Memory) {
    enableEdgeToEdge(
        // The band behind the status bar is dark in both themes, so its icons are always light.
        statusBarStyle = SystemBarStyle.dark(Color.TRANSPARENT),
        navigationBarStyle = SystemBarStyle.auto(Color.TRANSPARENT, Color.TRANSPARENT),
    )
    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) window.isNavigationBarContrastEnforced = false
    setContent {
        PhoneWebcamTheme { PhoneWebcamApp(engine, memory) }
    }
}
