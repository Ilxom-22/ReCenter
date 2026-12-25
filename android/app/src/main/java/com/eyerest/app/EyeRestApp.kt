package com.eyerest.app

import android.annotation.SuppressLint
import android.app.*
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.graphics.drawable.Icon
import android.os.Build
import android.os.IBinder
import android.os.SystemClock
import android.provider.Settings
import android.service.quicksettings.Tile
import android.service.quicksettings.TileService
import android.util.Log
import com.eyerest.app.engine.PauseKind
import com.eyerest.app.ui.MainActivity

class EyeRestApp : Application() {
    lateinit var controller: Controller
        private set

    lateinit var startup: Startup
        private set

    override fun onCreate() {
        super.onCreate()
        startup = Startup(this)
        controller = Controller(this)
        controller.refreshLow()
    }

    companion object {
        fun controller(context: Context) = (context.applicationContext as EyeRestApp).controller
        fun startup(context: Context) = (context.applicationContext as EyeRestApp).startup
    }
}

/** Keeps the app counting, with the notification Android asks for in return. */
class KeepService : Service() {
    private lateinit var controller: Controller
    private lateinit var startup: Startup
    private var shown: Triple<String, String?, Boolean>? = null
    private var problem: String? = null
    private var problemAt = 0L

    override fun onCreate() {
        super.onCreate()
        controller = EyeRestApp.controller(this)
        startup = EyeRestApp.startup(this)
        problem = startup.problem(controller.settings.startWithPhone)
        ReviveJob.schedule(this, controller.settings.startWithPhone)
        val manager = getSystemService(NotificationManager::class.java)
        manager.createNotificationChannel(NotificationChannel(QUIET, "Countdown", NotificationManager.IMPORTANCE_LOW).apply {
            description = "The permanent, silent notification with the next break"
            setShowBadge(false)
        })
        manager.createNotificationChannel(NotificationChannel(ALERT, "Breaks without cover", NotificationManager.IMPORTANCE_HIGH).apply {
            description = "Only used while Recenter may not draw over other apps"
            setSound(null, null) // the chime is played by the app
        })
        if (Build.VERSION.SDK_INT >= 34) startForeground(ID, build(), ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE) else startForeground(ID, build())
        controller.onChanged = ::update
        controller.start()
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        when (intent?.action) {
            BREAK -> controller.startNext()
            PAUSE -> controller.pause(null, PauseKind.MINUTES30)
            RESUME -> controller.resume(null)
            SKIP -> controller.skip()
            SNOOZE -> controller.snooze()
        }
        return START_STICKY
    }

    override fun onBind(intent: Intent?): IBinder? = null

    private fun paused() = controller.snapshot.types.any { it.pause != null }

    private fun update() {
        val manager = getSystemService(NotificationManager::class.java)
        val time = SystemClock.elapsedRealtime()
        if (time - problemAt >= 10_000) { // permissions can be taken back at any time
            problemAt = time
            problem = startup.problem(controller.settings.startWithPhone)
        }
        val now = Triple(Texts.notification(controller.snapshot), problem, paused())
        if (now != shown) manager.notify(ID, build())
        alert(manager)
    }

    /** Without permission to cover the screen, a break is at least announced. */
    private var alerted = false
    private fun alert(manager: NotificationManager) {
        val current = controller.snapshot.current
        val wanted = current != null && !Settings.canDrawOverlays(this)
        if (wanted == alerted) return
        alerted = wanted
        if (!wanted) return manager.cancel(ALERT_ID)
        manager.notify(ALERT_ID, Notification.Builder(this, ALERT).setSmallIcon(R.drawable.ic_eye)
            .setContentTitle("${Texts.name(current.type)} break").setContentText(Texts.guidance(current.type))
            .setContentIntent(open()).setOngoing(true)
            .addAction(action("Snooze 5 min", SNOOZE)).addAction(action("Skip", SKIP)).build())
    }

    private fun build(): Notification {
        val text = Texts.notification(controller.snapshot)
        shown = Triple(text, problem, paused())
        return Notification.Builder(this, QUIET).setSmallIcon(R.drawable.ic_eye).setContentTitle(text).setContentText(problem)
            .setContentIntent(open()).setOngoing(true).setShowWhen(false).setCategory(Notification.CATEGORY_SERVICE)
            .addAction(action("Start break", BREAK))
            .addAction(if (paused()) action("Resume", RESUME) else action("Pause 30 min", PAUSE)).build()
    }

    private fun open() = PendingIntent.getActivity(this, 0, Intent(this, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE)

    private fun action(label: String, action: String) = Notification.Action.Builder(Icon.createWithResource(this, R.drawable.ic_eye), label,
        PendingIntent.getService(this, 0, Intent(this, KeepService::class.java).setAction(action), PendingIntent.FLAG_IMMUTABLE)).build()

    companion object {
        private const val QUIET = "countdown"
        private const val ALERT = "breaks"
        private const val ID = 1
        private const val ALERT_ID = 2
        const val BREAK = "com.eyerest.app.BREAK"
        private const val PAUSE = "com.eyerest.app.PAUSE"
        private const val RESUME = "com.eyerest.app.RESUME"
        private const val SKIP = "com.eyerest.app.SKIP"
        private const val SNOOZE = "com.eyerest.app.SNOOZE"

        /** Returns whether Android allowed it. */
        fun start(context: Context, action: String? = null): Boolean {
            try {
                context.startForegroundService(Intent(context, KeepService::class.java).setAction(action))
                return true
            } catch (e: IllegalStateException) {
                Log.e("Recenter", "Android refused to start the service", e)
                return false
            }
        }
    }
}

class StartReceiver : BroadcastReceiver() {
    @SuppressLint("UnsafeProtectedBroadcastReceiver") // it does nothing but start our own service
    override fun onReceive(context: Context, intent: Intent) {
        val started = EyeRestApp.controller(context).settings.startWithPhone && KeepService.start(context)
        if (started && intent.action != Intent.ACTION_MY_PACKAGE_REPLACED) EyeRestApp.startup(context).onStartedByPhone()
    }
}

/** The phone's version of the desktop's keyboard shortcut. */
class BreakTile : TileService() {
    override fun onStartListening() {
        // Another chance to come back, if the phone has stopped the app.
        if (EyeRestApp.controller(this).settings.startWithPhone) KeepService.start(this)
        qsTile?.apply {
            state = Tile.STATE_INACTIVE
            label = "Start break"
            if (Build.VERSION.SDK_INT >= 29) subtitle = Texts.notification(EyeRestApp.controller(this@BreakTile).snapshot)
            updateTile()
        }
    }

    override fun onClick() {
        KeepService.start(this, KeepService.BREAK)
    }
}
