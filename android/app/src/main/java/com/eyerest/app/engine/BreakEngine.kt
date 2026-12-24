package com.eyerest.app.engine

import java.time.Duration
import java.time.LocalTime
import java.time.OffsetDateTime

/**
 * PRD section 2, the same machine as the desktop's BreakEngine.cs; both must pass spec/scenarios.
 * Single-threaded. Never reads a clock: elapsed time arrives as deltas, wall time only as timestamps.
 */
class BreakEngine(private var settings: Settings, saved: EngineState?, now: OffsetDateTime) {
    private data class Shown(val type: BreakType, val source: BreakSource, val elapsed: Long, val length: Long)
    private data class Snoozed(val type: BreakType, val source: BreakSource, val remaining: Long)

    private val counters = BreakType.entries.associateWithTo(mutableMapOf()) { 0L }
    private val pauses = mutableMapOf<BreakType, PauseState>()
    private var current: Shown? = null
    private var snooze: Snoozed? = null
    private var busy = false
    private var calm = 0L       // time left before held breaks may appear again
    private var typing = false
    private var typedOver = 0L  // how long a due break has waited for the typing to stop
    private var unrecorded = 0L // active time not yet written as an ActiveRecord

    var onStarted: (ActiveBreak) -> Unit = {}
    /** True only when the countdown reached zero. */
    var onClosed: (Boolean) -> Unit = {}
    var onRecorded: (HistoryEvent) -> Unit = {}

    init {
        if (saved != null) {
            for ((type, seconds) in saved.activeSeconds) counters[type] = (seconds * SECOND).toLong().coerceAtLeast(0)
            pauses.putAll(saved.pauses)
            expirePauses(now)
            // T8: the gap resets counters like an absence, but is not recorded.
            saved.lastHeartbeat?.let { last ->
                classify(Duration.between(last, now).toMillis().coerceAtLeast(0), settings)?.let { resetCovered(it.first) }
            }
        }
    }

    /** Any size works: a large delta behaves like many small ones. */
    fun tick(delta: Long, now: OffsetDateTime) {
        var remaining = delta.coerceAtLeast(0)
        while (true) {
            val wall = now.minusMs(remaining)
            expirePauses(wall)
            showIfDue(wall)
            if (remaining == 0L) return
            val step = stepLength(wall, remaining)
            remaining -= step
            advance(step, now.minusMs(remaining))
        }
    }

    fun startBreak(type: BreakType, now: OffsetDateTime) {
        if (current != null) return
        snooze = null
        show(type, BreakSource.MANUAL, now)
    }

    fun skip(now: OffsetDateTime) {
        val shown = current ?: return
        val partial = shown.elapsed * 2 >= shown.length
        if (partial) {
            resetCovered(shown.type)
        } else {
            for (type in BreakType.entries.filter(::isDue)) counters[type] = 0
            counters[shown.type] = 0
        }
        current = null
        onClosed(false)
        record(shown, if (partial) BreakOutcome.PARTIAL else BreakOutcome.SKIPPED, now)
    }

    fun snooze(now: OffsetDateTime) {
        val shown = current ?: return
        current = null
        // A scheduled break whose type was turned off while on screen must not come back.
        if (shown.source == BreakSource.MANUAL || settings.of(shown.type).enabled) {
            snooze = Snoozed(shown.type, shown.source, SNOOZE)
        }
        onClosed(false)
        onRecorded(SnoozeRecord(now, shown.type))
    }

    /** type == null means all types. */
    fun pause(type: BreakType?, kind: PauseKind, now: OffsetDateTime) {
        val until = when (kind) {
            PauseKind.MINUTES30 -> now.plusMinutes(30)
            PauseKind.HOUR1 -> now.plusHours(1)
            PauseKind.HOURS2 -> now.plusHours(2)
            PauseKind.REST_OF_TODAY -> OffsetDateTime.of(now.toLocalDate().plusDays(1), LocalTime.MIDNIGHT, now.offset)
            PauseKind.UNTIL_RESUMED -> null
        }
        for (t in selected(type)) pauses[t] = PauseState(until)
        snooze?.let { if (it.source != BreakSource.MANUAL && covers(type, it.type)) snooze = null }
        current?.let {
            if (it.source != BreakSource.MANUAL && covers(type, it.type)) {
                current = null
                onClosed(false)
            }
        }
    }

    fun resume(type: BreakType?) = selected(type).forEach(pauses::remove)

    /** T12. While busy, time counts but only manual breaks are shown. */
    fun setBusy(value: Boolean) {
        if (value == busy) return
        busy = value
        calm = if (value) 0 else CALM
        // The break stays due, so it comes back afterwards. A manual one was asked for and stays.
        if (value && current != null && current!!.source != BreakSource.MANUAL) {
            current = null
            onClosed(false)
        }
    }

    /** T13. While typing, a due break waits, but not for long. */
    fun setTyping(value: Boolean) {
        typing = value
    }

    /** T7. Once per absence, with its whole length; no tick covers it. */
    fun returnFromAway(length: Long, now: OffsetDateTime) {
        var away = length.coerceAtLeast(0)
        calm = (calm - away).coerceAtLeast(0)
        flushActive(now.minusMs(away))
        val closed = current
        if (closed != null) {
            away += closed.elapsed
            current = null
        }
        val credit = classify(away, settings)
        if (credit != null) {
            resetCovered(credit.first)
            snooze?.let { if (credit.first >= it.type) snooze = null }
        }
        if (closed != null) onClosed(false)
        if (credit != null) {
            val (type, outcome) = credit
            onRecorded(BreakRecord(now, type, outcome, BreakSource.AWAY, seconds(away), settings.of(type).lengthSeconds))
        }
    }

    /** The caller guarantees that value.validate() is empty. */
    fun updateSettings(value: Settings) {
        snooze?.let { if (settings.of(it.type).enabled && !value.of(it.type).enabled) snooze = null }
        // A type that is switched on again starts afresh.
        for (type in BreakType.entries) if (value.of(type).enabled && !settings.of(type).enabled) counters[type] = 0
        settings = value
    }

    fun snapshot() = Snapshot(
        BreakType.entries.map { TypeStatus(it, settings.of(it).enabled, pauses[it], if (isCounting(it)) timeLeft(it) else null) },
        predictNext(), current?.let(::describe), snooze?.let { NextBreak(it.type, it.remaining) }, isHeld, waitsForTyping,
    )

    fun exportState(now: OffsetDateTime): EngineState {
        flushActive(now)
        return EngineState(counters.mapValues { it.value / 1000.0 }, pauses.toMap(), now)
    }

    /** Time to the next transition, at most [limit]. */
    private fun stepLength(wall: OffsetDateTime, limit: Long): Long {
        var step = limit
        fun consider(candidate: Long) {
            if (candidate in 1 until step) step = candidate
        }
        for (pause in pauses.values) pause.until?.let { consider(Duration.between(wall, it).toMillis()) }
        consider(calm)
        val shown = current
        if (shown != null) {
            consider(shown.length - shown.elapsed)
        } else {
            if (waitsForTyping) consider(TYPING_LIMIT - typedOver)
            consider(CHUNK - unrecorded)
            snooze?.let { consider(it.remaining) }
            BreakType.entries.filter(::isCounting).forEach { consider(timeLeft(it)) }
        }
        return step
    }

    private fun advance(step: Long, wall: OffsetDateTime) {
        typedOver = if (waitsForTyping) typedOver + step else 0
        calm = (calm - step).coerceAtLeast(0)
        current?.let {
            val shown = it.copy(elapsed = it.elapsed + step)
            current = shown
            if (shown.elapsed >= shown.length) finish(shown, wall)
            return
        }
        for (type in BreakType.entries.filter(::isCounting)) counters[type] = counters.getValue(type) + step
        snooze = snooze?.let { it.copy(remaining = (it.remaining - step).coerceAtLeast(0)) }
        unrecorded += step
        if (unrecorded >= CHUNK) flushActive(wall)
    }

    private fun finish(shown: Shown, wall: OffsetDateTime) {
        current = null
        resetCovered(shown.type)
        onClosed(true)
        record(shown, BreakOutcome.FULL, wall)
    }

    private fun showIfDue(wall: OffsetDateTime) {
        if (current != null || isHeld || waitsForTyping) return
        val waiting = snooze
        if (waiting != null) {
            if (waiting.remaining > 0) return
            val largest = BreakType.entries.filter { it == waiting.type || isDue(it) }.max()
            snooze = null
            show(largest, if (largest == waiting.type) waiting.source else BreakSource.SCHEDULED, wall)
            return
        }
        predictNext()?.let { if (it.inMs == 0L) show(it.type, BreakSource.SCHEDULED, wall) }
    }

    /** The break that will appear next and the active time until then (T3 and snooze included). */
    private fun predictNext(): NextBreak? {
        if (current != null) return null
        val counting = BreakType.entries.filter(::isCounting)
        snooze?.let { s -> return NextBreak((counting.filter { timeLeft(it) <= s.remaining } + s.type).max(), s.remaining) }
        if (counting.isEmpty()) return null
        var at = counting.minOf(::timeLeft)
        while (true) {
            val largest = counting.filter { timeLeft(it) <= at }.max()
            val soon = counting.filter { it > largest && timeLeft(it) - at <= MERGE }
            if (soon.isEmpty()) return NextBreak(largest, at)
            at = soon.minOf(::timeLeft)
        }
    }

    private fun show(type: BreakType, source: BreakSource, wall: OffsetDateTime) {
        flushActive(wall)
        typedOver = 0
        val shown = Shown(type, source, 0, settings.of(type).length)
        current = shown
        onStarted(describe(shown))
    }

    private fun record(shown: Shown, outcome: BreakOutcome, at: OffsetDateTime) =
        onRecorded(BreakRecord(at, shown.type, outcome, shown.source, seconds(shown.elapsed), seconds(shown.length)))

    private fun flushActive(at: OffsetDateTime) {
        val whole = seconds(unrecorded)
        if (whole == 0) return
        unrecorded -= whole * SECOND
        onRecorded(ActiveRecord(at, whole))
    }

    private fun expirePauses(wall: OffsetDateTime) {
        pauses.values.removeAll { it.until != null && !it.until.isAfter(wall) }
    }

    /** T4. */
    private fun resetCovered(taken: BreakType) = BreakType.entries.filter { it <= taken }.forEach { counters[it] = 0 }

    /** T13. Once the limit is reached the break appears anyway. */
    private val waitsForTyping get() = typing && !isHeld && typedOver < TYPING_LIMIT && predictNext()?.inMs == 0L
    private val isHeld get() = busy || calm > 0
    private fun isCounting(type: BreakType) = settings.of(type).enabled && type !in pauses
    private fun isDue(type: BreakType) = isCounting(type) && timeLeft(type) == 0L
    private fun timeLeft(type: BreakType) = (settings.of(type).interval - counters.getValue(type)).coerceAtLeast(0)
    private fun describe(s: Shown) = ActiveBreak(s.type, s.source, s.elapsed, s.length)
    private fun selected(type: BreakType?) = if (type == null) BreakType.entries else listOf(type)
    private fun covers(selection: BreakType?, type: BreakType) = selection == null || selection == type
    private fun seconds(ms: Long) = (ms / SECOND).toInt()

    companion object {
        private const val SNOOZE = 5 * MINUTE
        private const val MERGE = 2 * MINUTE
        private const val CALM = 30 * SECOND
        private const val TYPING_LIMIT = 60 * SECOND
        private const val CHUNK = 60 * SECOND

        private fun OffsetDateTime.minusMs(ms: Long) = minusNanos(ms * 1_000_000)

        /** T7: what an absence of this length is worth, or null for nothing. */
        fun classify(away: Long, settings: Settings): Pair<BreakType, BreakOutcome>? {
            for (type in BreakType.entries.reversed()) {
                val s = settings.of(type)
                if (s.enabled && away >= s.length) return type to BreakOutcome.FULL
            }
            return if (settings.eye.enabled && away * 2 >= settings.eye.length) BreakType.EYE to BreakOutcome.PARTIAL else null
        }
    }
}
