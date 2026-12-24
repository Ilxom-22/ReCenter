package com.eyerest.app.engine

import java.time.LocalDate
import java.time.OffsetDateTime
import java.time.ZoneId
import java.time.temporal.ChronoUnit

/** PRD 3.2, the same numbers as the desktop's StatsCalculator and RangeCalculator. Pure. */
object Stats {
    private const val STREAK_PERCENT = 70
    private const val RECENT_HOURS = 2L

    private class Day(var active: Long = 0, var taken: Int = 0, var offered: Int = 0)

    /** The local date of each event. Converting every one is slow, so the current day's limits are kept. */
    private class Dates(private val zone: ZoneId) {
        private var from = 0L
        private var to = 0L
        private var date = LocalDate.EPOCH
        fun of(at: OffsetDateTime): LocalDate {
            val second = at.toEpochSecond()
            if (second !in from until to) {
                date = at.atZoneSameInstant(zone).toLocalDate()
                from = date.atStartOfDay(zone).toEpochSecond()
                to = date.plusDays(1).atStartOfDay(zone).toEpochSecond()
            }
            return date
        }
    }

    private class Counts {
        private val n = Array(3) { IntArray(3) }
        fun add(r: BreakRecord) = n[r.type.ordinal][r.outcome.ordinal]++
        fun of(type: BreakType) = n[type.ordinal].let { TypeCounts(it[0], it[1], it[2]) }
    }

    fun today(history: List<HistoryEvent>, settings: Settings, now: OffsetDateTime, zone: ZoneId): TodayStats {
        val dates = Dates(zone)
        val today = Dates(zone).of(now)
        val recent = now.minusHours(RECENT_HOURS)
        val days = HashMap<LocalDate, Day>()
        val counts = Counts()
        var snoozed = 0
        var snoozedRecently = 0
        var stretch = 0L
        var longest = 0L
        var sinceStood = 0L
        var hasStood = false
        var lastEnd: OffsetDateTime? = null

        for (e in inOrder(history)) {
            val date = dates.of(e.at)
            val day = days.getOrPut(date) { Day() }
            val isToday = date == today
            // Nothing recorded for a move break's length: the app was off, so nobody sat there (T8).
            if (e !is SnoozeRecord && lastEnd != null && ChronoUnit.MILLIS.between(lastEnd, startOf(e)) >= settings.move.length) {
                sinceStood = 0
                stretch = 0
            }
            lastEnd = e.at
            when (e) {
                is ActiveRecord -> {
                    val ms = e.seconds.coerceAtLeast(0) * SECOND
                    day.active += ms
                    sinceStood += ms
                    if (isToday) {
                        stretch += ms
                        longest = maxOf(longest, stretch)
                    }
                }
                is BreakRecord -> {
                    val taken = e.outcome != BreakOutcome.SKIPPED
                    day.offered++
                    if (taken) day.taken++
                    if (taken && e.type != BreakType.EYE) {
                        hasStood = true
                        sinceStood = 0
                    }
                    if (isToday) {
                        counts.add(e)
                        if (taken) stretch = 0
                    }
                }
                is SnoozeRecord -> {
                    if (isToday) snoozed++
                    if (!e.at.isBefore(recent) && !e.at.isAfter(now)) snoozedRecently++
                }
            }
        }

        val screenTime = days[today]?.active ?: 0
        val since = if (hasStood) sinceStood else null
        val week = (0L..6L).mapNotNull { days[today.minusDays(it)] }
        val weekTaken = week.sumOf { it.taken }
        val weekOffered = week.sumOf { it.offered }
        val (eye, move, long) = BreakType.entries.map(counts::of)
        return TodayStats(
            screenTime, eye, move, long, snoozed, longest, since, streak(days, today),
            attention(settings, since ?: screenTime, longest, eye + move + long, snoozedRecently),
            if (Adherence.isLow(weekTaken, weekOffered)) Adherence.percent(weekTaken, weekOffered) else null,
        )
    }

    private fun startOf(e: HistoryEvent) = when (e) {
        is ActiveRecord -> e.at.minusSeconds(e.seconds.toLong())
        is BreakRecord -> e.at.minusSeconds(e.elapsedSeconds.toLong())
        is SnoozeRecord -> e.at
    }

    private fun inOrder(history: List<HistoryEvent>): List<HistoryEvent> {
        for (i in 1 until history.size) if (history[i].at.isBefore(history[i - 1].at)) return history.sortedBy { it.at.toInstant() }
        return history
    }

    private fun streak(days: Map<LocalDate, Day>, today: LocalDate): Int {
        var streak = 0
        for ((date, day) in days.entries.filter { it.key <= today && it.value.offered > 0 }.sortedByDescending { it.key }) {
            if (day.taken * 100L >= day.offered.toLong() * STREAK_PERCENT) streak++ else if (date != today) break
        }
        return streak
    }

    private fun attention(settings: Settings, sinceStood: Long, longest: Long, all: TypeCounts, snoozedRecently: Int) = buildList {
        if (settings.move.enabled && sinceStood > settings.move.interval)
            add("You haven't stood up for ${TimeText.duration(sinceStood)} of screen time.")
        if (settings.eye.enabled && longest > 2 * settings.eye.interval)
            add("Your longest stretch without a break today was ${TimeText.duration(longest)} of screen time.")
        if (all.offered >= 4 && all.taken * 2 < all.offered)
            add("You have taken ${all.taken} of ${all.offered} breaks offered today.")
        if (snoozedRecently >= 3)
            add("You snoozed $snoozedRecently times in the last ${TimeText.duration(RECENT_HOURS * 60 * MINUTE)}.")
    }.take(3)

    fun range(history: List<HistoryEvent>, range: StatsRange, now: OffsetDateTime, zone: ZoneId): RangeStats {
        val dates = Dates(zone)
        val today = Dates(zone).of(now)
        val first = when (range) {
            StatsRange.TODAY -> today
            StatsRange.WEEK -> today.minusDays(6)
            StatsRange.MONTH1 -> today.minusMonths(1).plusDays(1)
            StatsRange.MONTHS3 -> today.minusMonths(3).plusDays(1)
            StatsRange.MONTHS6 -> today.minusMonths(6).plusDays(1)
            StatsRange.YEAR -> today.minusYears(1).plusDays(1)
            StatsRange.ALL -> history.minByOrNull { it.at.toInstant() }?.let { minOf(today, dates.of(it.at)) } ?: today
        }
        val spans = spans(first, today)
        val bars = spans.map { Day() }
        val counts = Counts()
        val withData = HashSet<LocalDate>()
        for (e in history) {
            val date = dates.of(e.at)
            if (date < first || date > today) continue
            val bar = bars[spans.binarySearch { (from, to) -> if (to < date) -1 else if (from > date) 1 else 0 }]
            if (e is ActiveRecord) {
                bar.active += e.seconds.coerceAtLeast(0) * SECOND
                withData += date
            } else if (e is BreakRecord) {
                counts.add(e)
                bar.offered++
                if (e.outcome != BreakOutcome.SKIPPED) bar.taken++
            }
        }
        return RangeStats(
            range, counts.of(BreakType.EYE), counts.of(BreakType.MOVE), counts.of(BreakType.LONG),
            if (withData.isEmpty()) 0 else bars.sumOf { it.active } / withData.size,
            spans.zip(bars) { (from, to), b -> RangeBar(from, to, b.taken, b.offered, b.active) },
        )
    }

    /** Days up to about a month, then weeks ending today, then calendar months, then years. */
    private fun spans(first: LocalDate, last: LocalDate): List<Pair<LocalDate, LocalDate>> {
        val length = ChronoUnit.DAYS.between(first, last) + 1
        val spans = ArrayList<Pair<LocalDate, LocalDate>>()
        var to = last
        while (to >= first) {
            val from = when {
                length <= 31 -> to
                length <= 190 -> to.minusDays(6)
                length <= 3 * 366 -> to.withDayOfMonth(1)
                else -> to.withDayOfYear(1)
            }.coerceAtLeast(first)
            spans += from to to
            to = from.minusDays(1)
        }
        return spans.asReversed()
    }
}
