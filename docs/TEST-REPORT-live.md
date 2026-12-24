# EyeRest live test report

Tested 2026-12-24 on the running app (Release build, framework-dependent, `--artifacts-path .artifacts/live`, not the
self-contained single exe). Windows 11, one display 1920x1200 physical. Every run used `--data-dir` with a temporary folder.
Scripts: `tools/LiveTests/`. Outputs and two cover screenshots: `.artifacts/live/out/`.

## Summary

Core behaviour passes: scheduling order, break outcomes, snooze, manual starts, pause, break-screen coverage and input
blocking, kill recovery, dashboard, settings, single instance. Four defects found: two medium (a startup crash, memory over target) and two low.

## Results

| Check | Result | Evidence |
|---|---|---|
| Acc 1, fresh dashboard | PASS | eye 19:58, move 59:58, long 2:29:58 |
| Acc 1, live at speed 1000, defaults | PASS | active minutes: eye@20, eye@40, move@60, eye@80, eye@100, move@120, eye@140, long@150; lengths 50/300/900 s |
| Acc 2, Skip below 50% | PASS | 2of10 (keyboard), move 120of360: skipped |
| Acc 2, Skip at/after 50% | PASS | 7of10 (mouse), 120of240 (exactly 50%), long 241of480: partial |
| Acc 2, countdown to zero | PASS | full, 10of10 |
| Counters after outcomes (T4/T5) | PASS | eye skip: eye=0 move=201 long=301; move skip: eye=182 kept, move=0, long=3425; move full: move, eye reset, long kept; long partial: all 0 |
| Acc 3, Snooze returns at full length | PASS | speed 60: back after 4.6 s + 0.3 s (= 5 min), then full 240of240 |
| Manual start of each type, and while paused (T10) | PASS | eye, move, long from dashboard |
| Acc 4, sleep | NOT TESTED | cannot sleep the machine |
| T8 restart gaps 20 s / 30 s / 2 / 7 / 40 min | PASS | resets: none / eye / eye / eye+move / all; no break records |
| Acc 5, pause rest of today | PASS | until 2026-12-25T00:00 local; still paused after restart; accelerated clock passed midnight and resumed |
| Pause 30 min one type, until resumed, resume, expiry | PASS | paused type shows "Paused", others count on |
| T3 merge (dashboard prediction) | PASS | eye due in 50 s, move in 100 s: "Next: move break" |
| Cover: full monitor incl. taskbar, topmost | PASS | 0,0,1920,1200; exstyle 0x88; four corners, taskbar point and centre hit the cover |
| Acc 6, Win, Win+D, Alt+Tab, Alt+Esc, Ctrl+Esc, Alt+F4 | PASS | second key never reached the async key state (Shift control did); cover stayed foreground |
| Acc 6, clicks/Space do not reach dummy window | PASS | 4 clicks incl. taskbar area; 0 input lines in dummy log |
| First second ignored; no initial focus | PASS | Tab, Tab, Enter, click Skip sent within 485 ms: no record |
| Tab/Enter and Space afterwards | PASS | Tab: Snooze, Tab: Skip, Enter skips; Tab, Space snoozes |
| Skip caption at 50% | PASS | "Skip" at 6 s remaining, "Skip (counts as partial)" at 5 s |
| Closes at zero; 10 s break within 1 s | PASS | 10.5 s measured from first detection |
| Second launch during a break | PASS | cover stays foreground and topmost |
| Keys normal after close | PARTIAL (indirect) | keyboard-block thread gone, focus returned to dummy. No keys sent after close (not allowed) |
| Acc 7, kill mid-break | PASS (keyboard indirect) | cover gone, dummy under screen centre and foreground; state.json valid; on restart the gap reset counters per T8 |
| Acc 8, settings and history over restart | PASS | 30 min / 20 s / 12 min kept; delete history confirms, then clears |
| Acc 8, damaged files | **FAIL** | garbage, empty, null, wrong types, out of range: pass. Defects 1 and 3 |
| Read-only files; events.jsonl locked (both share modes) | PASS | starts, keeps running; failed save shows a message and keeps old file |
| Invalid settings (12 cases) | PASS | message shown, file unchanged |
| Close hides; second launch reopens; one process; --minimized | PASS | 1 process; 0 visible windows when minimized |
| Stats tiles and "Needs attention" from preset history | PASS | 2 of 5, skipped 3, snoozed 3, two messages |
| Acc 9, clock change | NOT TESTED | clock not touched |
| Acc 10, no network | PASS | 0 TCP/UDP endpoints (one sample); no networking types in src |
| Acc 11, CPU | PASS | visible 1.56% of one core (0.07% of 22 cores); hidden 0.62% (0.03%) |
| Acc 11, memory under 150 MB | **FAIL after breaks** | idle: private 112 MB visible, 52 MB hidden. After breaks: defect 2 |
| Leak with dashboard visible, speed 1000, 5 min, breaks off | PASS | private 108-119 MB, ends 114; handles 534 to 519; GDI 27-28; USER 35-37 |

## Defects

### 1. Medium: a large counter in state.json crashes every start
1. Put `{"activeSeconds":{"eye":1e12},"pauses":{}}` in `<dir>\state.json` (9.3e11 also fails, 9e11 does not).
2. Run `EyeRest.exe --data-dir <dir>`.

The process exits (0xE0434352) with `OverflowException` in the `BreakEngine` constructor. The file is not set aside, so
every later start crashes too. Repeated 4 times. Breaks PRD 5 / acceptance 8. Cause: `AppStore.IsValid` checks only
finite and >= 0; `TimeSpan.FromSeconds` overflows. Needs a damaged or hand-edited file that is still valid JSON.

### 2. Medium: memory exceeds 150 MB after a few breaks and does not come back
`CoverF.ps1`: speed 60, ten eye breaks of 1 s.

| Point | Private | Working set | Private working set (Task Manager) |
|---|---|---|---|
| before | 110 | 180 | 80 |
| after 1 | 135 | 209 | 105 |
| after 2 | 163 | 238 | 133 |
| after 5 | 181 | 259 | 153 |
| after 10 | 160 | 240 | 132 |
| 45 s idle | 153 | 233 | 125 |
| hidden 20 s | 153 | 233 | 125 |

(MB.) A separate run had 158 MB private after 7 breaks. It levelled off, so it does not look like an unbounded leak over
10 breaks (handles did rise 561 to 596; longer runs not tested). The PRD does not say which memory figure the 150 MB means:
working set is over it even with the dashboard just open (180-190 MB).

### 3. Low: an event dated at the calendar limits stops the window from opening
1. `<dir>\events.jsonl`: `{"kind":"active","at":"9999-12-31T23:00:00+00:00","seconds":5}` (or `0001-01-01T00:00:00+00:00`).
2. Run with `--data-dir <dir>`.

The process runs but no window appears; a second launch shows a partly filled dashboard. `errors.log`:
`ArgumentOutOfRangeException` in `StatsCalculator.TicksOf`. Repeated twice. Contrived input.

### 4. Low: a completed break is not saved to state.json at once
Let a scheduled or manual break count down to zero, then read `state.json`: the counters are the old ones
(48/48/48 after a full scheduled eye break; eye=365 move=183 after a full move break). Skip and Snooze save at once.
Seen in two runs; the values survived a forced kill. From this and T8 (inferred, not reproduced): if the process dies
within 30 s after a long countdown (move or long break) and restarts straight away, the finished break can show again.

### Minor observations
- History written while `events.jsonl` is locked or read-only is dropped, not retried.
- A failed save leaves `settings.json.tmp`, and the message suggests a full disk when the file is read-only.

## Not tested
Real sleep, lock/unlock, display-off (T7, acc 4); real sign-in and the autostart registry entry; clock, time zone and DST
changes; second monitor, hotplug, mixed scaling; tray icon, tooltip and menu; chime sound; light/dark theme; Ctrl+Alt+Del;
exclusive fullscreen; the failsafe (needs a hung app); keys sent after the cover closed; the self-contained exe;
exact 24 s / 25 s boundary (only 120 of 240 s observed live).

## Notes on the test run
- Three early FAIL lines were script errors, not defects: two in `CoverA.ps1` (PowerShell 5.1 single-item count; the
  record was full/scheduled) and one in `CoverC.ps1` (Skip pressed late, at 122 of 240 s; below-50% Skip passed in
  `CoverB.ps1`). The scripts are fixed but were not rerun, to avoid covering the screen again.
- Screen covered by 6 scripts; the longest single cover was about 10.5 s.

---

## Retest on the release build (lead, 2026-12-24)

Run against `dist\EyeRest.exe` or the same code in a compressed build.

- Defect 1 (large counter), 3 (extreme dates), 4 (completed break not saved at once): fixed; `Files.ps1` and `CoverA.ps1` pass.
- Defect 2 (memory): fixed by software rendering and an uncompressed exe. Private memory over ten breaks: 66 MB before, 90 MB peak, 80 MB hidden.
- History recorded while `events.jsonl` is locked is now kept and written once the file is free.
- `CoverC.ps1` showed one FAIL caused by script timing: Skip was pressed at 120 of 300 s, for which "skipped" is correct.
  Partial at or above 50% passed in the same run (301 of 480) and in `CoverB.ps1` (8 of 10).

Logic defects M1-M4, L1-L3 and L5-L7 are fixed with tests where testable. L4 is a documented limit in PRD T11.

Still untested: real sleep, lock and sign-in, a second monitor, audible chime.

Final exe: `CoverD.ps1`, `CoverE.ps1` and `Ui.ps1` pass. `CoverD.ps1` was rewritten: its old check needed a dummy window in
front, which another window prevented, so it failed although the cover was gone. It now checks that the window that was there
before the break is back; measured within 50 ms of the kill.
