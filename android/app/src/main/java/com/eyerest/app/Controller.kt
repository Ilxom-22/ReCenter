package com.eyerest.app

import android.app.KeyguardManager
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.os.Handler
import android.os.Looper
import android.os.PowerManager
import android.os.SystemClock
import android.util.Log
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import com.eyerest.app.engine.*
import java.io.File
import java.io.IOException
import java.time.OffsetDateTime
import java.time.ZoneId

/** Connects the engine to storage, the cover, detection and the screens. Main thread only. */
class Controller(private val context: Context) {
    private val store = Store(File(context.filesDir, "data"))
    private val history = ArrayList<HistoryEvent>()
    private val unwritten = ArrayDeque<HistoryEvent>()
    private val handler = Handler(Looper.getMainLooper())
    private val power = context.getSystemService(PowerManager::class.java)
    private val keyguard = context.getSystemService(KeyguardManager::class.java)
    private val senses = Senses(context)
    private val chime = Chime()
    private val media = MediaPause(context)
    private val cover = Cover(context, ::skip, ::snooze, ::onStuck)
    private val engine: BreakEngine

    var settings by mutableStateOf(store.loadSettings())
        private set
    var snapshot by mutableStateOf(Snapshot(emptyList(), null, null, null))
        private set
    var busy by mutableStateOf<Busy?>(null)
        private set
    /** Goes up whenever the statistics have changed. */
    var statsVersion by mutableIntStateOf(0)
        private set

    var onChanged: () -> Unit = {}

    private var running = false
    private var awaySince: Long? = null
    private var lastBeat = 0L
    private var savedAt = 0L
    private var lowPercent: Int? = null
    private var mediaWaitsForTouch = false
    private var wakeLock: PowerManager.WakeLock? = null

    init {
        store.loadHistory().forEach(::addToHistory)
        engine = BreakEngine(settings, store.loadState(), now())
        engine.onStarted = ::onStarted
        engine.onClosed = ::onClosed
        engine.onRecorded = ::onRecorded
        senses.onTouch = {
            if (mediaWaitsForTouch) {
                mediaWaitsForTouch = false
                media.resume()
            }
        }
        snapshot = engine.snapshot()
    }

    fun now(): OffsetDateTime = OffsetDateTime.now()

    fun start() {
        if (running) return
        running = true
        val filter = IntentFilter().apply {
            addAction(Intent.ACTION_SCREEN_OFF)
            addAction(Intent.ACTION_SCREEN_ON)
            addAction(Intent.ACTION_USER_PRESENT)
        }
        context.registerReceiver(object : BroadcastReceiver() {
            override fun onReceive(context: Context, intent: Intent) = checkPresence()
        }, filter)
        lastBeat = SystemClock.elapsedRealtime()
        checkBusy() // before the first beat, or a break due at start would cover a call
        checkPresence()
        beat()
    }

    fun startBreak(type: BreakType) = act { engine.startBreak(type, now()) }
    fun startNext() = startBreak(engine.snapshot().next?.type ?: BreakType.EYE)
    fun pause(type: BreakType?, kind: PauseKind) = act { engine.pause(type, kind, now()) }
    fun resume(type: BreakType?) = act { engine.resume(type) }
    fun skip() = act { engine.skip(now()) }
    fun snooze() = act { engine.snooze(now()) }

    /** Returns why it was not saved; empty when it was. */
    fun apply(value: Settings): List<String> {
        val errors = value.validate()
        if (errors.isNotEmpty()) return errors
        try {
            store.saveSettings(value)
        } catch (e: IOException) {
            Log.e(TAG, "settings", e)
            return listOf("The settings could not be saved. Check that the phone's storage is not full.")
        }
        settings = value
        ReviveJob.schedule(context, value.startWithPhone)
        act {
            engine.updateSettings(value)
            checkBusy()
        }
        return emptyList()
    }

    fun deleteHistory(): Boolean {
        if (!io { store.deleteHistory() }) return false
        history.clear()
        unwritten.clear()
        statsVersion++
        lowPercent = null
        return true
    }

    fun today() = Stats.today(history, settings, now(), ZoneId.systemDefault())
    fun range(range: StatsRange) = Stats.range(history, range, now(), ZoneId.systemDefault())

    private fun act(action: () -> Unit) {
        action()
        save()
        publish()
    }

    /** Once a second while the user is there; nothing runs while the screen is off. */
    private fun beat() {
        handler.removeCallbacks(::beat)
        if (awaySince != null) return
        val time = SystemClock.elapsedRealtime()
        val delta = time - lastBeat
        lastBeat = time
        if (delta > FROZEN_AFTER) {
            // Android froze the app without telling it: nobody can have seen a break meanwhile.
            engine.returnFromAway(delta, now())
        } else {
            val next = engine.snapshot().next
            if (time - busyCheckedAt >= BUSY_EVERY || cover.isShown || next != null && next.inMs <= delta + SECOND) checkBusy()
            engine.setTyping(settings.waitWhileTyping && senses.keyboard)
            engine.tick(delta, now())
        }
        if (time - savedAt >= SAVE_EVERY) save()
        publish()
        handler.postDelayed(::beat, SECOND)
    }

    private var busyCheckedAt = 0L

    private fun checkBusy() {
        busyCheckedAt = SystemClock.elapsedRealtime()
        busy = senses.check(settings, cover.isShown)
        engine.setBusy(busy != null)
    }

    /** Screen off counts like the desktop's sleep; the lock screen like its lock, if the user wants that. */
    private fun checkPresence() {
        val away = !power.isInteractive || settings.lockCountsAsBreak && keyguard.isKeyguardLocked
        val since = awaySince
        if (away && since == null) {
            awaySince = SystemClock.elapsedRealtime()
            handler.removeCallbacks(::beat)
            cover.close()
            chimeLater()
            save()
        } else if (!away && since != null) {
            awaySince = null
            stopWaiting()
            lastBeat = SystemClock.elapsedRealtime()
            act { engine.returnFromAway(lastBeat - since, now()) }
            mediaWaitsForTouch = false
            media.resume()
            beat()
        }
    }

    /** The phone was put down during a break: still say when it is over. */
    private fun chimeLater() {
        val left = engine.snapshot().current?.remaining ?: return
        if (!settings.chimeEnabled || snapshot.held) return
        wakeLock = power.newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "eyerest:break").apply { acquire(left + 3 * SECOND) }
        handler.postDelayed(breakOver, left)
    }

    private val breakOver = Runnable { chime.play() }

    private fun stopWaiting() {
        handler.removeCallbacks(breakOver)
        wakeLock?.let { if (it.isHeld) it.release() }
        wakeLock = null
    }

    private fun onStarted(current: ActiveBreak) {
        val held = engine.snapshot().held
        cover.show(current, settings.theme, lowPercent)
        if (held) return // the user started it during a call
        if (settings.chimeEnabled) chime.play()
        mediaWaitsForTouch = false
        if (settings.pauseMedia) media.pause()
    }

    private fun onClosed(completed: Boolean) {
        val type = cover.type
        cover.close()
        // After a finished move or long break the user may still be away; wait until they touch the screen.
        if (completed && type != BreakType.EYE) mediaWaitsForTouch = true else media.resume()
        if (completed && settings.chimeEnabled && !engine.snapshot().held) chime.play()
    }

    private fun onRecorded(e: HistoryEvent) {
        addToHistory(e)
        if (e is BreakRecord) lowPercent = today().lowPercent
        statsVersion++
        unwritten += e
        while (unwritten.isNotEmpty() && io { store.append(unwritten.first()) }) unwritten.removeFirst()
    }

    /** Joins neighbouring active spans of one day, so memory and statistics stay small over years. */
    private fun addToHistory(e: HistoryEvent) {
        val last = history.lastOrNull()
        if (e is ActiveRecord && last is ActiveRecord && last.at.toLocalDate() == e.at.toLocalDate()) {
            val gap = java.time.Duration.between(last.at, e.at).toMillis() - e.seconds * SECOND
            if (gap in -5 * SECOND..5 * SECOND) { // a longer gap means the app was not running
                history[history.lastIndex] = e.copy(seconds = e.seconds + last.seconds)
                return
            }
        }
        history += e
    }

    /** The cover had to be taken away by force: end the break, so nobody is credited for one they did not see. */
    private fun onStuck() {
        if (engine.snapshot().current != null) skip()
    }

    private fun publish() {
        snapshot = engine.snapshot()
        snapshot.current?.let(cover::update)
        onChanged()
    }

    /** Not while away: the time saved when the absence began must stay (T8). */
    private fun save() {
        savedAt = SystemClock.elapsedRealtime()
        if (awaySince == null || awaySince == savedAt || SystemClock.elapsedRealtime() - awaySince!! < SECOND) io { store.saveState(engine.exportState(now())) }
    }

    private fun io(action: () -> Unit) = try {
        action()
        true
    } catch (e: IOException) {
        Log.e(TAG, "storage", e)
        false
    }

    fun refreshLow() {
        lowPercent = today().lowPercent
    }

    private companion object {
        const val TAG = "Recenter"
        const val SAVE_EVERY = 30 * SECOND
        const val BUSY_EVERY = 3 * SECOND
        const val FROZEN_AFTER = 10 * SECOND
    }
}
