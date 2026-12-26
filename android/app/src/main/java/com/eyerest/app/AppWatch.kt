package com.eyerest.app

import android.app.AppOpsManager
import android.app.usage.UsageEvents
import android.app.usage.UsageStatsManager
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Process

/** Which apps are on screen, from the notes Android keeps for its own screen time page. Nothing of it is stored. */
class AppWatch(private val context: Context) {
    private val usage = context.getSystemService(UsageStatsManager::class.java)
    private val screen = AppsOnScreen()
    private var readUntil = 0L

    /** Usually one; two in split screen. Empty without the permission. */
    fun onScreen(): Set<String> {
        if (!isAllowed(context)) return emptySet()
        val now = System.currentTimeMillis()
        // Read a little twice, as notes can arrive late. After a pause or a clock change, start again from yesterday.
        val from = if (readUntil in now - DAY..now) readUntil - OVERLAP else now - DAY
        readUntil = now
        try {
            screen.home = context.packageManager.resolveActivity(Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_HOME), PackageManager.MATCH_DEFAULT_ONLY)?.activityInfo?.packageName
            val events = usage.queryEvents(from, now) ?: return emptySet() // null while the phone is still locked after a restart
            val event = UsageEvents.Event()
            while (events.getNextEvent(event)) screen.onEvent(event.eventType, event.packageName, event.className)
        } catch (_: RuntimeException) {
            return emptySet()
        }
        return screen.apps
    }

    companion object {
        private const val DAY = 24 * 3600_000L
        private const val OVERLAP = 5_000L

        fun isAllowed(context: Context): Boolean {
            val ops = context.getSystemService(AppOpsManager::class.java)
            @Suppress("DEPRECATION")
            return ops.checkOpNoThrow(AppOpsManager.OPSTR_GET_USAGE_STATS, Process.myUid(), context.packageName) == AppOpsManager.MODE_ALLOWED
        }

        /** Every app with an icon, by name, and those already chosen even if they are gone. Slow: not on the main thread. */
        fun installed(context: Context, chosen: Set<String>): List<Pair<String, String>> {
            val packages = context.packageManager
            val launchable = packages.queryIntentActivities(Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER), 0)
                .map { it.activityInfo.packageName }.filter { it != context.packageName }
            return (launchable + chosen).distinct().map { it to label(context, it) }.sortedBy { it.second.lowercase() }
        }

        fun label(context: Context, name: String): String = try {
            context.packageManager.run { getApplicationInfo(name, 0).loadLabel(this).toString() }
        } catch (_: PackageManager.NameNotFoundException) {
            name // no longer installed
        }
    }
}

/** Follows screens opening and closing. */
class AppsOnScreen {
    private val open = LinkedHashSet<Pair<String?, String?>>()
    var home: String? = null
    val apps get() = open.mapNotNullTo(HashSet()) { it.first }

    fun onEvent(type: Int, app: String?, screen: String?) {
        when (type) {
            OPENED -> {
                // An app that crashed may never be noted as closed; the home screen shows that nothing else is open.
                if (app == home) open.clear()
                open += app to screen
            }
            CLOSED -> open -= app to screen
            SCREEN_OFF, SHUTDOWN, STARTUP -> open.clear()
        }
    }

    companion object {
        // The numbers of UsageEvents.Event, some of which have names only in newer Android versions.
        const val OPENED = 1
        const val CLOSED = 2
        const val SCREEN_OFF = 16
        const val SHUTDOWN = 26
        const val STARTUP = 27
    }
}
