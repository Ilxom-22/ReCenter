package com.eyerest.app.engine

/** One hour or more is "h:mm h" with the seconds cut off (PRD section 3). Never depends on the phone's language. */
object TimeText {
    /** Time left, rounded up to the next second; "m:ss" under an hour. */
    fun countdown(left: Long): String {
        val s = secondsLeft(left)
        return if (s >= 3600) hours(s) else "${s / 60}:${two(s % 60)}"
    }

    /** As countdown, but plain seconds under a minute (break screen). */
    fun breakCountdown(left: Long): String = secondsLeft(left).let { if (it < 60) "$it" else countdown(left) }

    /** "45 s", "42 min" or "2:11 h". */
    fun duration(time: Long): String {
        val s = whole(time)
        return if (s < 60) "$s s" else if (s < 3600) "${s / 60} min" else hours(s)
    }

    /** "2:11", for boxes that have their own unit label. */
    fun hoursMinutes(time: Long): String = whole(time).let { "${it / 3600}:${two(it / 60 % 60)}" }

    fun range(from: Long, to: Long) = "${duration(from)} to ${duration(to)}"

    /** For screen readers: "2 hours 11 minutes". */
    fun words(time: Long): String {
        val s = whole(time)
        val (h, m) = s / 3600 to s / 60 % 60
        return if (h == 0L) count(m, "minute") else if (m == 0L) count(h, "hour") else "${count(h, "hour")} ${count(m, "minute")}"
    }

    private fun count(n: Long, unit: String) = "$n $unit${if (n == 1L) "" else "s"}"
    private fun hours(seconds: Long) = hoursMinutes(seconds * SECOND) + " h"
    private fun two(n: Long) = n.toString().padStart(2, '0')
    private fun whole(time: Long) = (time / SECOND).coerceAtLeast(0)
    private fun secondsLeft(left: Long) = if (left <= 0) 0 else (left + SECOND - 1) / SECOND
}
