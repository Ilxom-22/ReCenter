package com.eyerest.app.ui

import android.os.SystemClock
import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.LinearEasing
import androidx.compose.animation.core.tween
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.onClick
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.eyerest.app.Texts
import com.eyerest.app.engine.ActiveBreak
import com.eyerest.app.engine.TimeText
import kotlinx.coroutines.launch

private const val HOLD_MS = 2500
private const val GRACE_MS = 1000

/** The break screen. For the first second it takes no touches, so a tap meant for the app below cannot skip. */
@Composable
fun CoverScreen(current: ActiveBreak, lowPercent: Int?, skip: () -> Unit, snooze: () -> Unit) {
    val p = LocalPalette.current
    val shownAt = remember { SystemClock.elapsedRealtime() }
    fun guarded(action: () -> Unit) = { if (SystemClock.elapsedRealtime() - shownAt >= GRACE_MS) action() }
    Column(
        Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(horizontal = 24.dp, vertical = 28.dp),
        verticalArrangement = Arrangement.Center, horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        Text(Texts.name(current.type) + " break", fontSize = 28.sp, fontWeight = FontWeight.SemiBold, color = p.accentText)
        Text(Texts.coverGuidance(current.type), fontSize = 17.sp, color = p.muted, textAlign = TextAlign.Center, modifier = Modifier.padding(top = 10.dp))
        val time = TimeText.breakCountdown(current.remaining)
        Text(time, fontSize = if (time.length > 4) 92.sp else 120.sp, fontWeight = FontWeight.Bold, maxLines = 1,
            style = androidx.compose.ui.text.TextStyle(fontFeatureSettings = "tnum"),
            modifier = Modifier.padding(vertical = 12.dp).semantics { contentDescription = "Time remaining $time" })
        Box(Modifier.widthIn(max = 480.dp).fillMaxWidth().height(12.dp).clip(RoundedCornerShape(6.dp)).background(p.track)) {
            val part = if (current.length <= 0) 1f else (current.elapsed.toFloat() / current.length).coerceIn(0f, 1f)
            Box(Modifier.fillMaxWidth(part).fillMaxHeight().clip(RoundedCornerShape(6.dp)).background(p.accentFill))
        }
        if (lowPercent != null) {
            Text(Texts.lowWarning(lowPercent), color = p.alarm, fontWeight = FontWeight.SemiBold, fontSize = 16.sp, textAlign = TextAlign.Center,
                modifier = Modifier.padding(top = 28.dp).widthIn(max = 480.dp).background(p.errorBg, RoundedCornerShape(14.dp))
                    .border(1.dp, p.alarm, RoundedCornerShape(14.dp)).padding(18.dp, 12.dp))
        }
        Spacer(Modifier.height(28.dp))
        // Under each other on an upright phone, side by side when it is turned.
        FlowRow(horizontalArrangement = Arrangement.spacedBy(12.dp, Alignment.CenterHorizontally), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            CoverButton("Snooze 5 min", hold = false, guarded(snooze))
            CoverButton(Texts.skip(current.skipCountsAsPartial, lowPercent != null), hold = lowPercent != null, guarded(skip))
        }
    }
}

/** With hold it must be kept down for 2.5 s (T14). A screen reader cannot hold, so for it one press is enough. */
@Composable
private fun CoverButton(label: String, hold: Boolean, action: () -> Unit) {
    val p = LocalPalette.current
    val fill = remember { Animatable(0f) }
    val scope = rememberCoroutineScope()
    val run = rememberUpdatedState(action)
    Box(
        Modifier.widthIn(min = 260.dp).heightIn(min = 56.dp).clip(RoundedCornerShape(16.dp)).background(p.secondary)
            .drawBehind { drawRect(p.errorBg, size = Size(size.width * fill.value, size.height)) }
            .border(1.dp, Palette().line, RoundedCornerShape(16.dp))
            .semantics(mergeDescendants = true) { role = Role.Button; onClick { run.value(); true } }
            .pointerInput(hold) {
                detectTapGestures(onPress = {
                    if (!hold) {
                        if (tryAwaitRelease()) run.value()
                        return@detectTapGestures
                    }
                    val growing = scope.launch {
                        fill.animateTo(1f, tween(HOLD_MS, easing = LinearEasing))
                        run.value()
                    }
                    tryAwaitRelease()
                    growing.cancel()
                    scope.launch { fill.snapTo(0f) }
                })
            }.padding(22.dp, 14.dp),
        contentAlignment = Alignment.Center,
    ) { Text(label, fontWeight = FontWeight.SemiBold, fontSize = 17.sp) }
}
