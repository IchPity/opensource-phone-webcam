package io.github.ichpity.phonewebcam.ui

import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Typography
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.Immutable
import androidx.compose.runtime.ReadOnlyComposable
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.compositeOver
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.Hyphens
import androidx.compose.ui.unit.sp

/** The colors of the project, see assets/README.md. The Windows app uses the same ones. */
@Composable
fun PhoneWebcamTheme(dark: Boolean = isSystemInDarkTheme(), content: @Composable () -> Unit) {
    CompositionLocalProvider(LocalStateColors provides if (dark) DarkStateColors else LightStateColors) {
        MaterialTheme(
            colorScheme = if (dark) DarkColors else LightColors,
            typography = if (veryLargeFont()) LargeTypography else UsualTypography,
            content = content,
        )
    }
}

/** Background and text of a [StatusBand] or a notice. */
@Immutable
class ColorPair(val background: Color, val content: Color) {
    /** Background of a quiet button on it. Darker, because the words on a lighter one would be harder to read. */
    val button = Color.Black.copy(alpha = 0.16f).compositeOver(background)
}

/** Deep colors in both themes: visible from across the room, but without glare. */
@Immutable
class StateColors(
    val ready: ColorPair,
    val live: ColorPair,
    val warning: ColorPair,
    val error: ColorPair,
    /** For hints that do not need the whole band. */
    val notice: ColorPair,
)

val MaterialTheme.stateColors: StateColors
    @Composable @ReadOnlyComposable get() = LocalStateColors.current

private val LightColors = lightColorScheme(
    primary = Color(0xFF0B6570),
    onPrimary = Color.White,
    primaryContainer = Color(0xFFC9ECF0),
    onPrimaryContainer = Color(0xFF04343A),
    inversePrimary = Color(0xFF6FD0DC),
    secondary = Color(0xFF0B6570),
    onSecondary = Color.White,
    secondaryContainer = Color(0xFFC9ECF0),
    onSecondaryContainer = Color(0xFF04343A),
    background = Color(0xFFF4F8F8),
    onBackground = Color(0xFF0F1D1F),
    surface = Color.White,
    onSurface = Color(0xFF0F1D1F),
    surfaceVariant = Color(0xFFE6EEEF),
    onSurfaceVariant = Color(0xFF4A5C5F),
    surfaceContainerLowest = Color.White,
    surfaceContainerLow = Color.White,
    surfaceContainer = Color.White,
    surfaceContainerHigh = Color.White,
    surfaceContainerHighest = Color(0xFFE6EEEF),
    inverseSurface = Color(0xFF0F1D1F),
    inverseOnSurface = Color(0xFFF4F8F8),
    error = Color(0xFFB3261E),
    onError = Color.White,
    errorContainer = Color(0xFFFADAD7),
    onErrorContainer = Color(0xFF5A100C),
    outline = Color(0xFF7A8C8F),
    outlineVariant = Color(0xFFCBD7D9),
)

private val DarkColors = darkColorScheme(
    primary = Color(0xFF6FD0DC),
    onPrimary = Color(0xFF00363D),
    primaryContainer = Color(0xFF0E4C55),
    onPrimaryContainer = Color(0xFFC9ECF0),
    inversePrimary = Color(0xFF0B6570),
    secondary = Color(0xFF6FD0DC),
    onSecondary = Color(0xFF00363D),
    secondaryContainer = Color(0xFF0E4C55),
    onSecondaryContainer = Color(0xFFC9ECF0),
    background = Color(0xFF0D1415),
    onBackground = Color(0xFFE3ECED),
    surface = Color(0xFF162022),
    onSurface = Color(0xFFE3ECED),
    surfaceVariant = Color(0xFF223032),
    onSurfaceVariant = Color(0xFFA6B8BB),
    surfaceContainerLowest = Color(0xFF162022),
    surfaceContainerLow = Color(0xFF162022),
    surfaceContainer = Color(0xFF162022),
    surfaceContainerHigh = Color(0xFF162022),
    surfaceContainerHighest = Color(0xFF223032),
    inverseSurface = Color(0xFFE3ECED),
    inverseOnSurface = Color(0xFF0D1415),
    error = Color(0xFFFFB0A8),
    onError = Color(0xFF5F130E),
    errorContainer = Color(0xFF7A1F19),
    onErrorContainer = Color(0xFFFADAD7),
    outline = Color(0xFF7F9296),
    outlineVariant = Color(0xFF33444A),
)

private val LightStateColors = StateColors(
    ready = ColorPair(Color(0xFF0B6570), Color.White),
    live = ColorPair(Color(0xFF1A7A3A), Color.White),
    warning = ColorPair(Color(0xFF8A5300), Color.White),
    error = ColorPair(Color(0xFFB3261E), Color.White),
    notice = ColorPair(Color(0xFFFFE7C2), Color(0xFF432800)),
)

private val DarkStateColors = StateColors(
    ready = ColorPair(Color(0xFF0E4C55), Color(0xFFC9ECF0)),
    live = ColorPair(Color(0xFF124D26), Color(0xFFCDEFD6)),
    warning = ColorPair(Color(0xFF5C3A05), Color(0xFFFFE7C2)),
    error = ColorPair(Color(0xFF7A1F19), Color(0xFFFADAD7)),
    notice = ColorPair(Color(0xFF5C3A05), Color(0xFFFFE7C2)),
)

private val LocalStateColors = staticCompositionLocalOf { LightStateColors }

/**
 * The font of the system, which people may have chosen themselves, with a few clear steps.
 *
 * @param hyphens whether long words may be divided
 */
private fun typography(hyphens: Hyphens): Typography {
    val body = TextStyle(hyphens = hyphens)
    val title = body.copy(fontWeight = FontWeight.SemiBold)
    return Typography(
        displayLarge = TextStyle(
            fontSize = 64.sp,
            lineHeight = 72.sp,
            fontWeight = FontWeight.Medium,
            fontFeatureSettings = "tnum",
        ),
        headlineMedium = title.copy(fontSize = 28.sp, lineHeight = 34.sp),
        titleLarge = title.copy(fontSize = 22.sp, lineHeight = 28.sp),
        titleMedium = title.copy(fontSize = 17.sp, lineHeight = 23.sp),
        bodyLarge = body.copy(fontSize = 16.sp, lineHeight = 23.sp),
        bodyMedium = body.copy(fontSize = 15.sp, lineHeight = 21.sp),
        labelLarge = title.copy(fontSize = 15.sp, lineHeight = 20.sp),
        labelMedium = body.copy(fontSize = 14.sp, lineHeight = 19.sp, fontWeight = FontWeight.Medium),
    )
}

private val UsualTypography = typography(Hyphens.None)
private val LargeTypography = typography(Hyphens.Auto)
