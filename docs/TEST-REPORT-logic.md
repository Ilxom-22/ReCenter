# EyeRest logic test report

Tested against PRD.md. The app was not launched and no window was shown. `src/`, `spec/` and existing tests were not changed.

## Results

| Area | Result | Evidence |
|---|---|---|
| Existing Core tests | Pass | 207 / 207 |
| Existing Data tests | Pass | 84 / 84 |
| Existing Platform tests | Pass | 67 / 67 |
| New `tests/EyeRest.App.Tests` | 7 failures (real findings, left in place) | 67 / 74 pass, about 8 s |
| Engine rules T1-T11, own cases | Pass | 24 / 24 |
| Randomised engine invariants | Pass | 2,000 sequences of 150 operations; 600 pairs of large versus split ticks |
| AppController with fakes (incl. failsafe) | 2 failures | 21 / 23 |
| Statistics and storage end to end | 2 failures | 10 / 12; the 8-day run with restarts and overnight sleep matched independent totals |
| AwayTracker sequences (by reflection) | 1 failure | 5 / 6 |
| Settings number input | 2 failures | 1 / 3 |
| Network, logging, keystroke recording | No concern found | No network APIs in `src/`; error log capped at 256 KB; key codes are held in memory only while a break is shown |

`EyeRest.App.Tests` is not in `EyeRest.slnx`. Run it with `dotnet test tests/EyeRest.App.Tests --artifacts-path .artifacts/logic`.

## Defects

### Medium

**M1. A break whose cover failed or was closed by a fault is recorded as Full.**
Test: `ControllerTests.A_cover_that_could_not_be_shown_is_not_recorded_as_a_taken_break`.
`BreakEngine.Show` sets the current break and then raises `BreakStarted`. If `BreakOverlay.Show` throws, `App`'s unhandled-exception handler closes the cover, but the engine break keeps running on heartbeats. After 50 s it records Full and plays the chime, although nothing was on screen. The same happens if any unrelated UI exception occurs mid-break, because the handler always closes the overlay (by reading `App.xaml.cs`).

**M2. The failsafe can record a sleep as "Skipped".**
Test: `FailsafeAwayTests.Absence_reported_after_the_grace_time_does_not_leave_a_skipped_record`.
Scenario: a break is on screen, the laptop enters Modern Standby with no lock or suspend notice (lock counting off, or no sign-in on wake). On a brief wake the failsafe fires while `AwayTracker` still says away (display off). `AppController.OnFailsafe` waits 3 s, never checks `_away.IsAway`, and records Skipped. The absence is reported later as well, so there are two records and the day's percentage is wrong. The controller behaviour is proven; how often Windows produces this timing was not measured.

**M3. A damaged `state.json` can stop the app from starting, every time.**
Test: `EndToEndTests.A_damaged_state_file_never_prevents_startup` (case `1e300`).
`{"activeSeconds":{"eye":1e300},"pauses":{}}` passes `AppStore.IsValid` (finite and not negative), then `TimeSpan.FromSeconds` in the `BreakEngine` constructor throws `OverflowException`. The file is not set aside. PRD 5 says a damaged file must never prevent startup. It needs a corrupted or hand-edited file, so it is unlikely.

**M4. After a night switched off, the dashboard says you have not stood up.**
Test: `EndToEndTests.A_night_switched_off_does_not_carry_the_not_stood_up_warning_into_the_next_morning`.
Take a move break, work 61 min, shut down, start 16 h later and work 1 min: "You haven't stood up for 1 h 2 min of screen time", with 1 min of screen time today. The engine reset the move counter (T8), but statistics carry "since standing" over because the gap is not recorded. "Screen time since standing" shows the same value. PRD T8 and 3.2 pull in different directions here, so this needs a product decision.

### Low

**L1. A long maintenance wake splits one night into two absences.**
Test: `AwayTrackerSequenceTests.A_long_maintenance_wake_does_not_split_the_night`.
Display off, sleep, then the app runs for more than 60 s with the display still off: `AwayTracker` ends the absence through the `Settle` rule, counts the following seconds as screen time, then starts a second absence. Result: two Away breaks (2900 s and 26911 s) instead of one. The rule is there to recover from a missed DisplayOn. Whether this laptop lets the app run that long in standby is unknown; check it in the real sleep test.

**L2. Full-width or Arabic-Indic digits throw in Settings.**
Test: `SettingsInputTests.Typing_in_a_number_box_never_throws` (2 cases).
`TypeEditor.Number()` uses `\d`, which matches any Unicode digit, but `double.Parse(..., InvariantCulture)` accepts only ASCII. Typing "５０" with an East Asian IME raises `FormatException` from `TextChanged`. The app survives through the global handler, but logs an error and shows no validation message. `[0-9]` would fix it.

**L3. "History deleted." is shown even when deletion failed** (by reading).
With `events.jsonl` locked or read-only, `AppController.DeleteHistory` logs the error and returns, and `SettingsView.OnConfirmDelete` still reports success. The history reappears in statistics.

**L4. "Rest of today" is off by one hour on daylight-saving days** (by reading).
`BreakEngine.Pause` builds the next midnight with the current offset. In Central Europe, pausing at 00:30 on 29 March 2026 ends at 01:00 the next day; pausing at 01:00 on 25 October 2026 ends at 23:00 the same day. Only pauses started before the clock change are affected. No failing test: the engine receives no time zone, so this cannot be tested independently of the machine's zone.

**L5. A disabled type keeps its old counter indefinitely** (by reading).
With Long disabled after 140 min, absences and restarts credit at most Move, which never resets Long. Re-enabling it days later gives a long break after 10 min. The PRD does not say what should happen.

**L6. Shutting down after a long lock can lose the away time** (by reading).
`App.OnExit` saves state with `LastHeartbeat` = now, overwriting the value saved when the lock began. Lock for 2 h, then restart from the lock screen: only the reboot time counts, so the move and long counters are kept.

**L7. The cover can be missing while the keyboard is blocked** (by reading).
If `Monitors.All()` returns nothing when a break starts, the hook is still installed and `BreakOverlay.Keep` returns early when there are no windows. Only `DisplaySettingsChanged` creates the cover later; otherwise keys stay blocked until the break ends. Related: a failed `SetWindowsHookEx` is silent and not logged.

### Notes, not counted as defects

- When a snooze ends, the eye break returns even if a move break is due in under 2 min. T6 ("the break then returns") and T3 ("wait and show only the larger one") can be read either way.
- `events.jsonl` is never pruned: about one line per active minute, roughly 10 MB a year, all read at startup.
- Review found no event-handler leaks of consequence, no engine re-entrancy, and no race between the hook, failsafe and UI threads.

## Not tested

- The live app: break screen, keyboard block, tray, multiple monitors, mixed scaling, CPU and memory.
- Real sleep, lock and sign-in; `AwayMonitor`'s Windows event wiring, including `--speed` applied to heartbeats.
- Real autostart registry entry (only the existing scratch-key test) and audible chime.
- Dashboard and settings views, apart from number input.
- `App.xaml.cs` handlers: M1 simulates what the exception handler does.
- Without a change to `src/`: `AppClock` is sealed and reads the real clock, so controller behaviour at midnight or across clock changes cannot be driven; the 3 s failsafe grace cannot be injected, so those tests wait in real time; `AwayTracker` is not visible to the new project, so it is driven by reflection.
