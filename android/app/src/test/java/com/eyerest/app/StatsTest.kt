package com.eyerest.app

import com.eyerest.app.engine.*
import com.eyerest.app.engine.BreakOutcome.*
import com.eyerest.app.engine.BreakType.*
import org.junit.Assert.*
import org.junit.Test
import java.time.LocalDate
import java.time.OffsetDateTime
import java.time.ZoneId
import java.time.ZoneOffset

/** The desktop's StatsCalculatorTests and RangeTests, with the same numbers. */
class StatsTest {
    private val noon = OffsetDateTime.parse("2026-03-10T12:00:00Z")
    private fun compute(vararg h: HistoryEvent, settings: Settings = Settings(), now: OffsetDateTime = noon, zone: ZoneId = ZoneOffset.UTC) =
        Stats.today(h.toList(), settings, now, zone)
    private fun active(minutesAgo: Long, seconds: Int) = ActiveRecord(noon.minusMinutes(minutesAgo), seconds)
    private fun rest(minutesAgo: Long, type: BreakType = EYE, outcome: BreakOutcome = FULL) =
        BreakRecord(noon.minusMinutes(minutesAgo), type, outcome, BreakSource.SCHEDULED, 50, 50)
    private fun snooze(minutesAgo: Long) = SnoozeRecord(noon.minusMinutes(minutesAgo), EYE)
    private fun day(ago: Long, taken: Int, skipped: Int): Array<HistoryEvent> =
        Array(taken + skipped) { rest(ago * 24 * 60 + 100 - it, outcome = if (it < taken) FULL else SKIPPED) }

    @Test fun emptyHistory() {
        val s = compute()
        assertEquals(TypeCounts(0, 0, 0), s.all)
        assertEquals(0, s.streakDays)
        assertNull(s.sinceStoodUp)
        assertNull(s.lowPercent)
        assertTrue(s.attention.isEmpty())
    }

    @Test fun longestStretchEndsOnlyAtTakenBreaks() {
        val s = compute(active(60, 100), rest(59, outcome = SKIPPED), active(58, 100), snooze(57), active(56, 100), rest(55, LONG, PARTIAL), active(54, 200))
        assertEquals(300 * SECOND, s.longestStretch)
        assertEquals(500 * SECOND, s.screenTime)
    }

    @Test fun stretchStartsAtZeroAtMidnight() {
        val midnight = noon.minusHours(12)
        val s = compute(ActiveRecord(midnight.minusSeconds(1), 60), ActiveRecord(midnight, 30))
        assertEquals(30 * SECOND, s.longestStretch)
        assertEquals(30 * SECOND, s.screenTime)
    }

    @Test fun aGapOfAMoveBreakCountsAsHavingLeft() {
        for ((gap, expected) in listOf(299L to 120, 300L to 60)) {
            val s = compute(BreakRecord(noon.minusSeconds(2000), MOVE, FULL, BreakSource.SCHEDULED, 300, 300),
                ActiveRecord(noon.minusSeconds(1940), 60), ActiveRecord(noon.minusSeconds(1940 - gap - 60), 60))
            assertEquals(expected * SECOND, s.sinceStoodUp)
            assertEquals(expected * SECOND, s.longestStretch)
        }
    }

    @Test fun sinceStoodUp() {
        assertEquals(10 * SECOND, compute(active(9, 60), rest(8, LONG), active(7, 10)).sinceStoodUp)
        assertNull(compute(rest(8, MOVE, SKIPPED), rest(7), active(6, 60)).sinceStoodUp)
    }

    @Test fun streak() {
        assertEquals(3, compute(*day(12, 1, 0), *day(11, 0, 1), *day(9, 7, 3), active(5 * 24 * 60, 60), *day(2, 1, 0), *day(0, 1, 0)).streakDays)
        assertEquals(2, compute(*day(2, 1, 0), *day(1, 7, 3)).streakDays)
        assertEquals(0, compute(*day(2, 1, 0), *day(1, 69, 31)).streakDays)
        assertEquals(2, compute(*day(2, 1, 0), *day(1, 1, 0), *day(0, 0, 3)).streakDays)
    }

    @Test fun outOfOrderEventsAreSorted() {
        val s = compute(active(1, 30), rest(5, MOVE), active(10, 100), active(3, 20))
        assertEquals(50 * SECOND, s.sinceStoodUp)
        assertEquals(100 * SECOND, s.longestStretch)
    }

    @Test fun dayFollowsTheGivenZoneNotTheStoredOffset() {
        val s = compute(ActiveRecord(OffsetDateTime.parse("2026-03-09T18:59:59Z"), 10), ActiveRecord(OffsetDateTime.parse("2026-03-09T19:00:00Z"), 20),
            now = OffsetDateTime.parse("2026-03-10T01:00:00+05:00"), zone = ZoneOffset.ofHours(5))
        assertEquals(20 * SECOND, s.screenTime)
    }

    @Test fun attentionMessages() {
        assertTrue(compute(rest(62, MOVE), active(2, 3600), rest(1)).attention.none { "stood up" in it })
        assertTrue(compute(rest(62, MOVE), active(2, 3601), rest(1)).attention.any { "stood up" in it })
        assertTrue("You haven't stood up for 1:25 h of screen time." in compute(active(50, 85 * 60), rest(1)).attention)
        assertTrue(compute(active(5, 2400)).attention.isEmpty())
        assertTrue("Your longest stretch without a break today was 40 min of screen time." in compute(active(5, 2401)).attention)
        assertTrue("You have taken 1 of 4 breaks offered today." in compute(*day(0, 1, 3)).attention)
        assertTrue(compute(*day(0, 2, 2)).attention.isEmpty())
        assertTrue(compute(snooze(121), snooze(10), snooze(5)).attention.isEmpty())
        assertEquals(listOf("You snoozed 3 times in the last 2:00 h."), compute(snooze(120), snooze(10), snooze(0)).attention)
        val all = compute(*day(0, 0, 4), active(3, 7200), snooze(2), snooze(2), snooze(2)).attention
        assertEquals(3, all.size)
        assertTrue("2:00 h of" in all[0] && "longest stretch" in all[1] && "breaks offered" in all[2])
    }

    @Test fun eachEventLandsOnItsConvertedDate() {
        for ((id, start) in listOf("Europe/Berlin" to "2026-03-26", "Europe/Berlin" to "2026-10-22", "America/Santiago" to "2026-04-02",
            "America/Santiago" to "2026-09-03", "America/Havana" to "2026-03-05", "America/Havana" to "2026-10-29")) {
            val zone = ZoneId.of(id)
            val first = OffsetDateTime.parse(start + "T00:00:00Z")
            val h = List(6 * 48) { ActiveRecord(first.plusMinutes(it * 30L), 1) }
            for (bar in Stats.range(h, StatsRange.WEEK, first.plusDays(6), zone).bars)
                assertEquals("$id ${bar.from}", h.count { it.at.atZoneSameInstant(zone).toLocalDate() == bar.from }, (bar.screenTime / SECOND).toInt())
        }
    }

    private val now = OffsetDateTime.parse("2026-12-24T15:00:00+05:00")
    private fun range(r: StatsRange, vararg h: HistoryEvent) = Stats.range(h.toList(), r, now, ZoneOffset.ofHours(5))
    private fun ago(days: Long, type: BreakType, taken: Boolean = true) =
        BreakRecord(now.minusDays(days), type, if (taken) FULL else SKIPPED, BreakSource.SCHEDULED, 50, 50)

    @Test fun barsCoverTheRangeWithoutGaps() {
        val expected = listOf(1 to "2026-12-24", 7 to "2026-12-18", 30 to "2026-11-25", 13 to "2026-09-25", 27 to "2026-06-25", 13 to "2025-12-25", 1 to "2026-12-24")
        for ((r, e) in StatsRange.entries.zip(expected)) {
            val s = range(r)
            assertEquals("$r", e, s.bars.size to s.bars.first().from.toString())
            assertEquals(LocalDate.parse("2026-12-24"), s.bars.last().to)
            s.bars.zipWithNext { a, b -> assertEquals(a.to.plusDays(1), b.from) }
            assertNull(s.all.percent)
        }
    }

    @Test fun eachRangeCountsItsOwnDaysByType() {
        val h = arrayOf(ago(4000, LONG), ago(364, LONG, false), ago(300, MOVE), ago(100, MOVE, false), ago(29, EYE), ago(6, EYE, false), ago(0, EYE), SnoozeRecord(now, EYE))
        assertEquals(listOf(1, 2, 3, 3, 4, 6, 7), StatsRange.entries.map { range(it, *h).all.offered })
        val year = range(StatsRange.YEAR, *h)
        assertEquals(listOf(67, 50, 0, 50), listOf(year.eye.percent, year.move.percent, year.long.percent, year.all.percent))
        assertEquals(7, range(StatsRange.ALL, *h).bars.sumOf { it.offered })
        assertTrue(range(StatsRange.ALL, *h).bars.size in 11..12)
    }

    @Test fun averageScreenTimeUsesDaysWithData() = assertEquals(90 * MINUTE,
        range(StatsRange.MONTH1, ActiveRecord(now, 3600), ActiveRecord(now.minusDays(1), 7200), ActiveRecord(now.minusDays(40), 9999)).averageDailyScreenTime)

    @Test fun lowAdherence() {
        for ((taken, offered, low) in listOf(Triple(59, 100, true), Triple(60, 100, false), Triple(119, 200, false), Triple(0, 4, false), Triple(0, 5, true), Triple(0, 0, false)))
            assertEquals("$taken/$offered", low, Adherence.isLow(taken, offered))
        assertEquals(40, compute(*day(3, 4, 6)).lowPercent)
        assertNull(compute(*day(7, 4, 6)).lowPercent)
        assertNull(compute(*day(3, 6, 4)).lowPercent)
    }
}
