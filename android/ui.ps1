# Helpers for driving the app on our own emulator: . .\ui.ps1
. "$PSScriptRoot\env.ps1"
$app = 'com.eyerest.app.debug'
$shots = "$own\shots"; New-Item -ItemType Directory -Force $shots | Out-Null
function Phone { & $adb -s $serial shell @args }
function Get-Ui { Phone uiautomator dump /sdcard/u.xml 2>$null | Out-Null; & $adb -s $serial pull /sdcard/u.xml "$own\u.xml" 2>$null | Out-Null; ([xml][IO.File]::ReadAllText("$own\u.xml")).SelectNodes('//node') }
function Get-Texts { @(Get-Ui | ForEach-Object { $_.text; $_.'content-desc' } | Where-Object { $_ }) }
function Find-Center([string]$text) { $n = @(Get-Ui | Where-Object { $_.text -eq $text -or $_.'content-desc' -eq $text })[0]; if (-not $n) { return }; $m = [regex]::Matches($n.bounds, '\d+') | ForEach-Object { [int]$_.Value }; @([int](($m[0] + $m[2]) / 2), [int](($m[1] + $m[3]) / 2)) }
function Tap([string]$text) { $c = Find-Center $text; if (-not $c) { "NOT FOUND: $text"; return }; Phone input tap $c[0] $c[1]; Start-Sleep -Milliseconds 500 }
function Scroll-To([string]$text) { foreach ($i in 1..9) { if (Find-Center $text) { return $true }; Phone input swipe 540 1700 540 1100 400; Start-Sleep -Milliseconds 700 }; $false }
function Shot([string]$name) { Phone screencap -p /sdcard/s.png; & $adb -s $serial pull /sdcard/s.png "$shots\$name.png" 2>$null | Out-Null }
function Test-Cover { [bool](Phone dumpsys window windows | Select-String 'Recenter break\}') }
function Wait-For([scriptblock]$test, [double]$seconds) { $w = [Diagnostics.Stopwatch]::StartNew(); while ($w.Elapsed.TotalSeconds -lt $seconds) { if (& $test) { return $w.Elapsed.TotalSeconds }; Start-Sleep -Milliseconds 150 }; $null }
function Read-Data([string]$file) { Phone run-as $app cat "files/data/$file" }
function Get-Breaks { @(Read-Data events.jsonl | Where-Object { $_ -match '"kind":"(break|snooze)"' } | ForEach-Object { $_ | ConvertFrom-Json }) }
function Fmt($b) { if ($b.kind -eq 'snooze') { "snooze:$($b.type)" } else { "$($b.type)/$($b.outcome)/$($b.source) $($b.elapsedSeconds) of $($b.lengthSeconds)" } }
# Stops the app, writes its files and starts it again.
function Start-With([int]$eye = 0, [int]$move = 0, [int]$long = 0, [hashtable]$settings = @{}, [string[]]$events = @(), [switch]$InBackground) {
    Phone am force-stop $app; Phone appops set $app AUTO_REVOKE_PERMISSIONS_IF_UNUSED ignore
    $s = [ordered]@{ eye = @{ enabled = $true; intervalSeconds = 1200; lengthSeconds = 10 }; move = @{ enabled = $true; intervalSeconds = 3600; lengthSeconds = 60 }; long = @{ enabled = $true; intervalSeconds = 9000; lengthSeconds = 300 } }
    foreach ($k in $settings.Keys) { $s[$k] = $settings[$k] }
    $state = @{ activeSeconds = @{ eye = $eye; move = $move; long = $long }; pauses = @{}; lastHeartbeat = ((Phone date '+%Y-%m-%dT%H:%M:%SZ' -u) -join '').Trim() }
    foreach ($f in @{ 'settings.json' = ($s | ConvertTo-Json -Depth 4); 'state.json' = ($state | ConvertTo-Json -Depth 4); 'events.jsonl' = (($events -join "`n") + "`n") }.GetEnumerator()) {
        [IO.File]::WriteAllText("$own\$($f.Key)", $f.Value)
        & $adb -s $serial push "$own\$($f.Key)" /data/local/tmp/ 2>$null | Out-Null
        Phone "run-as $app mkdir -p files/data; run-as $app cp /data/local/tmp/$($f.Key) files/data/$($f.Key)"
    }
    Phone am start -W -n "$app/com.eyerest.app.ui.MainActivity" | Out-Null
    if ($InBackground) { Phone input keyevent KEYCODE_HOME }
}
function Test-Running { [bool]((Phone dumpsys activity services $app) -match 'isForeground=true') }
function Open-App { Phone am start -W -n "$app/com.eyerest.app.ui.MainActivity" | Out-Null; Start-Sleep 2 }
function Set-Receiver([string]$what) { & $adb -s $serial root | Out-Null; Start-Sleep 3; Phone pm $what "$app/com.eyerest.app.StartReceiver" | Out-Null }
# Android writes such changes to disk about 10 seconds later, and the test restart is abrupt.
function Save-Phone { Start-Sleep 14; Phone sync }
# The emulator can lose the permission to draw over other apps when it restarts.
function Restart-Phone([switch]$NoCover) { & $adb -s $serial reboot; Start-Sleep 12; [void](Wait-For { ((Phone getprop sys.boot_completed) -join '') -match '1' } 100); if (-not $NoCover) { Phone appops set $app SYSTEM_ALERT_WINDOW allow }; Phone appops set $app AUTO_REVOKE_PERMISSIONS_IF_UNUSED ignore; Phone wm dismiss-keyguard }
$script:results = @()
function Check([string]$name, [bool]$ok, [string]$evidence = '') { "$(if ($ok) { 'PASS' } else { 'FAIL' }) | $name | $evidence" }
