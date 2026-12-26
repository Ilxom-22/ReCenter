# Live checks on our own emulator (Android 14). Run after installing the debug build. -Part a to l.
param([string]$Part = 'a')
. "$PSScriptRoot\ui.ps1"
function Other([string]$what) { Phone am start -n "$app/com.eyerest.app.OtherApp" --es do $what | Out-Null }
$quick = @{ eye = @{ enabled = $true; intervalSeconds = 1200; lengthSeconds = 20 } }
Phone logcat -c
if ($Part -eq 'a') {
    # 1. Full screen holds the break, and it comes about 30 s after
    Start-With -eye 1194 -settings $quick; Other full; Start-Sleep 12
    $held = -not (Test-Cover); Phone cmd statusbar expand-notifications; Start-Sleep 1; $n = (Get-Texts | Where-Object { $_ -match 'Smart|break' }) -join ' / '; Phone cmd statusbar collapse
    Check 'full-screen app holds the break' ($held -and $n -match 'waiting') $n
    Other bars; $t = Wait-For { Test-Cover } 40; Check 'break follows about 30 s after' ($t -gt 24) "after $([math]::Round($t,1)) s"
    # 2. A call closes a break on screen; it is not recorded
    Other call; $t = Wait-For { -not (Test-Cover) } 5; Check 'a call closes the break' ([bool]$t -and -not (Get-Breaks)) "after $([math]::Round($t,1)) s, records: $((Get-Breaks | ForEach-Object { Fmt $_ }) -join ',')"
    Phone am start -n "$app/com.eyerest.app.ui.MainActivity" 2>$null | Out-Null; Start-Sleep 2; $x = (Get-Texts | Where-Object { $_ -match 'Smart|waiting' }) -join ' / '
    Check 'dashboard says why' ($x -match 'call or meeting' -and $x -match 'is waiting') $x; Shot held
    Other hangup
}
if ($Part -eq 'b') {
    # 3. Keyboard open: wait at most a minute, or until it closes
    Start-With -eye 1190 -settings $quick; Other type; Start-Sleep 14
    $held = -not (Test-Cover); Shot typing; Phone input keyevent KEYCODE_BACK; $t = Wait-For { Test-Cover } 6
    Check 'waits while the keyboard is open' ($held -and [bool]$t) "held=$held, then after $([math]::Round($t,1)) s"
    [void](Wait-For { -not (Test-Cover) } 25)
    # 4. Music
    Start-With -eye 100 -settings $quick; Other music; Start-Sleep 2
    Phone am startservice -n "$app/com.eyerest.app.KeepService" -a com.eyerest.app.BREAK 2>$null | Out-Null
    Phone "run-as $app am startservice -n $app/com.eyerest.app.KeepService -a com.eyerest.app.BREAK" 2>$null | Out-Null
    $c = Wait-For { Test-Cover } 4
    if (-not $c) { Phone cmd statusbar expand-notifications; Start-Sleep 1; Tap 'Start break'; $c = Wait-For { Test-Cover } 4; Phone cmd statusbar collapse }
    Check 'Start break in the notification' ([bool]$c)
    Start-Sleep 2; $m = (Phone logcat -d -s OtherApp:I | Select-String 'music' | Select-Object -Last 1); Check 'music pauses' ("$m" -match 'paused') "$m"
    Tap 'Skip'; Start-Sleep 1; $m = (Phone logcat -d -s OtherApp:I | Select-String 'music' | Select-Object -Last 1)
    Check 'Skip closes it and music continues' ((-not (Test-Cover)) -and "$m" -match 'plays') "$(Fmt @(Get-Breaks)[-1]); $m"
}
if ($Part -eq 'c') {
    # 5. Screen off and lock count as one break by their whole length. The emulator has no lock screen until it gets a PIN.
    function Test-Locked { [bool]((Phone dumpsys window policy | Select-String '^\s+showing=true')) }
    function Unlock { foreach ($i in 1..4) { Phone input keyevent KEYCODE_WAKEUP; Start-Sleep 1; Phone wm dismiss-keyguard; Start-Sleep 2; Phone input text 1234; Phone input keyevent KEYCODE_ENTER; Start-Sleep 2; if (-not (Test-Locked)) { return } }; "still locked" }
    Phone locksettings set-pin 1234 | Out-Null
    try {
        Phone input keyevent KEYCODE_SLEEP; Start-Sleep 2; Unlock # the first time is slow
        Start-With -eye 600 -move 600 -long 600
        Phone input keyevent KEYCODE_SLEEP; Start-Sleep 9; Unlock; $b = @(Get-Breaks)
        Check 'short lock = eye break' ($b.Count -eq 1 -and (Fmt $b[0]) -match '^eye/full/away 1\d of') "$(Fmt $b[-1])"
        Phone input keyevent KEYCODE_SLEEP; Start-Sleep 6; Phone input keyevent KEYCODE_WAKEUP; Start-Sleep 6
        $while = @(Get-Breaks).Count; Phone input keyevent KEYCODE_SLEEP; Start-Sleep 48; Unlock; $b = @(Get-Breaks)
        Check 'looking at the lock screen does not end the absence' ($while -eq 1 -and $b.Count -eq 2 -and (Fmt $b[1]) -match '^move/full/away 6') "$(Fmt $b[-1])"
        # 6. Screen off during a break: one record, time added
        Tap 'Move break'; [void](Wait-For { Test-Cover } 4); Start-Sleep 5; Phone input keyevent KEYCODE_SLEEP; Start-Sleep 6; Unlock; $b = @(Get-Breaks)
        Check 'screen off in a break is one record' ($b.Count -eq 3 -and -not (Test-Cover) -and $b[2].elapsedSeconds -gt 13) "$(Fmt $b[-1])"
    } finally { Phone locksettings clear --old 1234 | Out-Null }
}
if ($Part -eq 'd') {
    # 7. Low adherence: warning, hold to skip; snooze; partial
    $now = Get-Date; $low = 0..9 | ForEach-Object { '{"kind":"break","type":"eye","outcome":"' + $(if ($_ -lt 4) { 'full' } else { 'skipped' }) + '","source":"scheduled","elapsedSeconds":2,"lengthSeconds":50,"at":"' + $now.ToUniversalTime().AddHours(-3).AddMinutes($_).ToString('yyyy-MM-ddTHH:mm:ssZ') + '"}' }
    Start-With -eye 100 -settings @{ eye = @{ enabled = $true; intervalSeconds = 1200; lengthSeconds = 40 }; theme = 'ocean' } -events $low
    Tap 'Eye break'; [void](Wait-For { Test-Cover } 4); Start-Sleep -Milliseconds 1500; $x = Get-Texts; Shot low
    Check 'break screen warns' ([bool]($x -match 'only 40% of your breaks')) (($x -match 'only|Hold') -join ' / ')
    $c = Find-Center 'Hold to skip'; Phone input tap $c[0] $c[1]; Start-Sleep 1; $still = Test-Cover
    Phone input swipe $c[0] $c[1] $c[0] $c[1] 1500; $still2 = Test-Cover; Phone input swipe $c[0] $c[1] $c[0] $c[1] 3000; Start-Sleep -Milliseconds 700
    Check 'tap and short hold do not skip, a long hold does' ($still -and $still2 -and -not (Test-Cover)) "$(Fmt @(Get-Breaks)[-1])"
    Tap 'Eye break'; [void](Wait-For { Test-Cover } 4); Start-Sleep -Milliseconds 1200; Tap 'Snooze 5 min'; $x = Get-Texts
    Check 'snooze' ((-not (Test-Cover)) -and [bool]($x -match 'snoozed, back in')) "$(Fmt @(Get-Breaks)[-1]) $(($x -match '^\d+:\d\d$')[0])"
    # 8. Killing the app mid-break frees the screen, and it comes back by itself
    Tap 'Move break'; [void](Wait-For { Test-Cover } 4); Phone "run-as $app sh -c 'kill -9 `$(pidof $app)'"; $t = Wait-For { -not (Test-Cover) } 5
    Check 'killed mid-break: screen free' ([bool]$t) "after $([math]::Round($t,2)) s"
    $t = Wait-For { [bool]((Phone dumpsys activity services $app) -match 'isForeground=true') } 30; Check 'service restarts by itself' ([bool]$t) "after $([math]::Round($t,1)) s"
}
if ($Part -eq 'e') {
    # 9. Settings
    Start-With -eye 100; Tap 'Settings'; Start-Sleep 1; Shot settings
    $c = Find-Center 'Eye break length, custom value'; Phone input tap $c[0] $c[1]; Phone input keyevent KEYCODE_MOVE_END KEYCODE_DEL KEYCODE_DEL; Phone input text 5; Phone input keyevent KEYCODE_BACK; Start-Sleep 1
    Tap 'Save'; $x = Get-Texts; Shot error; Check 'bad value: error message' ([bool]($x -match 'not saved') -and [bool]($x -match '10 to 300 seconds')) (($x -match 'saved') -join '')
    Tap 'Dismiss'; Tap '30 s'; Tap 'Save'; $x = Get-Texts; $s = (Read-Data settings.json) -join '' | ConvertFrom-Json
    Check 'good value: saved message' ([bool]($x -match '^Settings saved') -and $s.eye.lengthSeconds -eq 30) "length $($s.eye.lengthSeconds)"
    1..6 | ForEach-Object { Phone input swipe 540 1900 540 500 150 }; Start-Sleep 1; Tap 'Forest'; Shot settings2; Tap 'Save'; Start-Sleep 1; $s = (Read-Data settings.json) -join '' | ConvertFrom-Json; Check 'theme' ($s.theme -eq 'forest') $s.theme
    Tap 'Dashboard'; 1..5 | ForEach-Object { Phone input swipe 540 1900 540 500 150 }; Start-Sleep 1; Tap '1 year'; Start-Sleep 1; Shot stats
    # 10. Without the permission to cover the screen
    Phone appops set $app SYSTEM_ALERT_WINDOW deny; Start-With -eye 1196 -InBackground; Start-Sleep 7; Phone cmd statusbar expand-notifications; Start-Sleep 1; $x = Get-Texts; Shot nocover; Phone cmd statusbar collapse
    Check 'without permission: notification with buttons' (-not (Test-Cover) -and ($x -contains 'Skip') -and [bool]($x -match '^Eye break$')) (($x -match 'Eye|Skip|Snooze|Look') -join ' / ')
    Phone appops set $app SYSTEM_ALERT_WINDOW allow
}
if ($Part -eq 'f') {
    # 11. After the phone restarts
    Start-With -eye 1100 -InBackground; Start-Sleep 2; Restart-Phone
    $t = Wait-For { Test-Running } 60; Check 'counts again after a restart' ([bool]$t) "after $([math]::Round($t,1)) s"
    Start-Sleep 3; Check 'nothing recorded for the time off' (-not (Get-Breaks)) "$((Get-Breaks | ForEach-Object { Fmt $_ }) -join ', ')"
}
if ($Part -eq 'g') {
    # 12. Turning the phone during a break
    Phone appops set $app SYSTEM_ALERT_WINDOW allow; Phone settings put system accelerometer_rotation 0; Phone settings put system user_rotation 0
    Start-With -eye 100; Tap 'Move break'; $c = Wait-For { Test-Cover } 5
    Phone settings put system user_rotation 1; Start-Sleep 3; Shot landcover; $a = Test-Cover; Tap 'Skip'; Start-Sleep 1; $b = Test-Cover
    Check 'cover survives turning, and Skip works' ([bool]$c -and $a -and -not $b) "$(Fmt @(Get-Breaks)[-1])"; Phone settings put system user_rotation 0
}
if ($Part -eq 'h') {
    # 13. The phone blocks the start, as some makers do: the app must notice and say so
    Start-With -eye 100 -InBackground; Set-Receiver disable; Phone am force-stop $app; Save-Phone; Restart-Phone; Start-Sleep 45
    Check 'blocked: nothing runs after the restart' (-not (Test-Running))
    [void](Wait-For { [double](((Phone cat /proc/uptime) -join '') -split ' ')[0] -gt 124 } 120)
    Open-App; $x = Get-Texts; Shot blocked; Check 'no extra item in the card' (-not ($x -match 'start with your phone'))
    Phone cmd statusbar expand-notifications; Start-Sleep 1; $x = Get-Texts; Phone cmd statusbar collapse; Check 'notification says so too' ([bool]($x -match 'may not start with the phone'))
    Start-Sleep 1; Tap 'Settings'; $x = Scroll-To 'Did not work after the last restart'; [void](Scroll-To 'Open settings: Starting with the phone'); Tap 'Open settings: Starting with the phone'; Start-Sleep 2; $y = Get-Texts; Shot apppage; Check 'settings say so, and the button opens the page' ($x -and [bool]($y -match 'Force stop'))
    Phone input keyevent KEYCODE_BACK; Start-Sleep 12; Phone cmd statusbar expand-notifications; Start-Sleep 1; $x = Get-Texts; Phone cmd statusbar collapse; Check 'then the notification is quiet' (-not ($x -match 'may not start'))
    Set-Receiver enable
}
if ($Part -eq 'i') {
    # 14. The start message never comes, but the 15-minute job brings the app back
    Start-With -eye 100 -InBackground; Set-Receiver disable; Save-Phone
    try {
        Restart-Phone; Start-Sleep 45; Check 'without the message nothing runs yet' (-not (Test-Running))
        Phone cmd jobscheduler run -f $app 1 | Out-Null; $t = Wait-For { Test-Running } 15; Check 'the job starts it' ([bool]$t) "after $([math]::Round($t,1)) s"
        Open-App; Tap 'Settings'; 1..6 | ForEach-Object { Phone input swipe 540 1900 540 500 150 }; Phone input swipe 540 900 540 1500 600; Start-Sleep 1; $x = Get-Texts; Shot worked; Check 'settings say it worked' ($x -contains 'Worked after the last restart')
        # 15. Android refuses the job without the battery and cover permissions: that must not count as started
        Phone am force-stop $app; Phone dumpsys deviceidle whitelist "-$app" | Out-Null; Phone run-as $app rm shared_prefs/startup.xml
        Open-App; Phone input keyevent KEYCODE_HOME; Phone appops set $app SYSTEM_ALERT_WINDOW deny; Save-Phone; Restart-Phone -NoCover; Start-Sleep 40
        Phone cmd jobscheduler run -f $app 1 | Out-Null; Start-Sleep 4; $x = (Phone run-as $app cat shared_prefs/startup.xml) -join ''
        Check 'a refused start is not recorded as one' (-not (Test-Running) -and $x -match 'firstBoot' -and $x -notmatch 'startedInBoot') $x
    } finally { Set-Receiver enable; Phone dumpsys deviceidle whitelist "+$app" | Out-Null; Phone appops set $app SYSTEM_ALERT_WINDOW allow }
}
if ($Part -eq 'j') {
    # 16. An app the user chose holds the break; needs Usage access. The stand-in shares our package, so the phone's own Settings app is used.
    $chosen = 'com.android.settings'; Phone appops set $app GET_USAGE_STATS deny
    Start-With -eye 100 -settings @{ holdForApps = @($chosen) }; Start-Sleep 1; $x = Get-Texts; Shot usage
    Check 'asks for the permission once an app is chosen' ($x -contains 'See which app is open')
    Phone appops set $app GET_USAGE_STATS allow
    Start-With -eye 1194 -settings @{ holdForApps = @($chosen) }; $x = Get-Texts; Phone am start -a android.settings.SETTINGS | Out-Null; Start-Sleep 10
    $held = -not (Test-Cover); Phone cmd statusbar expand-notifications; Start-Sleep 1; $n = (Get-Texts | Where-Object { $_ -match 'Smart|break' }) -join ' / '; Phone cmd statusbar collapse
    Check 'chosen app holds the break' ($held -and $n -match 'waiting' -and $x -notcontains 'See which app is open') $n
    Phone am force-stop $chosen; Phone input keyevent KEYCODE_HOME; $t = Wait-For { Test-Cover } 40; Check 'break follows about 30 s after' ($t -gt 24) "after $([math]::Round($t,1)) s"
    Tap 'Skip'
}
if ($Part -eq 'k') {
    # 17. Choosing apps in the settings
    Phone appops set $app GET_USAGE_STATS allow
    Start-With -eye 100; Tap 'Settings'; Start-Sleep 1; 1..3 | ForEach-Object { if (-not (Find-Center 'Choose apps...')) { Phone input swipe 540 1700 540 900 300; Start-Sleep 1 } }
    Shot apps0; Tap 'Choose apps...'; Start-Sleep 3; Shot apps1; $c = Find-Center 'Search apps'; Phone input tap $c[0] $c[1]; Phone input text Setti; Phone input keyevent KEYCODE_BACK; Start-Sleep 1
    Tap 'Settings'; Shot apps2; Tap 'Done'; Start-Sleep 1; Shot apps3; Tap 'Save'; Start-Sleep 1; $s = (Read-Data settings.json) -join '' | ConvertFrom-Json
    Check 'chosen app is saved' (@($s.holdForApps) -contains 'com.android.settings') "$($s.holdForApps)"
}
if ($Part -eq 'l') {
    # 18. The battery setting, on a Pixel and on phones whose own battery manager keeps undoing it (pretended)
    function As-Maker([string]$maker) {
        Phone am force-stop $app; Phone run-as $app rm -f shared_prefs/startup.xml
        [IO.File]::WriteAllText("$own\startup.xml", "<?xml version='1.0' encoding='utf-8' standalone='yes' ?><map><string name=`"maker`">$maker</string></map>")
        & $adb -s $serial push "$own\startup.xml" /data/local/tmp/ 2>$null | Out-Null; Phone "run-as $app cp /data/local/tmp/startup.xml shared_prefs/startup.xml"
    }
    $item = 'Keep running in the background'
    try {
        As-Maker 'Google'; Phone dumpsys deviceidle whitelist "-$app" | Out-Null; Start-With -eye 100; $x = Get-Texts; Shot card
        Check 'Pixel: one item, one Allow button' ($x -contains $item -and $x -contains 'Allow' -and -not ($x -match 'turned it off|I have done this|Keep these'))
        Tap 'Allow'; Start-Sleep 2; $x = Get-Texts; Check 'Allow asks Android directly' ([bool]($x -match 'run in (the )?background')) (($x | Select-Object -First 4) -join ' / '); Tap 'Allow'; Start-Sleep 1; Check 'then the card is gone' (-not ((Get-Texts) -contains $item))
        As-Maker 'vivo'; Start-With -eye 100; $a = -not ((Get-Texts) -contains $item)
        Phone dumpsys deviceidle whitelist "-$app" | Out-Null; Phone input keyevent KEYCODE_HOME; Open-App; $x = Get-Texts; Shot vivo
        Check 'vivo: says when the phone turned it off' ($a -and [bool]($x -match 'turned it off again.*Background power'))
        Tap 'Allow'; Start-Sleep 2; $y = Get-Texts; Open-App; Check 'Allow opens the settings page, and it does not nag afterwards' ([bool]($y -match 'Force stop') -and -not ((Get-Texts) -contains $item))
        Phone "run-as $app sh -c 'kill -9 `$(pidof $app)'"; Start-Sleep 4; Open-App; Check 'asks again once the phone has stopped the app' ((Get-Texts) -contains $item)
        As-Maker 'Redmi'; Start-With -eye 100; $x = Get-Texts; Tap 'Allow'; Start-Sleep 2; $y = Get-Texts; Open-App
        Check 'Redmi: No restrictions, then quiet' ([bool]($x -match 'No restrictions') -and [bool]($y -match 'Force stop') -and -not ((Get-Texts) -contains $item))
        Tap 'Settings'; [void](Scroll-To 'Open settings: Unused apps'); Shot running; Check 'settings have the pages' ([bool](Find-Center 'Open settings: Battery'))
    } finally { Phone run-as $app rm -f shared_prefs/startup.xml; Phone dumpsys deviceidle whitelist "+$app" | Out-Null }
}
"errors:"; Phone logcat -d '*:E' | Select-String 'AndroidRuntime|E Recenter' | Select-Object -First 12
