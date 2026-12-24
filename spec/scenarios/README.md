# Timing scenarios

Data for the timing rules in PRD section 2. Every engine (C#, later Kotlin) must pass all `*.json` files here.
All times are in seconds. Break types are `eye`, `move`, `long`.

## Scenario

A file is `{ "scenarios": [ ... ] }`. Each scenario has:

| Field | Meaning |
|---|---|
| `name`, `rules` | Label, and the PRD rules (`T1`-`T13`) or acceptance checks (`A1`...) covered |
| `start` | Wall time with offset (ISO 8601) at which the engine is created |
| `settings` | Optional. Per-type overrides of the defaults: `{"eye": {"enabled", "intervalSeconds", "lengthSeconds"}}`, any subset |
| `saved` | Optional saved state: `activeSeconds` per type, `pauses` per type (`{"until": time or null}`), `lastHeartbeat` |
| `steps` | Run in order |

Defaults: eye 1200 / 50, move 3600 / 300, long 9000 / 900, all enabled.

## Steps

The runner keeps a wall clock that starts at `start`.

| `do` | Fields | Effect |
|---|---|---|
| `advance` | `seconds` | Active time passes (tick); the wall clock moves with it. `0` is a tick with no time |
| `away` | `seconds` | The wall clock moves, then the engine is told the user returned. No tick covers it |
| `restart` | `offSeconds` | Export the state, move the wall clock, create a new engine from that state with the current settings |
| `start` | `type` | Manual start |
| `skip`, `snooze` | | Buttons on the break screen |
| `pause` | `type` (absent = all), `kind` | `minutes30`, `hour1`, `hours2`, `restOfToday`, `untilResumed` |
| `resume` | `type` (absent = all) | |
| `busy` | `on` | Smart mode sees that the user is (not) busy (T12) |
| `typing` | `on` | The user is (not) typing (T13) |
| `updateSettings` | `settings` | Overrides applied on top of the current settings |
| `shiftClock` | `seconds` | Change the wall clock only (may be negative) |
| `setClock` | `to` | Set the wall clock and offset only |
| `check` | | Nothing; used for `expect` |

An `advance` must give the same result whether run as one tick or as many 1-second ticks. Runners should do both.

## Expectations

Any step may have `expect`, checked after it. Only the listed fields are checked; `null` means "none".

| Field | Meaning |
|---|---|
| `current` | Break on screen: `type`, `source` (`scheduled`, `manual`, `away`), `elapsedSeconds`, `lengthSeconds` |
| `next` | Next break: `type`, `inSeconds` |
| `snoozed` | `type`, `remainingSeconds` |
| `held` | `true` while breaks are held back (T12) |
| `typing` | `true` while a due break waits for the typing to stop (T13) |
| `remaining` | Per type, seconds until due; `null` if disabled or paused |
| `paused` | Per type, `true` / `false` |
| `pausedUntil` | Per type, the pause end time |
| `events` | All break and snooze records since the previous `events` check, exactly and in order. A record has `kind` (`break` or `snooze`), `type`, and for breaks `outcome` (`full`, `partial`, `skipped`), `source`, `elapsedSeconds`, `lengthSeconds`; listed fields must match |
| `closed` | All "break closed" notifications since the previous `closed` check; `true` = the countdown reached zero |
| `activeSeconds` | Total of all active-time records emitted so far |

Every break and snooze record must be consumed by an `events` check in the same or a later step, unless the
scenario has no `events` check at all.
