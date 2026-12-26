package com.eyerest.app.engine

import java.time.LocalDate
import java.time.OffsetDateTime
import kotlin.math.roundToInt

/** Ordered by size: a larger value covers every smaller one (T3, T4). Lengths of time are milliseconds throughout. */
enum class BreakType { EYE, MOVE, LONG }
enum class BreakOutcome { FULL, PARTIAL, SKIPPED }
enum class BreakSource { SCHEDULED, MANUAL, AWAY }
enum class PauseKind { MINUTES30, HOUR1, HOURS2, REST_OF_TODAY, UNTIL_RESUMED }
enum class ColorTheme { VIOLET, OCEAN, FOREST, ROSE, AMBER, GRAPHITE }

const val SECOND = 1000L
const val MINUTE = 60 * SECOND

data class TypeSettings(val enabled: Boolean, val intervalSeconds: Int, val lengthSeconds: Int) {
    val interval get() = intervalSeconds * SECOND
    val length get() = lengthSeconds * SECOND
}

data class Settings(
    val eye: TypeSettings = TypeSettings(true, 20 * 60, 50),
    val move: TypeSettings = TypeSettings(true, 60 * 60, 5 * 60),
    val long: TypeSettings = TypeSettings(true, 150 * 60, 15 * 60),
    val startWithPhone: Boolean = true,
    val lockCountsAsBreak: Boolean = true,
    val chimeEnabled: Boolean = true,
    val waitWhileTyping: Boolean = true,
    val pauseMedia: Boolean = true,
    val theme: ColorTheme = ColorTheme.VIOLET,
    val holdDuringCalls: Boolean = true,
    val holdDuringRecording: Boolean = true,
    val holdInFullScreen: Boolean = true,
    /** Package names. Breaks also wait while one of these apps is on screen. */
    val holdForApps: Set<String> = emptySet(),
) {
    fun of(type: BreakType) = when (type) {
        BreakType.EYE -> eye
        BreakType.MOVE -> move
        BreakType.LONG -> long
    }

    fun with(type: BreakType, value: TypeSettings) = when (type) {
        BreakType.EYE -> copy(eye = value)
        BreakType.MOVE -> copy(move = value)
        BreakType.LONG -> copy(long = value)
    }

    /** User-facing problems; empty when valid. Types that are off are checked too. */
    fun validate(): List<String> = buildList {
        fun range(name: String, value: Int, min: Int, max: Int, allowed: String = TimeText.range(min * SECOND, max * SECOND)) {
            if (value !in min..max) add("$name must be $allowed.")
        }
        range("Eye break interval", eye.intervalSeconds, 60, 120 * 60)
        range("Eye break length", eye.lengthSeconds, 10, 300, "10 to 300 seconds")
        range("Move break interval", move.intervalSeconds, 10 * 60, 240 * 60)
        range("Move break length", move.lengthSeconds, 60, 30 * 60, "1 to 30 minutes")
        range("Long break interval", long.intervalSeconds, 30 * 60, 480 * 60)
        range("Long break length", long.lengthSeconds, 5 * 60, 60 * 60)
        if (eye.lengthSeconds >= move.lengthSeconds) add("The eye break must be shorter than the move break.")
        if (move.lengthSeconds >= long.lengthSeconds) add("The move break must be shorter than the long break.")
    }
}

/** One line of events.jsonl. */
sealed interface HistoryEvent { val at: OffsetDateTime }

/** at = when the break ended. elapsedSeconds = real time rested (for AWAY, the whole absence). */
data class BreakRecord(
    override val at: OffsetDateTime, val type: BreakType, val outcome: BreakOutcome, val source: BreakSource,
    val elapsedSeconds: Int, val lengthSeconds: Int,
) : HistoryEvent

data class SnoozeRecord(override val at: OffsetDateTime, val type: BreakType) : HistoryEvent

/** Active screen time that ended at [at]; at least one per 60 active seconds. */
data class ActiveRecord(override val at: OffsetDateTime, val seconds: Int) : HistoryEvent

/** until == null means until resumed. */
data class PauseState(val until: OffsetDateTime?)

data class EngineState(
    val activeSeconds: Map<BreakType, Double>, val pauses: Map<BreakType, PauseState>, val lastHeartbeat: OffsetDateTime?,
)

data class ActiveBreak(val type: BreakType, val source: BreakSource, val elapsed: Long, val length: Long) {
    val remaining get() = (length - elapsed).coerceAtLeast(0)
    val skipCountsAsPartial get() = elapsed * 2 >= length
}

/** remaining == null when the type is off or paused. */
data class TypeStatus(val type: BreakType, val enabled: Boolean, val pause: PauseState?, val remaining: Long?)

data class NextBreak(val type: BreakType, val inMs: Long)

data class Snapshot(
    val types: List<TypeStatus>,
    val next: NextBreak?,          // really shown next, after T3 merging
    val current: ActiveBreak?,
    val snoozed: NextBreak?,
    val held: Boolean = false,     // T12: due breaks wait
    val typing: Boolean = false,   // T13: a due break waits for the typing to stop
)

data class TypeCounts(val full: Int, val partial: Int, val skipped: Int) {
    val taken get() = full + partial
    val offered get() = taken + skipped
    val percent get() = Adherence.percent(taken, offered)
    val low get() = Adherence.isLow(taken, offered)
    operator fun plus(o: TypeCounts) = TypeCounts(full + o.full, partial + o.partial, skipped + o.skipped)
}

/** T14: when too few breaks are taken, the app warns and Skip has to be held. */
object Adherence {
    const val GOAL = 60
    private const val MINIMUM_OFFERED = 5
    fun percent(taken: Int, offered: Int): Int? = if (offered == 0) null else (100.0 * taken / offered).roundToInt()
    fun isLow(taken: Int, offered: Int) = offered >= MINIMUM_OFFERED && percent(taken, offered)!! < GOAL
}

enum class StatsRange { TODAY, WEEK, MONTH1, MONTHS3, MONTHS6, YEAR, ALL }

/** A day, week, month or year, both dates included. */
data class RangeBar(val from: LocalDate, val to: LocalDate, val taken: Int, val offered: Int, val screenTime: Long) {
    val percent get() = Adherence.percent(taken, offered)
    val low get() = Adherence.isLow(taken, offered)
}

data class RangeStats(
    val range: StatsRange, val eye: TypeCounts, val move: TypeCounts, val long: TypeCounts,
    val averageDailyScreenTime: Long, val bars: List<RangeBar>,
) {
    val all get() = eye + move + long
}

data class TodayStats(
    val screenTime: Long, val eye: TypeCounts, val move: TypeCounts, val long: TypeCounts, val snoozed: Int,
    val longestStretch: Long, val sinceStoodUp: Long?, val streakDays: Int, val attention: List<String>,
    /** T14: the percentage of the last 7 days when it is too low, otherwise null. */
    val lowPercent: Int?,
) {
    val all get() = eye + move + long
}
