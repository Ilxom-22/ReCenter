package com.eyerest.app

import android.annotation.SuppressLint
import android.app.ActivityManager
import android.app.AppOpsManager
import android.app.ApplicationExitInfo
import android.app.job.JobInfo
import android.app.job.JobParameters
import android.app.job.JobScheduler
import android.app.job.JobService
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.os.PowerManager
import android.os.Process
import android.os.SystemClock
import android.provider.Settings
import androidx.core.content.edit

/**
 * A phone maker's own switches: whether apps may start by themselves ([autostart]) and how long they may run ([battery]).
 * Android has no common way to read or open them. With [ownBattery], the maker's battery manager overrules Android's own
 * "unrestricted" setting and turns it off again by itself, so only the maker's page helps.
 */
enum class Maker(private val names: String, val autostart: String, val battery: String, val ownBattery: Boolean,
    val autostartPages: List<String> = emptyList(), val batteryPages: List<String> = emptyList()) {
    XIAOMI("xiaomi redmi poco blackshark", "Turn on Autostart for Recenter.", "Choose No restrictions.", true,
        listOf("com.miui.securitycenter/com.miui.permcenter.autostart.AutoStartManagementActivity"),
        listOf("com.miui.powerkeeper/com.miui.powerkeeper.ui.HiddenAppsConfigActivity")),
    OPPO("oppo realme oneplus", "Turn on Auto launch for Recenter.", "Open Battery usage and allow background activity.", true, listOf(
        "com.oplus.safecenter/com.oplus.safecenter.startupapp.view.StartupAppListActivity",
        "com.coloros.safecenter/com.coloros.safecenter.startupapp.StartupAppListActivity",
        "com.coloros.safecenter/com.coloros.safecenter.permission.startup.StartupAppListActivity",
        "com.oneplus.security/com.oneplus.security.chainlaunch.view.ChainLaunchAppListActivity")),
    VIVO("vivo iqoo", "Turn on Autostart for Recenter.", "In the phone's Settings, Battery, Background power consumption management, let Recenter run without limits.", true, listOf(
        "com.vivo.permissionmanager/com.vivo.permissionmanager.activity.BgStartUpManagerActivity",
        "com.iqoo.secure/com.iqoo.secure.ui.phoneoptimize.BgStartUpManager"),
        listOf("com.vivo.abe/com.vivo.applicationbehaviorengine.ui.ExcessivePowerManagerActivity")),
    HUAWEI("huawei", "In App launch, switch Recenter to Manage manually and turn on all three switches.", "In App launch, let Recenter run in the background.", true, listOf(
        "com.huawei.systemmanager/com.huawei.systemmanager.startupmgr.ui.StartupNormalAppListActivity",
        "com.huawei.systemmanager/com.huawei.systemmanager.optimize.process.ProtectActivity")),
    HONOR("honor", "In App launch, switch Recenter to Manage manually and turn on all three switches.", "In App launch, let Recenter run in the background.", true, listOf(
        "com.hihonor.systemmanager/com.hihonor.systemmanager.startupmgr.ui.StartupNormalAppListActivity",
        "com.huawei.systemmanager/com.huawei.systemmanager.startupmgr.ui.StartupNormalAppListActivity")),
    TRANSSION("tecno infinix itel", "In Phone Master, open Auto-start management and allow Recenter.", "Open Battery and choose Unrestricted.", true),
    SAMSUNG("samsung", "In Settings, Battery, Background usage limits, add Recenter to Never sleeping apps.", "Add Recenter to Never sleeping apps.", false, listOf(
        "com.samsung.android.lool/com.samsung.android.sm.battery.ui.BatteryActivity",
        "com.samsung.android.lool/com.samsung.android.sm.ui.battery.BatteryActivity")),
    OTHER("", "If the phone has an Autostart switch, turn it on for Recenter.", "Open Battery and choose Unrestricted.", false);

    companion object {
        fun of(manufacturer: String) = manufacturer.trim().lowercase().substringBefore(' ').let { name -> entries.first { it == OTHER || name in it.names.split(' ') } }
    }
}

/** Finds out whether the phone really starts Recenter by itself and lets it run, and brings it back when it does not. */
class Startup(private val context: Context) {
    private val saved = context.getSharedPreferences("startup", Context.MODE_PRIVATE)
    private val boot = Settings.Global.getInt(context.contentResolver, Settings.Global.BOOT_COUNT, 0)
    private var opened = false
    private var openedLate = false
    // Test runs of the debug build can pretend to be another phone.
    val maker = Maker.of(if (BuildConfig.DEBUG) saved.getString("maker", null) ?: Build.MANUFACTURER else Build.MANUFACTURER)

    init {
        // The phone was already on when the app was installed, so this time says nothing.
        if (!saved.contains(FIRST)) saved.edit { putInt(FIRST, boot) }
    }

    /** The phone started the app. Newer Android versions also say so late, once the user has opened it: that does not count. */
    fun onStartedByPhone() {
        if (!openedLate) saved.edit { putInt(SEEN, boot) }
    }

    /** The job also runs while the app is already open, which says nothing about starting. */
    fun onStartedByJob() {
        if (!opened) onStartedByPhone()
    }

    /** Opening it right after a restart proves nothing: the phone's own start may still be on its way. */
    fun onOpened() {
        opened = true
        if (SystemClock.elapsedRealtime() > GRACE) openedLate = true
    }

    val worked get() = boot != 0 && saved.getInt(SEEN, 0) == boot

    val failed get() = boot != 0 && !worked && saved.getInt(FIRST, 0) != boot && SystemClock.elapsedRealtime() > GRACE

    /** Worth a line in the notification: known to be broken, not merely unknown. */
    val broken get() = saved.getInt(HIDDEN, 0) != boot && (failed || autostart() == false)

    /** The user has been to the page. The next restart shows whether it worked. */
    fun onAutostartOpened() = saved.edit { putInt(HIDDEN, boot) }

    private val unrestricted get() = context.getSystemService(PowerManager::class.java).isIgnoringBatteryOptimizations(context.packageName)

    /**
     * The user should let Recenter run in the background. Where the maker's battery manager keeps undoing Android's setting,
     * that setting says little: once the user has been to the maker's page, only being stopped counts.
     */
    val needsBattery: Boolean get() {
        if (restricted) return true
        if (unrestricted) {
            if (!saved.getBoolean(GRANTED, false)) saved.edit { putBoolean(GRANTED, true) }
            return false
        }
        return !maker.ownBattery || Build.VERSION.SDK_INT < 30 || saved.getLong(ASKED, 0).let { it == 0L || stoppedSince(it) }
    }

    /** It was allowed before, so asking Android again would not last. */
    private val undone get() = saved.getBoolean(GRANTED, false) || saved.contains(ASKED)

    fun batteryReason() = "Otherwise the phone may stop the counting, and breaks come late or not at all." +
        if (restricted || maker.ownBattery && undone) " This phone turned it off again. " + maker.battery else if (maker == Maker.XIAOMI) " " + maker.battery else ""

    /** Android's own question first, unless this phone undoes the answer. */
    @SuppressLint("BatteryLife") // counting all day is the purpose of the app
    fun batteryPages(): List<Intent> {
        val ask = Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, Uri.parse("package:${context.packageName}"))
        return if (restricted || maker == Maker.XIAOMI || maker.ownBattery && undone) ownBatteryPages() else listOf(ask, appPage())
    }

    fun ownBatteryPages() = maker.batteryPages.map { component(it).putExtra("package_name", context.packageName).putExtra("package_label", "Recenter") } + appPage()

    fun onBatteryOpened() {
        if (maker == Maker.XIAOMI || maker.ownBattery && undone) saved.edit { putLong(ASKED, System.currentTimeMillis()) }
    }

    /** The phone ended the app, which it should not do to one that shows a notification. Crashes and updates do not count. */
    private fun stoppedSince(time: Long): Boolean {
        if (Build.VERSION.SDK_INT < 30) return false
        val updated = context.packageManager.getPackageInfo(context.packageName, 0).lastUpdateTime
        val reasons = setOf(ApplicationExitInfo.REASON_SIGNALED, ApplicationExitInfo.REASON_LOW_MEMORY, ApplicationExitInfo.REASON_EXCESSIVE_RESOURCE_USAGE,
            ApplicationExitInfo.REASON_USER_REQUESTED, ApplicationExitInfo.REASON_OTHER)
        return context.getSystemService(ActivityManager::class.java).getHistoricalProcessExitReasons(null, 0, 20)
            .any { it.processName == context.packageName && it.timestamp > time && it.reason in reasons && it.timestamp !in updated - 60_000..updated + 10_000 }
    }

    /** Only Xiaomi's switch can be read, and only through an unofficial call; null when unknown. */
    @SuppressLint("DiscouragedPrivateApi")
    private fun autostart(): Boolean? {
        if (maker != Maker.XIAOMI) return null
        return try {
            val int = Int::class.javaPrimitiveType
            val mode = AppOpsManager::class.java.getMethod("checkOpNoThrow", int, int, String::class.java)
                .invoke(context.getSystemService(AppOpsManager::class.java), XIAOMI_AUTOSTART, Process.myUid(), context.packageName)
            mode == AppOpsManager.MODE_ALLOWED
        } catch (_: ReflectiveOperationException) {
            null
        } catch (_: RuntimeException) {
            null
        }
    }

    /** The maker's page first, then the app's own page, which every phone has. */
    fun autostartPages() = maker.autostartPages.map(::component) + appPage()

    private fun component(page: String) = Intent().setComponent(ComponentName.unflattenFromString(page))

    fun appPage() = Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:${context.packageName}"))

    private val restricted get() = Build.VERSION.SDK_INT >= 28 && context.getSystemService(ActivityManager::class.java).isBackgroundRestricted

    /** Android puts apps to sleep that are not opened for three months, and this one never needs to be opened. */
    val maySleep get() = Build.VERSION.SDK_INT >= 30 && !context.packageManager.isAutoRevokeWhitelisted

    /** What the notification says when breaks cannot work as they should. */
    fun problem(startWithPhone: Boolean) = when {
        !Settings.canDrawOverlays(context) -> "Breaks cannot cover the screen. Tap to allow it."
        needsBattery && undone -> "The phone limits Recenter in the background. Tap to fix it."
        startWithPhone && broken -> "Recenter may not start with the phone. See Settings."
        else -> null
    }

    private companion object {
        const val FIRST = "firstBoot"
        const val SEEN = "startedInBoot"
        const val HIDDEN = "hiddenInBoot"
        const val GRANTED = "batteryGranted"
        const val ASKED = "batteryAskedAt"
        const val GRACE = 120_000L
        const val XIAOMI_AUTOSTART = 10008
    }
}

/** Second way to start: Android runs this every 15 minutes, also after a restart, in case the phone withheld the start message or stopped the app. */
class ReviveJob : JobService() {
    override fun onStartJob(params: JobParameters): Boolean {
        val app = application as EyeRestApp
        if (app.controller.settings.startWithPhone && KeepService.start(this)) app.startup.onStartedByJob()
        return false
    }

    override fun onStopJob(params: JobParameters) = false

    companion object {
        private const val ID = 1

        fun schedule(context: Context, wanted: Boolean) {
            val jobs = context.getSystemService(JobScheduler::class.java)
            if (!wanted) return jobs.cancel(ID)
            if (jobs.getPendingJob(ID) != null) return
            jobs.schedule(JobInfo.Builder(ID, ComponentName(context, ReviveJob::class.java)).setPeriodic(15 * 60_000L).setPersisted(true).build())
        }
    }
}
