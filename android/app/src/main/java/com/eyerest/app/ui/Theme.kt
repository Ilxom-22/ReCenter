package com.eyerest.app.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.LocalTextStyle
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.luminance
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.unit.sp
import com.eyerest.app.engine.ColorTheme
import kotlin.math.abs
import kotlin.math.max
import kotlin.math.min

/** The desktop's palette (src/Shared/Palette.xaml). */
data class Palette(
    val page: List<Color> = listOf(Color(0xFF1B1B45), Color(0xFF0C1026), Color(0xFF07111A)),
    val glowA: Color = Color(0xFF2D2A63),
    val glowB: Color = Color(0xFF092832),
    val hero: List<Color> = listOf(Color(0xFF3D3A6F), Color(0xFF34335D), Color(0xFF1D2939)),
    val card: List<Color> = listOf(Color(0xFF2A2A4C), Color(0xFF1C2739), Color(0xFF1A2D39)),
    val iconTile: Color = Color(0xFF343160),
    val text: Color = Color(0xFFF4F5FF),
    val muted: Color = Color(0xFFB7BEDF),
    val accentText: Color = Color(0xFFC0ADFF),
    val accentFill: Color = Color(0xFF8252F0),
    val accent: Color = Color(0xFFA589FF),
    val secondary: Color = Color(0xFF4A4971),
    val surface: Color = Color(0xFF1C2036),
    val edge: Color = Color(0xFF8389AE),
    val navBar: Color = Color(0xFF040E17),
    val navActive: Color = Color(0xFF3C434D),
    val bar: Color = Color(0xFF7956D2),
    val track: Color = Color(0xFF181B2C),
) {
    // These carry a meaning or are neutral, and stay as they are in every theme.
    val line get() = Color(0x21FFFFFF)
    val tile get() = Color(0x14000000)
    val good get() = Color(0xFF7FE0C3)
    val alarm get() = Color(0xFFFF6B6B)
    val errorBg get() = Color(0xFF4A2030)
    val warn get() = Color(0xFFE9B765)
    val warnBg get() = Color(0xFF2C2830)
    val onAccent get() = Color.White

    /** Turns the hues; every colour keeps its relative luminance, so all themes have the same contrast. */
    private fun shifted(turn: Float, saturation: Float): Palette {
        fun s(c: Color) = shift(c, turn, saturation)
        fun s(l: List<Color>) = l.map(::s)
        return Palette(s(page), s(glowA), s(glowB), s(hero), s(card), s(iconTile), s(text), s(muted), s(accentText), s(accentFill), s(accent),
            s(secondary), s(surface), s(edge), s(navBar), s(navActive), s(bar), s(track))
    }

    companion object {
        private val themes = HashMap<ColorTheme, Palette>()

        fun of(theme: ColorTheme) = themes.getOrPut(theme) {
            when (theme) {
                ColorTheme.VIOLET -> Palette()
                ColorTheme.OCEAN -> Palette().shifted(-45f, 1f)
                ColorTheme.FOREST -> Palette().shifted(-105f, 0.7f)
                ColorTheme.ROSE -> Palette().shifted(75f, 0.9f)
                ColorTheme.AMBER -> Palette().shifted(130f, 0.85f)
                ColorTheme.GRAPHITE -> Palette().shifted(0f, 0.12f)
            }
        }

        internal fun shift(c: Color, turn: Float, saturation: Float): Color {
            val (hi, lo) = max(c.red, max(c.green, c.blue)) to min(c.red, min(c.green, c.blue))
            if (hi == lo) return c
            val range = hi - lo
            val hue = 60 * (if (hi == c.red) (c.green - c.blue) / range else if (hi == c.green) 2 + (c.blue - c.red) / range else 4 + (c.red - c.green) / range)
            val strength = (range / (1 - abs(hi + lo - 1)) * saturation).coerceIn(0f, 1f)
            val wanted = c.luminance()
            var (low, high) = 0f to 1f
            repeat(20) {
                val middle = (low + high) / 2
                if (Color.hsl(((hue + turn) % 360 + 360) % 360, strength, middle).luminance() < wanted) low = middle else high = middle
            }
            return Color.hsl(((hue + turn) % 360 + 360) % 360, strength, high)
        }
    }
}

val LocalPalette = staticCompositionLocalOf { Palette() }

@Composable
fun EyeRestTheme(theme: ColorTheme, content: @Composable () -> Unit) {
    val p = Palette.of(theme)
    val scheme = darkColorScheme(primary = p.accentFill, onPrimary = p.onAccent, secondary = p.secondary, background = p.page[1], onBackground = p.text,
        surface = p.surface, onSurface = p.text, onSurfaceVariant = p.muted, outline = p.edge, error = p.alarm)
    MaterialTheme(scheme) {
        CompositionLocalProvider(LocalPalette provides p, LocalContentColor provides p.text, LocalTextStyle provides TextStyle(fontSize = 15.sp, color = p.text)) {
            Box(Modifier.background(Brush.linearGradient(p.page))
                .background(Brush.radialGradient(listOf(p.glowA, p.glowA.copy(alpha = 0f)), center = Offset.Zero, radius = 1400f))
                .background(Brush.radialGradient(listOf(p.glowB, p.glowB.copy(alpha = 0f)), center = Offset.Infinite, radius = 1400f))) { content() }
        }
    }
}
