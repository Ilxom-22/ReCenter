package com.eyerest.app

import android.annotation.SuppressLint
import android.app.ActivityManager
import android.app.AppOpsManager
import android.app.job.JobInfo
import android.app.job.JobParameters
import android.app.job.JobScheduler
import android.app.job.JobService
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.os.Process
import android.os.SystemClock
import android.provider.Settings
import androidx.core.content.edit

/** A phone maker's own switch that decides whether apps may start by themselves. Android has no common way to read or open it. */
enum class Maker(private val names: String, val steps: String, val mustAllow: Boolean, vararg val pages: String) {
    XIAOMI("xiaomi redmi poco blackshark", "Turn on Autostart for Recenter. Then, in its battery settings, choose No restrictions.", true,
        "com.miui.securitycenter/com.miui.permcenter.autostart.AutoStartManagementActivity"),
    OPPO("oppo realme oneplus", "Turn on Auto launch for Recenter. In its battery settings, also allow background activity.", true,
        "com.oplus.safecenter/com.oplus.safecenter.startupapp.view.StartupAppListActivity",
        "com.coloros.safecenter/com.coloros.safecenter.startupapp.StartupAppListActivity",
        "com.coloros.safecenter/com.coloros.safecenter.permission.startup.StartupAppListActivity",
        "com.oneplus.security/com.oneplus.security.chainlaunch.view.ChainLaunchAppListActivity"),
    VIVO("vivo iqoo", "Turn on Autostart for Recenter. In its battery settings, also allow background use.", true,
        "com.vivo.permissionmanager/com.vivo.permissionmanager.activity.BgStartUpManagerActivity",
        "com.iqoo.secure/com.iqoo.secure.ui.phoneoptimize.BgStartUpManager"),
    HUAWEI("huawei", "In App launch, switch Recenter to Manage manually and turn on all three switches.", true,
        "com.huawei.systemmanager/com.huawei.systemmanager.startupmgr.ui.StartupNormalAppListActivity",
        "com.huawei.systemmanager/com.huawei.systemmanager.optimize.process.ProtectActivity"),
    HONOR("honor", "In App launch, switch Recenter to Manage manually and turn on all three switches.", true,
        "com.hihonor.systemmanager/com.hihonor.systemmanager.startupmgr.ui.StartupNormalAppListActivity",
        "com.huawei.systemmanager/com.huawei.systemmanager.startupmgr.ui.StartupNormalAppListActivity"),
    TRANSSION("tecno infinix itel", "In Phone Master, open Auto-start management and allow Recenter.", true),
    SAMSUNG("samsung", "In Settings, Battery, Background usage limits, add Recenter to Never sleeping apps.", false,
        "com.samsung.android.lool/com.samsung.android.sm.battery.ui.BatteryActivity",
        "com.samsung.android.lool/com.samsung.android.sm.ui.battery.BatteryActivity"),
    OTHER("", "In Recenter's app settings, open Battery and choose Unrestricted. If the phone has an Autostart switch, turn it on.", false);

    companion object {
        fun of(manufacturer: String) = manufacturer.trim().lowercase().substringBefore(' ').let { name -> entries.first { it == OTHER || name in it.names.split(' ') } }
    }
}

/** Finds out whether the phone really starts Recenter by itself, and brings it back when it does not. */
class Startup(private val context: Context) {
    private val saved = context.getSharedPreferences("startup", Context.MODE_PRIVATE)
    private val boot = Settings.Global.getInt(context.contentResolver, Settings.Global.BOOT_COUNT, 0)
    private var opened = false
    private var openedLate = false
    val maker = Maker.of(Build.MANUFACTURER)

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

    /** Something the user should look at: it failed, or this maker is known to block it and the user has not been there yet. */
    val needsUser get() = saved.getInt(HIDDEN, 0) != boot && (failed || autostart() == false || maker.mustAllow && autostart() == null && !saved.getBoolean(CONFIRMED, false))

    /** Worth a line in the notification: known to be broken, not merely unknown. */
    val broken get() = saved.getInt(HIDDEN, 0) != boot && (failed || autostart() == false)

    /** The user says it is done. The next restart shows whether it worked. */
    fun confirm() = saved.edit {
        putInt(HIDDEN, boot)
        putBoolean(CONFIRMED, true)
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
    fun pages() = maker.pages.map { Intent().setComponent(ComponentName.unflattenFromString(it)) } + appPage()

    fun appPage() = Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:${context.packageName}"))

    val restricted get() = Build.VERSION.SDK_INT >= 28 && context.getSystemService(ActivityManager::class.java).isBackgroundRestricted

    /** Android takes permissions back from apps that are not opened for months, and this one never needs to be opened. */
    val mayLosePermissions get() = Build.VERSION.SDK_INT >= 30 && !context.packageManager.isAutoRevokeWhitelisted

    /** What the notification says when breaks cannot work as they should. */
    fun problem(startWithPhone: Boolean) = when {
        !Settings.canDrawOverlays(context) -> "Breaks cannot cover the screen. Tap to allow it."
        restricted -> "The phone limits Recenter in the background. Tap to fix it."
        startWithPhone && broken -> "Recenter may not start with the phone. Tap to fix it."
        else -> null
    }

    private companion object {
        const val FIRST = "firstBoot"
        const val SEEN = "startedInBoot"
        const val HIDDEN = "hiddenInBoot"
        const val CONFIRMED = "confirmed"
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
