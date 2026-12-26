package com.eyerest.app

import com.eyerest.app.engine.*
import java.time.LocalDate
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.time.format.FormatStyle
import java.time.temporal.ChronoUnit
import java.util.Locale

/** The app's wording, the same as on the desktop. */
object Texts {
    fun name(type: BreakType) = when (type) {
        BreakType.EYE -> "Eye"
        BreakType.MOVE -> "Move"
        BreakType.LONG -> "Long"
    }

    fun guidance(type: BreakType) = when (type) {
        BreakType.EYE -> "Look at something 20 ft (6 m) away."
        BreakType.MOVE -> "Stand, stretch or walk."
        BreakType.LONG -> "Put the phone down and leave the screen."
    }

    fun coverGuidance(type: BreakType) = when (type) {
        BreakType.EYE -> "Look at something at least 6 metres (20 feet) away"
        BreakType.MOVE -> "Stand up, stretch or walk around"
        BreakType.LONG -> "Put the phone down for a while"
    }

    fun skip(partial: Boolean, hold: Boolean) = (if (hold) "Hold to skip" else "Skip") + if (partial) " (counts as partial)" else ""

    fun lowWarning(percent: Int) = "You took only $percent% of your breaks in the last 7 days. Your eyes and back need this one."

    /** Why breaks are held back (T12). null = it has just ended. */
    fun hold(busy: Busy?) = if (busy == null) "Smart mode: you seem to be done. Breaks come back within 30 seconds." else {
        val why = when (busy) {
            Busy.PHONE -> "you are on the phone"
            Busy.CALL -> "you are in a call or meeting"
            Busy.MICROPHONE -> "an app is using the microphone"
            Busy.CAMERA -> "an app is using the camera"
            Busy.RECORDING -> "the screen is being recorded, cast or shown on another display"
            Busy.CHOSEN_APP -> "you are using one of your chosen apps"
            Busy.FULL_SCREEN -> "an app is full screen"
        }
        "Smart mode: $why. Time still counts, and breaks wait until you are done."
    }

    fun paused(pause: PauseState): String {
        val until = pause.until?.atZoneSameInstant(ZoneId.systemDefault()) ?: return "until resumed"
        if (until.hour == 0 && until.minute == 0) return "for the rest of today"
        return "until " + until.format(DateTimeFormatter.ofLocalizedTime(FormatStyle.SHORT))
    }

    fun pauseKind(kind: PauseKind) = when (kind) {
        PauseKind.MINUTES30 -> TimeText.duration(30 * MINUTE)
        PauseKind.HOUR1 -> TimeText.duration(60 * MINUTE)
        PauseKind.HOURS2 -> TimeText.duration(120 * MINUTE)
        PauseKind.REST_OF_TODAY -> "Rest of today"
        PauseKind.UNTIL_RESUMED -> "Until resumed"
    }

    fun range(range: StatsRange) = when (range) {
        StatsRange.TODAY -> "Today"
        StatsRange.WEEK -> "7 days"
        StatsRange.MONTH1 -> "1 month"
        StatsRange.MONTHS3 -> "3 months"
        StatsRange.MONTHS6 -> "6 months"
        StatsRange.YEAR -> "1 year"
        StatsRange.ALL -> "All time"
    }

    private fun LocalDate.text(pattern: String) = format(DateTimeFormatter.ofPattern(pattern, Locale.ENGLISH))

    fun dates(from: LocalDate, to: LocalDate) = if (from == to) from.text("EEE d MMM yyyy")
        else from.text(if (from.year == to.year) "d MMM" else "d MMM yyyy") + " to " + to.text("d MMM yyyy")

    /** Under a bar: the day, or where its week, month or year begins. */
    fun barLabel(bar: RangeBar, all: List<RangeBar>): String {
        val span = ChronoUnit.DAYS.between(all.first().from, all.last().to) + 1
        if (span <= 7 && bar === all.last()) return "Today"
        return bar.from.text(if (span <= 7) "EEE" else if (span <= 190) "d MMM" else if (span <= 3 * 366) "MMM" else "yyyy")
    }

    /** The permanent notification: changes once a minute at most, so it costs nothing to keep. */
    fun notification(s: Snapshot): String {
        s.current?.let { return "${name(it.type)} break in progress" }
        val due = s.snoozed ?: s.next
        if (s.held && due != null) return if (due.inMs > 0) "Smart mode: breaks on hold, next one due ${wait(due.inMs)}" else "Smart mode: a break is waiting"
        if (s.typing) return "A break starts when you stop typing"
        s.snoozed?.let { return "${name(it.type)} break snoozed, returns ${wait(it.inMs)}" }
        val enabled = s.types.filter { it.enabled }
        if (enabled.isEmpty()) return "All breaks are off"
        val paused = enabled.filter { it.pause != null }
        if (paused.size == enabled.size) return "Breaks paused " + paused(paused.first().pause!!)
        val next = s.next ?: return "No break scheduled"
        return "${name(next.type)} break ${wait(next.inMs)}" + if (paused.isNotEmpty()) " (some paused)" else ""
    }

    // Minutes round up under an hour; from an hour on, the seconds are cut off (PRD section 3).
    private fun wait(ms: Long) = if (ms < MINUTE) "in less than 1 min"
        else "in " + TimeText.duration(if (ms < 60 * MINUTE) (ms + MINUTE - 1) / MINUTE * MINUTE else ms)
}
