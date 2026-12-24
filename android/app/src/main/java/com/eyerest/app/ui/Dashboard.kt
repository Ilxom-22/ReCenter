package com.eyerest.app.ui

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.PathEffect
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.eyerest.app.Controller
import com.eyerest.app.Texts
import com.eyerest.app.engine.*
import kotlin.math.ceil

@Composable
fun Dashboard(c: Controller, wide: Boolean) {
    val s = c.snapshot
    // A break recorded, history deleted, or a new day: work the numbers out again.
    val minute = c.now().toEpochSecond() / 60
    val today = remember(c.statsVersion, minute, c.settings) { c.today() }
    if (wide) {
        Row(Modifier.height(IntrinsicSize.Max), horizontalArrangement = Arrangement.spacedBy(16.dp)) {
            Hero(c, s, Modifier.weight(1.4f).fillMaxHeight())
            Today(today, Modifier.weight(1f).fillMaxHeight())
        }
    } else {
        Hero(c, s)
        Today(today)
    }
    Card {
        Label("Breaks")
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            for (t in s.types) Figure(Texts.name(t.type), when {
                !t.enabled -> "Off"
                t.pause != null -> "Paused"
                t.remaining == null -> "--:--"
                t.remaining > 0 -> TimeText.countdown(t.remaining)
                else -> "Due"
            }, Modifier.weight(1f))
        }
    }
    if (today.attention.isNotEmpty()) {
        val p = LocalPalette.current
        Card(colors = listOf(p.warnBg, p.warnBg), edge = p.warn.copy(alpha = 0.33f)) {
            Label("Needs attention", p.warn)
            for (line in today.attention) Text(line, Modifier.padding(vertical = 2.dp))
        }
    }
    Statistics(c, today)
}

@Composable
private fun Hero(c: Controller, s: Snapshot, modifier: Modifier = Modifier) {
    val p = LocalPalette.current
    val enabled = s.types.filter { it.enabled }
    val allPaused = enabled.isNotEmpty() && enabled.all { it.pause != null }
    val next = s.next
    val snoozed = s.snoozed
    var about: BreakType? = null
    var note = ""
    val (label, time) = when {
        s.current != null -> { about = s.current.type; "${Texts.name(s.current.type)} break in progress" to TimeText.countdown(s.current.remaining) }
        s.held && next?.inMs == 0L -> { about = next.type; "${Texts.name(next.type)} break is waiting" to "Due" }
        snoozed != null -> { about = snoozed.type; "${Texts.name(snoozed.type)} break snoozed, back in" to TimeText.countdown(snoozed.inMs) }
        next != null && s.typing -> { about = next.type; "${Texts.name(next.type)} break starts when you stop typing" to "Due" }
        next != null -> { about = next.type; "${Texts.name(next.type)} break in" to TimeText.countdown(next.inMs) }
        enabled.isEmpty() -> { note = "Every break type is turned off. Turn one on in Settings."; "No breaks scheduled" to "Off" }
        else -> { note = "Counting continues where it stopped when you resume."; "Breaks are paused" to "Paused" }
    }
    if (about != null) note = if (s.held && s.current == null) Texts.hold(c.busy) else Texts.guidance(about)

    var choosing by rememberSaveable { mutableStateOf(false) }
    Card(modifier, p.hero) {
        Label("Next break")
        Text(label, fontSize = 17.sp, fontWeight = FontWeight.SemiBold)
        Text(time, fontSize = if (time.length > 5) 68.sp else 84.sp, fontWeight = FontWeight.Bold, maxLines = 1, style = TextStyle(fontFeatureSettings = "tnum"))
        Text(note, color = p.muted)
        Spacer(Modifier.height(16.dp))
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            for (type in BreakType.entries) Action("${Texts.name(type)} break", primary = type == about, enabled = s.current == null) { c.startBreak(type) }
            if (!allPaused) Action("Pause...") { choosing = !choosing }
        }
        if (choosing && !allPaused) PauseChoices { type, kind -> choosing = false; c.pause(type, kind) }

        val together = allPaused && enabled.map { it.pause!!.until }.distinct().size == 1
        if (together) Paused("Paused ${Texts.paused(enabled[0].pause!!)}", "Resume all breaks") { c.resume(null) }
        else for (t in enabled) if (t.pause != null) Paused("${Texts.name(t.type)} breaks paused ${Texts.paused(t.pause)}", "Resume ${Texts.name(t.type).lowercase()} breaks") { c.resume(t.type) }
    }
}

@Composable
private fun Paused(text: String, spoken: String, resume: () -> Unit) = Row(Modifier.padding(top = 12.dp), verticalAlignment = Alignment.CenterVertically) {
    Text(text, Modifier.weight(1f))
    Action("Resume", Modifier.semantics { contentDescription = spoken }, onClick = resume)
}

@Composable
private fun PauseChoices(choose: (BreakType?, PauseKind) -> Unit) {
    var scope by rememberSaveable { mutableStateOf<BreakType?>(null) }
    Tile(Modifier.padding(top = 12.dp).fillMaxWidth()) {
        Text("Pause", color = LocalPalette.current.muted, modifier = Modifier.padding(bottom = 6.dp))
        Chips(listOf(null) + BreakType.entries, scope, { if (it == null) "All breaks" else Texts.name(it) }) { scope = it }
        Text("For", color = LocalPalette.current.muted, modifier = Modifier.padding(vertical = 6.dp))
        Chips(PauseKind.entries, null, Texts::pauseKind) { choose(scope, it) }
        Spacer(Modifier.height(4.dp))
    }
}

@Composable
private fun Today(s: TodayStats, modifier: Modifier = Modifier) = Card(modifier) {
    Label("Today")
    fun counts(c: TypeCounts) = if (c.offered == 0) "None yet" else "${c.taken} of ${c.offered}"
    Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
        Pair("Screen time" to TimeText.duration(s.screenTime), "Breaks taken" to counts(s.all))
        Pair("Longest unbroken" to TimeText.duration(s.longestStretch), "Since standing" to (s.sinceStoodUp?.let(TimeText::duration) ?: "No record"))
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            for ((type, c) in BreakType.entries.zip(listOf(s.eye, s.move, s.long))) Figure("${Texts.name(type)} breaks", counts(c), Modifier.weight(1f))
        }
        Pair("Skipped" to "${s.all.skipped}", "Snoozed" to "${s.snoozed}")
    }
}

@Composable
private fun Pair(a: Pair<String, String>, b: Pair<String, String>) = Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
    Figure(a.first, a.second, Modifier.weight(1f))
    Figure(b.first, b.second, Modifier.weight(1f))
}

@Composable
private fun Statistics(c: Controller, today: TodayStats) {
    val p = LocalPalette.current
    var range by rememberSaveable { mutableStateOf(StatsRange.WEEK) }
    val s = remember(range, today) { c.range(range) }
    Card {
        Label("Statistics")
        Chips(StatsRange.entries, range, Texts::range) { range = it }
        Spacer(Modifier.height(14.dp))
        if (s.all.low) {
            Text("Below the goal: you took ${s.all.percent}% of your breaks, and the goal is at least ${Adherence.GOAL}%." +
                if (today.lowPercent == null) "" else " Until your last 7 days are back above it, Skip has to be held down.",
                color = p.alarm, fontWeight = FontWeight.SemiBold, modifier = Modifier.fillMaxWidth().background(p.errorBg, RoundedCornerShape(12.dp))
                    .border(1.dp, p.alarm, RoundedCornerShape(12.dp)).padding(14.dp, 10.dp))
            Spacer(Modifier.height(12.dp))
        }
        val shares = listOf("All breaks" to s.all, "Eye" to s.eye, "Move" to s.move, "Long" to s.long)
        for (row in shares.chunked(2)) {
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                for ((name, n) in row) Figure(name, n.percent?.let { "$it%" } ?: "–", Modifier.weight(1f),
                    if (n.offered == 0) "None yet" else "${n.taken} of ${n.offered} taken", if (n.low) p.alarm else p.text)
            }
            Spacer(Modifier.height(8.dp))
        }
        Spacer(Modifier.height(6.dp))
        Chart(s.bars)
        Text("Share of offered breaks taken. The dashed line marks the goal of ${Adherence.GOAL}%.", color = p.muted, fontSize = 12.sp, modifier = Modifier.padding(top = 10.dp))
        val streak = if (today.streakDays == 1) "1 day" else "${today.streakDays} days"
        Text(if (s.all.offered == 0 && s.averageDailyScreenTime == 0L) "No history for this period yet."
            else "Average screen time ${TimeText.duration(s.averageDailyScreenTime)} a day  ·  Streak of days at 70% or more: $streak",
            fontWeight = FontWeight.SemiBold, modifier = Modifier.padding(top = 8.dp))
    }
}

@Composable
private fun Chart(bars: List<RangeBar>) {
    val p = LocalPalette.current
    val slim = bars.size > 14
    val every = if (slim) ceil(bars.size / 5.0).toInt() else if (bars.size > 7) 2 else 1
    Row(horizontalArrangement = Arrangement.spacedBy(if (slim) 2.dp else 6.dp)) {
        bars.forEachIndexed { i, bar ->
            val spoken = "${Texts.dates(bar.from, bar.to)}: " + (bar.percent?.let { "$it% taken, ${bar.taken} of ${bar.offered}" } ?: "no data")
            Column(Modifier.weight(1f).semantics(mergeDescendants = true) { contentDescription = spoken }) {
                Canvas(Modifier.fillMaxWidth().height(104.dp)) {
                    val round = CornerRadius(if (slim) 3.dp.toPx() else 10.dp.toPx())
                    val dash = PathEffect.dashPathEffect(floatArrayOf(4.dp.toPx(), 4.dp.toPx()))
                    val percent = bar.percent
                    if (percent == null) drawRoundRect(p.line, cornerRadius = round, style = Stroke(1.dp.toPx(), pathEffect = dash))
                    else {
                        drawRoundRect(p.track, cornerRadius = round)
                        val inset = if (slim) 0f else 5.dp.toPx()
                        val height = maxOf(4.dp.toPx(), (size.height - 2 * inset) * percent / 100)
                        drawRoundRect(if (bar.low) p.alarm else p.bar, Offset(inset, size.height - inset - height), Size(size.width - 2 * inset, height), round)
                    }
                    val y = size.height * (100 - Adherence.GOAL) / 100
                    drawLine(p.edge.copy(alpha = 0.6f), Offset(0f, y), Offset(size.width, y), 1.dp.toPx(), pathEffect = dash)
                }
                // A label may run on over the next bars, which then have none.
                Text(if (i % every == 0) Texts.barLabel(bar, bars) else "", color = p.muted, fontSize = 11.sp, maxLines = 1, softWrap = false,
                    overflow = androidx.compose.ui.text.style.TextOverflow.Visible, modifier = Modifier.padding(top = 4.dp).wrapContentWidth(Alignment.Start, unbounded = true))
                if (bars.size <= 7) Text(bar.percent?.let { "$it%" } ?: "–", fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
            }
        }
    }
}
