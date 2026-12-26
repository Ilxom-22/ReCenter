package com.eyerest.app.ui

import android.content.Intent
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import com.eyerest.app.AppWatch
import com.eyerest.app.Texts
import com.eyerest.app.Startup
import com.eyerest.app.engine.*
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

/** A number of seconds being edited as text: plain seconds, or minutes that may be written h:mm. */
class NumberDraft(private val stored: Int, private val inSeconds: Boolean) {
    var text by mutableStateOf(show(stored))

    private fun show(seconds: Int) = if (inSeconds) "$seconds" else if (seconds < 3600) "${seconds / 60}" else TimeText.hoursMinutes(seconds * SECOND)

    fun set(seconds: Int) {
        text = show(seconds)
    }

    /** null when it is not a number. Untouched text keeps odd stored values as they are. */
    val seconds: Int? get() {
        val t = text.trim()
        if (t == show(stored)) return stored
        val parts = Regex("(\\d{1,3}):([0-5]\\d)").matchEntire(t)
        return when {
            Regex("\\d{1,5}").matches(t) -> t.toInt() * if (inSeconds) 1 else 60
            parts != null && !inSeconds -> (parts.groupValues[1].toInt() * 60 + parts.groupValues[2].toInt()) * 60
            else -> null
        }
    }

    val unit get() = if (inSeconds) "s" else if (':' in text) "h" else "min"
    fun problem(name: String) = if (inSeconds) "$name: enter a number of seconds."
        else "$name: enter minutes (such as 150) or hours and minutes (such as 2:30, with minutes 00 to 59)."
}

/** What is on the settings page, saved or not. */
class SettingsDraft(val saved: Settings) {
    class Type(val type: BreakType, s: TypeSettings) {
        var enabled by mutableStateOf(s.enabled)
        val interval = NumberDraft(s.intervalSeconds, false)
        val length = NumberDraft(s.lengthSeconds, type == BreakType.EYE)
    }

    val types = BreakType.entries.map { Type(it, saved.of(it)) }
    /** Everything except the three types. */
    var other by mutableStateOf(saved)

    /** null when some text is not a number; errors then says which. */
    fun read(errors: MutableList<String> = ArrayList()): Settings? {
        var result = other
        for (t in types) {
            val name = "${Texts.name(t.type)} break"
            val interval = t.interval.seconds
            val length = t.length.seconds
            if (interval == null) errors += t.interval.problem("$name interval")
            if (length == null) errors += t.length.problem("$name length")
            if (interval != null && length != null) result = result.with(t.type, TypeSettings(t.enabled, interval, length))
        }
        return if (errors.isEmpty()) result else null
    }

    val dirty get() = read() != saved

    fun defaults() {
        val d = Settings()
        for (t in types) {
            t.enabled = d.of(t.type).enabled
            t.interval.set(d.of(t.type).intervalSeconds)
            t.length.set(d.of(t.type).lengthSeconds)
        }
        other = d
    }
}

@Composable
fun SettingsScreen(draft: SettingsDraft, startup: Startup, open: (List<Intent>) -> Unit, addTile: (() -> Unit)?, deleteHistory: () -> Unit) {
    val p = LocalPalette.current
    for (t in draft.types) TypeCard(t)
    val o = draft.other
    Card {
        Label("Smart mode")
        Text("Time still counts, but no break covers the screen and no chime plays. A break that is due waits until you are done.", color = p.muted)
        Toggle("In calls and meetings", o.holdDuringCalls, "Phone and internet calls, or an app using the microphone or camera") { draft.other = o.copy(holdDuringCalls = it) }
        Toggle("While recording the screen", o.holdDuringRecording, "Casting and other displays; recording itself only from Android 15") { draft.other = o.copy(holdDuringRecording = it) }
        Toggle("In full-screen apps", o.holdInFullScreen, "Video, games and presentations") { draft.other = o.copy(holdInFullScreen = it) }
        ChosenApps(o.holdForApps) { draft.other = draft.other.copy(holdForApps = it) }
    }
    Card {
        Label("General")
        Toggle("Start with the phone", o.startWithPhone, if (startup.worked) "Worked after the last restart" else if (startup.failed) "Did not work after the last restart" else null) { draft.other = o.copy(startWithPhone = it) }
        Toggle("Locked phone counts as a break", o.lockCountsAsBreak, "The time with the screen off always counts") { draft.other = o.copy(lockCountsAsBreak = it) }
        Toggle("Chime when a break starts and ends", o.chimeEnabled, "As loud as notifications; silent mode silences it") { draft.other = o.copy(chimeEnabled = it) }
        Toggle("Wait while I am typing", o.waitWhileTyping, "While the keyboard is open, for at most a minute") { draft.other = o.copy(waitWhileTyping = it) }
        Toggle("Pause music and video", o.pauseMedia) { draft.other = o.copy(pauseMedia = it) }
    }
    Card {
        Label("Keep Recenter running")
        Text("Some phones stop apps to save battery. If breaks stop coming, check these.", color = p.muted)
        Page("Battery", startup.maker.battery) { open(startup.ownBatteryPages()); startup.onBatteryOpened() }
        Page("Starting with the phone", startup.maker.autostart) { open(startup.autostartPages()); startup.onAutostartOpened() }
        if (startup.maySleep) Page("Unused apps", "Android puts apps to sleep that you do not open for three months. Turn off the switch about unused apps, near the end of the page.") { open(listOf(startup.appPage())) }
        if (startup.maker.ownBattery) Text("Also lock Recenter in the list of recent apps, so that cleaning up does not close it.", Modifier.padding(top = 12.dp), color = p.muted, fontSize = 13.sp)
    }
    Card {
        Label("Colours")
        Chips(ColorTheme.entries, o.theme, { it.name.lowercase().replaceFirstChar(Char::uppercase) }) { draft.other = o.copy(theme = it) }
        Spacer(Modifier.height(18.dp))
        Label("Quick start")
        Text("The \"Start break\" button in Quick Settings starts your next break from any app." +
            if (addTile == null) " Swipe down twice, tap the pencil and drag it in." else "", color = p.muted)
        if (addTile != null) Action("Add the button", Modifier.padding(top = 8.dp), onClick = addTile)
    }
    Card {
        Label("Data")
        var asking by remember { mutableStateOf(false) }
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            Action("Reset to defaults", onClick = draft::defaults)
            Action("Delete all history...") { asking = true }
        }
        if (asking) {
            Text("Delete all history? This cannot be undone.", Modifier.padding(vertical = 10.dp))
            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Action("Keep history") { asking = false }
                Action("Delete permanently", color = p.alarm) { asking = false; deleteHistory() }
            }
        }
    }
}

@Composable
private fun Page(title: String, steps: String, open: () -> Unit) {
    Text(title, Modifier.padding(top = 12.dp), fontWeight = FontWeight.SemiBold)
    Text(steps, color = LocalPalette.current.muted, fontSize = 13.sp)
    Action("Open settings", Modifier.padding(top = 6.dp).semantics { contentDescription = "Open settings: $title" }, onClick = open)
}

@Composable
private fun ChosenApps(chosen: Set<String>, onChange: (Set<String>) -> Unit) {
    val p = LocalPalette.current
    val context = LocalContext.current
    var choosing by remember { mutableStateOf(false) }
    val names = remember(chosen) { chosen.map { AppWatch.label(context, it) }.sortedBy { it.lowercase() } }
    Text("While I am using these apps", Modifier.padding(top = 9.dp), fontWeight = FontWeight.SemiBold)
    Text(if (names.isEmpty()) "None yet. Breaks wait while an app you choose is on screen." else names.joinToString(", "), color = p.muted, fontSize = 13.sp)
    Action("Choose apps...", Modifier.padding(top = 8.dp)) { choosing = true }
    if (choosing) AppPicker(chosen, onChange) { choosing = false }
}

@Composable
private fun AppPicker(chosen: Set<String>, onChange: (Set<String>) -> Unit, close: () -> Unit) = Dialog(close) {
    val p = LocalPalette.current
    val context = LocalContext.current
    var search by remember { mutableStateOf("") }
    val apps by produceState<List<Pair<String, String>>?>(null) { value = withContext(Dispatchers.IO) { AppWatch.installed(context, chosen) } }
    Column(Modifier.fillMaxWidth().fillMaxHeight(0.85f).background(p.surface, RoundedCornerShape(20.dp)).padding(18.dp)) {
        Label("Apps that hold breaks back")
        OutlinedTextField(search, { search = it }, Modifier.fillMaxWidth().semantics { contentDescription = "Search apps" }, singleLine = true,
            placeholder = { Text("Search", color = p.muted) },
            colors = OutlinedTextFieldDefaults.colors(focusedBorderColor = p.accent, unfocusedBorderColor = p.edge, cursorColor = p.accent))
        val found = apps?.filter { it.second.contains(search.trim(), ignoreCase = true) }
        if (found.isNullOrEmpty()) Text(if (found == null) "Looking for apps..." else "No app found.", Modifier.weight(1f).padding(top = 12.dp), color = p.muted)
        else LazyColumn(Modifier.weight(1f).padding(vertical = 8.dp)) {
            items(found, { it.first }) { (id, name) -> Toggle(name, id in chosen) { onChange(if (it) chosen + id else chosen - id) } }
        }
        Action("Done", Modifier.align(Alignment.End), primary = true, onClick = close)
    }
}

@Composable
private fun TypeCard(t: SettingsDraft.Type) = Card {
    val name = "${Texts.name(t.type)} break"
    Toggle(name, t.enabled, Texts.guidance(t.type)) { t.enabled = it }
    val (every, lasts, limits) = when (t.type) {
        BreakType.EYE -> Triple(listOf(20, 30, 45, 60), listOf(20, 30, 50, 60), "1 min to 2:00 h" to "10 to 300")
        BreakType.MOVE -> Triple(listOf(30, 45, 60, 90), listOf(3, 5, 10), "10 min to 4:00 h" to "1 to 30")
        BreakType.LONG -> Triple(listOf(120, 150, 180), listOf(10, 15, 20), "30 min to 8:00 h" to "5 min to 1:00 h")
    }
    Number("Every", "$name interval", t.interval, every.map { it * 60 }, limits.first)
    Number("Lasts", "$name length", t.length, lasts.map { if (t.type == BreakType.EYE) it else it * 60 }, limits.second)
}

@Composable
private fun Number(title: String, name: String, draft: NumberDraft, presets: List<Int>, limits: String) {
    val p = LocalPalette.current
    Row(Modifier.padding(top = 12.dp, bottom = 8.dp)) {
        Text(title, Modifier.weight(1f), fontWeight = FontWeight.SemiBold)
        val value = draft.seconds
        // An eye break of 60 s stays in seconds, like its box.
        Text(if (value == null) "–" else if (draft.unit == "s") "$value s" else TimeText.duration(value * SECOND), color = p.accentText, fontSize = 17.sp, fontWeight = FontWeight.SemiBold)
    }
    Chips(presets, draft.seconds, { if (draft.unit == "s") "$it s" else TimeText.duration(it * SECOND) }) { draft.set(it) }
    Row(Modifier.padding(top = 8.dp), verticalAlignment = Alignment.CenterVertically) {
        OutlinedTextField(draft.text, { if (it.length <= 7) draft.text = it }, Modifier.width(104.dp).semantics { contentDescription = "$name, custom value" },
            singleLine = true, keyboardOptions = KeyboardOptions(keyboardType = if (draft.unit == "s") KeyboardType.Number else KeyboardType.Text),
            colors = OutlinedTextFieldDefaults.colors(focusedBorderColor = p.accent, unfocusedBorderColor = p.edge, cursorColor = p.accent))
        Text("${draft.unit}  ($limits)", color = p.muted, modifier = Modifier.padding(start = 10.dp))
    }
}
