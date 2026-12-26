package com.eyerest.app

import android.annotation.SuppressLint
import android.content.Context
import android.graphics.PixelFormat
import android.hardware.camera2.CameraManager
import android.hardware.display.DisplayManager
import android.media.AudioManager
import android.media.MediaRecorder
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.provider.Settings as SystemSettings
import android.view.MotionEvent
import android.view.View
import android.view.WindowInsets
import android.view.WindowManager
import com.eyerest.app.engine.Settings
import java.util.function.Consumer

enum class Busy { PHONE, CALL, MICROPHONE, CAMERA, RECORDING, CHOSEN_APP, FULL_SCREEN }

/** Smart mode's senses and the typing check (T12, T13). Android only tells that something is in use, never what is said or shown. */
class Senses(private val context: Context) {
    private val audio = context.getSystemService(AudioManager::class.java)
    private val displays = context.getSystemService(DisplayManager::class.java)
    private val windows = context.getSystemService(WindowManager::class.java)
    private val camerasInUse = HashSet<String>()
    private var recorded = false
    private val apps = AppWatch(context)
    private var fullScreen = false
    private var shownApps = emptySet<String>()
    private var probe: Probe? = null

    /** The on-screen keyboard is open. */
    var keyboard = false
        private set

    /** The user touched the screen anywhere. */
    var onTouch: () -> Unit = {}

    init {
        context.getSystemService(CameraManager::class.java).registerAvailabilityCallback(object : CameraManager.AvailabilityCallback() {
            override fun onCameraAvailable(id: String) { camerasInUse -= id }
            override fun onCameraUnavailable(id: String) { camerasInUse += id }
        }, Handler(Looper.getMainLooper()))
        if (Build.VERSION.SDK_INT >= 35) {
            val changed = Consumer<Int> { recorded = it == WindowManager.SCREEN_RECORDING_STATE_VISIBLE }
            changed.accept(windows.addScreenRecordingCallback(context.mainExecutor, changed))
        }
    }

    /** coverShown: our own cover is full screen too, so the last answers about the screen are kept meanwhile. */
    fun check(settings: Settings, coverShown: Boolean): Busy? {
        attachProbe()
        if (!coverShown) {
            fullScreen = probe?.barsHidden == true
            shownApps = if (settings.holdForApps.isEmpty()) emptySet() else apps.onScreen()
        }
        if (settings.holdDuringCalls) {
            when (audio.mode) {
                AudioManager.MODE_IN_CALL, AudioManager.MODE_RINGTONE -> return Busy.PHONE
                AudioManager.MODE_IN_COMMUNICATION -> return Busy.CALL
            }
            if (audio.activeRecordingConfigurations.any { it.clientAudioSource != MediaRecorder.AudioSource.VOICE_RECOGNITION }) return Busy.MICROPHONE
            if (camerasInUse.isNotEmpty()) return Busy.CAMERA
        }
        if (settings.holdDuringRecording && (recorded || displays.getDisplays(DisplayManager.DISPLAY_CATEGORY_PRESENTATION).isNotEmpty())) return Busy.RECORDING
        if (settings.holdForApps.any { it in shownApps }) return Busy.CHOSEN_APP
        return if (settings.holdInFullScreen && fullScreen) Busy.FULL_SCREEN else null
    }

    private fun attachProbe() {
        if (probe != null || !SystemSettings.canDrawOverlays(context)) return
        val view = Probe(context)
        val flags = WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE or
            WindowManager.LayoutParams.FLAG_NOT_TOUCH_MODAL or WindowManager.LayoutParams.FLAG_WATCH_OUTSIDE_TOUCH or
            WindowManager.LayoutParams.FLAG_ALT_FOCUSABLE_IM or WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN
        val params = WindowManager.LayoutParams(1, WindowManager.LayoutParams.MATCH_PARENT, WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY, flags, PixelFormat.TRANSPARENT)
        params.gravity = android.view.Gravity.START or android.view.Gravity.TOP
        params.title = "Recenter probe"
        @Suppress("DEPRECATION")
        params.softInputMode = WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE
        if (Build.VERSION.SDK_INT >= 30) params.fitInsetsTypes = 0
        try {
            windows.addView(view, params)
            probe = view
        } catch (_: RuntimeException) {
            // The permission was taken away a moment ago.
        }
    }

    /** An invisible line, one pixel wide, that Android tells about the system bars and the keyboard. */
    @SuppressLint("ViewConstructor")
    private inner class Probe(context: Context) : View(context) {
        var barsHidden = false

        override fun onApplyWindowInsets(insets: WindowInsets): WindowInsets {
            if (Build.VERSION.SDK_INT >= 30) {
                barsHidden = !insets.isVisible(WindowInsets.Type.statusBars())
                keyboard = insets.isVisible(WindowInsets.Type.ime())
            } else {
                @Suppress("DEPRECATION")
                barsHidden = insets.systemWindowInsetTop == 0
                @Suppress("DEPRECATION")
                keyboard = insets.systemWindowInsetBottom > 150 * resources.displayMetrics.density
            }
            return insets
        }

        @SuppressLint("ClickableViewAccessibility")
        override fun onTouchEvent(event: MotionEvent): Boolean {
            if (event.actionMasked == MotionEvent.ACTION_OUTSIDE) onTouch()
            return false
        }
    }
}
