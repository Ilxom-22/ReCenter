package com.eyerest.app.ui

import android.Manifest
import android.annotation.SuppressLint
import android.app.StatusBarManager
import android.content.ComponentName
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.drawable.Icon
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.PowerManager
import android.provider.Settings as SystemSettings
import androidx.activity.ComponentActivity
import androidx.activity.SystemBarStyle
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.eyerest.app.BreakTile
import com.eyerest.app.Controller
import com.eyerest.app.EyeRestApp
import com.eyerest.app.KeepService
import com.eyerest.app.R
import kotlinx.coroutines.delay

private class Message(val text: String, val error: Boolean)

/** One thing Android wants the user to allow, and why. */
private class Permit(val title: String, val why: String, val ask: () -> Unit)

class MainActivity : ComponentActivity() {
    private lateinit var controller: Controller
    private var missing by mutableStateOf<List<Permit>>(emptyList())
    private val notifications = registerForActivityResult(ActivityResultContracts.RequestPermission()) { granted ->
        // Android stops asking after a second refusal; its settings page still works.
        if (!granted && !shouldShowRequestPermissionRationale(Manifest.permission.POST_NOTIFICATIONS))
            open(Intent(SystemSettings.ACTION_APP_NOTIFICATION_SETTINGS).putExtra(SystemSettings.EXTRA_APP_PACKAGE, packageName))
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val clear = SystemBarStyle.dark(android.graphics.Color.TRANSPARENT)
        enableEdgeToEdge(clear, clear)
        controller = EyeRestApp.controller(this)
        KeepService.start(this)
        setContent { EyeRestTheme(controller.settings.theme) { Screen() } }
    }

    override fun onResume() {
        super.onResume()
        missing = findMissing()
    }

    @SuppressLint("BatteryLife") // counting all day is the purpose of the app
    private fun findMissing() = buildList {
        val self = Uri.parse("package:$packageName")
        if (!SystemSettings.canDrawOverlays(this@MainActivity))
            add(Permit("Show breaks over other apps", "Needed for the break screen. Without it a break is only a notification.") {
                open(Intent(SystemSettings.ACTION_MANAGE_OVERLAY_PERMISSION, self))
            })
        if (Build.VERSION.SDK_INT >= 33 && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED)
            add(Permit("Show the countdown notification", "Silent. It has buttons to start a break or pause.") { notifications.launch(Manifest.permission.POST_NOTIFICATIONS) })
        if (!getSystemService(PowerManager::class.java).isIgnoringBatteryOptimizations(packageName))
            add(Permit("Keep running in the background", "Otherwise Android may stop the counting, and breaks come late or not at all.") {
                open(Intent(SystemSettings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, self))
            })
    }

    private fun open(intent: Intent) {
        try {
            startActivity(intent)
        } catch (_: android.content.ActivityNotFoundException) {
            startActivity(Intent(SystemSettings.ACTION_SETTINGS))
        }
    }

    @SuppressLint("NewApi") // only offered from Android 13
    private fun addTile() = getSystemService(StatusBarManager::class.java).requestAddTileService(ComponentName(this, BreakTile::class.java), "Start break",
        Icon.createWithResource(this, R.drawable.ic_eye), mainExecutor) { }

    @Composable
    private fun Screen() {
        val p = LocalPalette.current
        val saved = controller.settings
        var inSettings by remember { mutableStateOf(false) }
        var draft by remember(saved) { mutableStateOf(SettingsDraft(saved)) }
        var message by remember { mutableStateOf<Message?>(null) }
        LaunchedEffect(message) {
            message?.let {
                delay(if (it.error) 10_000 else 4_000)
                message = null
            }
        }
        BackHandler(inSettings) { inSettings = false }

        fun save() {
            val errors = ArrayList<String>()
            draft.read(errors)?.let { errors += controller.apply(it) }
            message = if (errors.isEmpty()) Message("Settings saved.", false) else Message("Settings were not saved.\n" + errors.joinToString("\n"), true)
        }

        Column(Modifier.fillMaxSize().windowInsetsPadding(WindowInsets.safeDrawing)) {
            Row(Modifier.fillMaxWidth().padding(16.dp, 12.dp), verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) {
                    Text("EYEREST", color = p.muted, fontSize = 12.sp)
                    Text("Look up, stand up, rest", fontSize = 20.sp, fontWeight = FontWeight.SemiBold, modifier = Modifier.semantics { heading() })
                }
            }
            Box(Modifier.padding(horizontal = 16.dp).padding(bottom = 12.dp)) { Chips(listOf(false, true), inSettings, { if (it) "Settings" else "Dashboard" }) { inSettings = it } }
            Box(Modifier.weight(1f)) {
                key(inSettings) {
                    BoxWithConstraints {
                        val wide = maxWidth >= 720.dp
                        Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(horizontal = 16.dp).padding(bottom = 16.dp),
                            horizontalAlignment = Alignment.CenterHorizontally) {
                            Column(Modifier.widthIn(max = 1000.dp), verticalArrangement = Arrangement.spacedBy(16.dp)) {
                                if (missing.isNotEmpty()) Permits()
                                if (inSettings) SettingsScreen(draft, if (Build.VERSION.SDK_INT >= 33) ::addTile else null) {
                                    message = if (controller.deleteHistory()) Message("History deleted.", false) else Message("The history could not be deleted. Try again.", true)
                                } else Dashboard(controller, wide)
                            }
                        }
                    }
                }
                message?.let { Toast(it, Modifier.align(Alignment.BottomCenter)) { message = null } }
            }
            if (inSettings) Row(Modifier.fillMaxWidth().background(p.tile).padding(16.dp, 10.dp), horizontalArrangement = Arrangement.spacedBy(8.dp, Alignment.End)) {
                Action("Cancel", enabled = draft.dirty) { draft = SettingsDraft(saved); message = null }
                Action("Save", primary = true, enabled = draft.dirty, onClick = ::save)
            }
        }
    }

    @Composable
    private fun Permits() {
        val p = LocalPalette.current
        Card(colors = listOf(p.warnBg, p.warnBg), edge = p.warn.copy(alpha = 0.33f)) {
            Label("Please allow", p.warn)
            for (permit in missing) {
                Text(permit.title, fontWeight = FontWeight.SemiBold)
                Text(permit.why, color = p.muted, fontSize = 14.sp)
                Action("Allow", Modifier.padding(top = 4.dp, bottom = 12.dp), onClick = permit.ask)
            }
            Text("Some phones (Xiaomi, Samsung, Huawei, Oppo and others) also have their own battery settings. If breaks stop coming, allow EyeRest there too.", color = p.muted, fontSize = 13.sp)
        }
    }

    @Composable
    private fun Toast(message: Message, modifier: Modifier, dismiss: () -> Unit) {
        val p = LocalPalette.current
        val color = if (message.error) p.alarm else p.good
        Row(modifier.padding(16.dp).widthIn(max = 560.dp).background(p.surface, RoundedCornerShape(14.dp)).border(1.dp, color, RoundedCornerShape(14.dp)).padding(14.dp, 8.dp),
            verticalAlignment = Alignment.CenterVertically) {
            Text(if (message.error) "!" else "✓", color = color, fontWeight = FontWeight.Bold, fontSize = 18.sp)
            Text(message.text, Modifier.weight(1f, fill = false).padding(horizontal = 12.dp).semantics { liveRegion = LiveRegionMode.Assertive })
            Action("Dismiss", onClick = dismiss)
        }
    }
}
