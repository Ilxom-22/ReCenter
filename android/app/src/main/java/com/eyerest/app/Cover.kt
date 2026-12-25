package com.eyerest.app

import android.content.Context
import android.graphics.PixelFormat
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.HandlerThread
import android.os.Looper
import android.os.Process
import android.provider.Settings
import android.util.Log
import android.view.KeyEvent
import android.view.WindowManager
import android.widget.FrameLayout
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.ui.platform.ComposeView
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.LifecycleRegistry
import androidx.lifecycle.setViewTreeLifecycleOwner
import androidx.savedstate.SavedStateRegistryController
import androidx.savedstate.SavedStateRegistryOwner
import androidx.savedstate.setViewTreeSavedStateRegistryOwner
import com.eyerest.app.engine.*
import com.eyerest.app.ui.CoverScreen
import com.eyerest.app.ui.EyeRestTheme

/** The break screen over all apps (PRD 3.1). Main thread, except for the failsafe. */
class Cover(private val context: Context, private val skip: () -> Unit, private val snooze: () -> Unit, private val onStuck: () -> Unit) {
    private val windows = context.getSystemService(WindowManager::class.java)
    private val main = Handler(Looper.getMainLooper())
    private val failsafe = Handler(HandlerThread("Recenter failsafe").apply { start() }.looper)
    private var window: Window? = null
    private var current by mutableStateOf<ActiveBreak?>(null)

    val isShown get() = window != null
    var type = BreakType.EYE
        private set

    fun show(shown: ActiveBreak, theme: ColorTheme, lowPercent: Int?) {
        close()
        type = shown.type
        current = shown
        if (!Settings.canDrawOverlays(context)) return
        val view = Window(context)
        val content = ComposeView(context)
        content.setContent {
            EyeRestTheme(theme) { current?.let { CoverScreen(it, lowPercent, skip, snooze) } }
        }
        view.addView(content)
        view.open()
        var flags = WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN or WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS
        // During the longer breaks the screen may go off by itself; that rest still counts.
        if (shown.type == BreakType.EYE) flags = flags or WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON
        val params = WindowManager.LayoutParams(WindowManager.LayoutParams.MATCH_PARENT, WindowManager.LayoutParams.MATCH_PARENT,
            WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY, flags, PixelFormat.OPAQUE)
        // The status bar stays visible: hiding it makes Android put its "Viewing full screen" hint over the cover.
        params.title = "Recenter break"
        if (Build.VERSION.SDK_INT >= 30) {
            params.layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_ALWAYS
            params.fitInsetsTypes = 0
        } else if (Build.VERSION.SDK_INT >= 28) {
            params.layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES
        }
        try {
            windows.addView(view, params)
        } catch (e: RuntimeException) {
            Log.e("Recenter", "cover", e)
            view.shut()
            return
        }
        window = view
        arm(shown.remaining + MARGIN)
    }

    fun update(shown: ActiveBreak) {
        current = shown
    }

    fun close() {
        failsafe.removeCallbacksAndMessages(null)
        main.removeCallbacks(giveUp)
        window?.let {
            window = null
            windows.removeViewImmediate(it)
            it.shut()
        }
    }

    private val giveUp = Runnable {
        if (window == null) return@Runnable
        close()
        onStuck()
    }

    /** Runs on its own thread. If the main thread no longer answers, ending the app is what frees the screen;
     *  Android removes the cover with it and starts the service again. */
    private fun arm(after: Long) {
        failsafe.postDelayed({
            main.postAtFrontOfQueue(giveUp)
            failsafe.postDelayed({ Process.killProcess(Process.myPid()) }, MARGIN)
        }, after)
    }

    /** Compose needs an owner for its life cycle; an activity would be one, a bare window is not. */
    private class Window(context: Context) : FrameLayout(context), SavedStateRegistryOwner {
        private val registry = LifecycleRegistry(this)
        private val saved = SavedStateRegistryController.create(this)
        override val lifecycle: Lifecycle get() = registry
        override val savedStateRegistry get() = saved.savedStateRegistry

        fun open() {
            setViewTreeLifecycleOwner(this)
            setViewTreeSavedStateRegistryOwner(this)
            saved.performRestore(Bundle())
            registry.currentState = Lifecycle.State.RESUMED
        }

        fun shut() {
            registry.currentState = Lifecycle.State.DESTROYED
        }

        // Back must neither close the cover nor reach the app below.
        override fun dispatchKeyEvent(event: KeyEvent) = event.keyCode == KeyEvent.KEYCODE_BACK || super.dispatchKeyEvent(event)
    }

    private companion object { const val MARGIN = 5 * SECOND }
}
