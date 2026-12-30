package io.github.ichpity.phonewebcam.ui

import androidx.compose.foundation.Image
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.size
import androidx.compose.material3.FilledTonalButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalResources
import androidx.compose.ui.platform.LocalUriHandler
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import io.github.ichpity.phonewebcam.BuildConfig
import io.github.ichpity.phonewebcam.R

private const val SOURCE = "https://github.com/IchPity/opensource-phone-webcam"

@Composable
fun AboutScreen(onBack: () -> Unit) {
    val links = LocalUriHandler.current
    val resources = LocalResources.current
    val licence = remember { resources.openRawResource(R.raw.apache_license).bufferedReader().use { it.readText() } }
    SubScreen(stringResource(R.string.about), onBack) {
        Row(horizontalArrangement = Arrangement.spacedBy(16.dp), verticalAlignment = Alignment.CenterVertically) {
            Image(painterResource(R.drawable.ic_logo), null, Modifier.size(56.dp))
            Text(
                stringResource(R.string.about_version, BuildConfig.VERSION_NAME),
                style = MaterialTheme.typography.titleMedium,
            )
        }
        Text(stringResource(R.string.about_text))
        FilledTonalButton({ links.openUri(SOURCE) }) {
            ButtonLabel(R.drawable.ic_open, stringResource(R.string.about_source))
        }
        Section(stringResource(R.string.about_licences)) {
            Text(stringResource(R.string.about_libraries))
            Text(licence, style = MaterialTheme.typography.bodyMedium)
        }
    }
}
