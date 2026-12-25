# Dashboard, settings, window and instance behaviour. No break screen.
. "$PSScriptRoot\Lib.ps1"
try {
    Start-Watchdog 180
    # fresh start, no files
    $dir = New-Data 'ui' $null $null $null
    $p = Start-App $dir
    $h = Main-Win $p
    Check 'fresh start opens window' ([bool]$h) "hwnd=$h"
    Start-Sleep 2
    $u = Ui $h
    $t = Texts $u
    Info 'fresh dashboard texts' ($t -join ' ; ')
    Check 'acc1 fresh: next eye ~20:00' ([bool]($t -match '^(19:5\d|20:00)$')) (($t -match '^\d+:\d\d') -join ',')
    Check 'acc1 fresh: move ~1:00 h long ~2:30 h' (($t -match '^(59:5\d|1:00 h)$').Count -ge 1 -and ($t -match '^(2:29 h|2:30 h)$').Count -ge 1) (($t -match '^\d+:\d\d') -join ',')
    foreach ($b in 'Eye break', 'Move break', 'Long break', 'Pause breaks') { Check "dashboard button $b" ([bool](Find-El $u $b 'Button')) '' }

    # pause one type for 30 min: counter freezes, others run
    Invoke-El $u 'Pause breaks'; Start-Sleep -Milliseconds 400
    Invoke-El $u 'Eye' 'RadioButton'; Invoke-El $u 'Pause for 30 min'; Start-Sleep 1
    $s = Read-State $dir
    $until = if ($s.pauses.eye) { ([DateTimeOffset]$s.pauses.eye.until - [DateTimeOffset]::Now).TotalMinutes }
    Check 'pause eye 30 min saved' ($until -gt 29 -and $until -le 30 -and -not $s.pauses.move) "eye until +$until min; move=$($s.pauses.move)"
    $a = Texts $u; Start-Sleep 3; $b = Texts $u
    $move1 = ($a -match '^(5\d):\d\d$')[0]; $move2 = ($b -match '^(5\d):\d\d$')[0]
    Check 'paused type shows Paused, others keep counting' (($b -contains 'Paused') -and $move1 -ne $move2) "move $move1 -> $move2; $(($b -match 'paused') -join '/')"
    Invoke-El $u 'Resume eye breaks'; Start-Sleep 1
    Check 'resume eye' (-not (Read-State $dir).pauses.eye) ''
    # pause all until resumed
    Invoke-El $u 'Pause breaks'; Start-Sleep -Milliseconds 400; Invoke-El $u 'Pause until resumed'; Start-Sleep 1
    $a = Texts $u; $e1 = Read-State $dir
    Check 'pause all until resumed' ($a -contains 'Breaks are paused') (($a -match 'aused') -join '/')
    Invoke-El $u 'Resume all breaks'; Start-Sleep 1
    Check 'resume all' (-not (Read-State $dir).pauses.eye -and -not (Read-State $dir).pauses.long) ''

    # settings
    Invoke-El $u 'Settings' 'RadioButton'; Start-Sleep -Milliseconds 800
    $names = @(All-Elements $u | ?{ $_.Current.ControlType -eq [Windows.Automation.ControlType]::Edit } | %{ $_.Current.Name })
    Info 'settings edits' ($names -join ' ; ')
    $ei = 'Eye break interval, custom value in minutes or hours and minutes'; $el = 'Eye break length, custom value in seconds'
    $mi = 'Move break interval, custom value in minutes or hours and minutes'; $ml = 'Move break length, custom value in minutes or hours and minutes'
    $li = 'Long break interval, custom value in minutes or hours and minutes'; $ll = 'Long break length, custom value in minutes or hours and minutes'
    Check 'settings defaults shown' ((Get-Val $u $ei) -eq '20' -and (Get-Val $u $el) -eq '50' -and (Get-Val $u $mi) -eq '1:00' -and (Get-Val $u $li) -eq '2:30' -and (Get-Val $u $ll) -eq '15') "$(Get-Val $u $ei)/$(Get-Val $u $el) $(Get-Val $u $mi)/$(Get-Val $u $ml) $(Get-Val $u $li)/$(Get-Val $u $ll)"

    function Try-Invalid($label, $field, $value, $orig) {
        $before = if (Test-Path "$dir\settings.json") { Get-Content "$dir\settings.json" -Raw }
        Set-Val $u $field $value; Start-Sleep -Milliseconds 200
        $save = Find-El $u 'Save' 'Button'
        if ($save.Current.IsEnabled) { Invoke-El $u 'Save'; Start-Sleep -Milliseconds 500 }
        $msg = (Texts $u | ?{ $_ -match 'must|enter a number|enter minutes' }) -join ' / '
        $after = if (Test-Path "$dir\settings.json") { Get-Content "$dir\settings.json" -Raw }
        Check "invalid rejected: $label" ([bool]$msg -and $before -eq $after) "message='$msg' saveEnabled=$($save.Current.IsEnabled) fileUnchanged=$($before -eq $after)"
        Set-Val $u $field $orig; Start-Sleep -Milliseconds 200
    }
    Try-Invalid 'eye interval 0' $ei '0' '20'
    Try-Invalid 'eye interval 121' $ei '121' '20'
    Try-Invalid 'eye length 9' $el '9' '50'
    Try-Invalid 'eye length abc' $el 'abc' '50'
    Try-Invalid 'eye length empty' $el '' '50'
    Try-Invalid 'eye length -20' $el '-20' '50'
    Try-Invalid 'move interval 9' $mi '9' '1:00'
    Try-Invalid 'move length 31' $ml '31' '5'
    Try-Invalid 'long interval 481' $li '481' '2:30'
    Try-Invalid 'long interval 2:75' $li '2:75' '2:30'
    Try-Invalid 'long length 4' $ll '4' '15'
    Try-Invalid 'eye 300s >= move 5min' $el '300' '50'
    Try-Invalid 'move 20 >= long 15' $ml '20' '5'

    Set-Val $u $ei '30'; Set-Val $u $el '20'; Set-Val $u $mi '45'; Set-Val $u $ll '12'
    Invoke-El $u 'Chime when a break starts and ends' 'CheckBox'
    Invoke-El $u 'Long break enabled' 'CheckBox'
    Invoke-El $u 'Save'; Start-Sleep 1
    $s = Get-Content "$dir\settings.json" -Raw | ConvertFrom-Json
    Check 'valid settings saved' ($s.eye.intervalSeconds -eq 1800 -and $s.eye.lengthSeconds -eq 20 -and $s.move.intervalSeconds -eq 2700 -and $s.long.lengthSeconds -eq 720 -and -not $s.long.enabled -and -not $s.chimeEnabled) "eye $($s.eye.intervalSeconds)/$($s.eye.lengthSeconds) move $($s.move.intervalSeconds) long $($s.long.enabled)/$($s.long.lengthSeconds) chime $($s.chimeEnabled)"
    Invoke-El $u 'Dashboard' 'RadioButton'; Start-Sleep 1
    $t = Texts $u; if ($t -notcontains 'Off') { "INFO | first look was old: $(($t -match '^\d+:\d\d') -join ',')"; Start-Sleep 2; $t = Texts $u }
    Check 'changed interval applies to dashboard' ([bool]($t -match '^(2[0-9]:\d\d)$') -and ($t -contains 'Off')) (($t -match '^(\d+:\d\d|Off)') -join ',')

    # close hides, second launch reopens, one process
    $u.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close(); Start-Sleep 1
    Check 'close hides window, process stays' (-not (Main-Win $p 0.3) -and -not $p.HasExited) "visible=$([bool](Main-Win $p 0.3)) exited=$($p.HasExited)"
    $p2 = Start-App $dir
    $exited = $p2.WaitForExit(10000)
    $h2 = Main-Win $p 5
    Check 'second launch reopens first window and exits' ($exited -and [bool]$h2) "secondExited=$exited firstVisible=$([bool]$h2)"
    $mine = @(Get-CimInstance Win32_Process -Filter "Name='Recenter.exe'" | ?{ $_.CommandLine -like "*$dir*" })
    Check 'only one process for data dir' ($mine.Count -eq 1) "count=$($mine.Count)"
    $net = @(Get-NetTCPConnection -OwningProcess $p.Id -ErrorAction SilentlyContinue) + @(Get-NetUDPEndpoint -OwningProcess $p.Id -ErrorAction SilentlyContinue)
    Check 'acc10 no TCP/UDP endpoints' ($net.Count -eq 0) "endpoints=$($net.Count)"

    # persistence over restart
    Stop-App $p
    $p = Start-App $dir; $h = Main-Win $p; $u = Ui $h
    Invoke-El $u 'Settings' 'RadioButton'; Start-Sleep -Milliseconds 800
    Check 'settings persist over restart' ((Get-Val $u $ei) -eq '30' -and (Get-Val $u $el) -eq '20' -and (Get-Val $u $ll) -eq '12') "$(Get-Val $u $ei)/$(Get-Val $u $el)/$(Get-Val $u $ll)"
    Stop-App $p

    # --minimized
    $p = Start-App (New-Data 'min' $null $null $null) @('--minimized')
    Start-Sleep 4
    Check '--minimized shows no window' (@([W]::Windows($p.Id, $null)).Count -eq 0 -and -not $p.HasExited) "visibleWindows=$(@([W]::Windows($p.Id,$null)).Count)"
    Stop-App $p

    # history, stats, delete
    $ev = @()
    $now = [DateTimeOffset]::Now
    function Br($min, $type, $out) { '{"kind":"break","at":"' + $now.AddMinutes(-$min).ToString('o') + '","type":"' + $type + '","outcome":"' + $out + '","source":"scheduled","elapsedSeconds":30,"lengthSeconds":50}' }
    function Sn($min) { '{"kind":"snooze","at":"' + $now.AddMinutes(-$min).ToString('o') + '","type":"eye"}' }
    $ev += '{"kind":"active","at":"' + $now.AddMinutes(-40).ToString('o') + '","seconds":600}'
    $ev += (Br 39 'eye' 'full'), (Br 38 'eye' 'partial'), (Br 37 'eye' 'skipped'), (Br 36 'eye' 'skipped'), (Br 35 'move' 'skipped')
    $ev += (Sn 30), (Sn 20), (Sn 10)
    $dir = New-Data 'hist' (Settings) (State) $ev
    $p = Start-App $dir; $h = Main-Win $p; $u = Ui $h; Start-Sleep 2
    $t = Texts $u
    Info 'history dashboard texts' ($t -join ' ; ')
    Check 'stats: taken 2 of 5' ($t -contains 'Breaks taken: 2 of 5') (($t -match 'Breaks taken') -join ',')
    Check 'stats: skipped 3 snoozed 3' (($t -contains 'Skipped: 3') -and ($t -contains 'Snoozed: 3')) (($t -match '^(Skipped|Snoozed):') -join ',')
    Check 'attention: fewer than half + snoozes' ([bool]($t -match 'taken 2 of 5') -and [bool]($t -match 'snoozed 3 times')) (($t -match '^You') -join ' / ')
    Invoke-El $u 'Settings' 'RadioButton'; Start-Sleep -Milliseconds 800
    Invoke-El $u 'Delete all history...'; Start-Sleep -Milliseconds 600
    Check 'delete asks for confirmation first' ((Test-Path "$dir\events.jsonl") -and [bool](Find-El $u 'Delete permanently' 'Button')) "fileExists=$(Test-Path "$dir\events.jsonl")"
    Invoke-El $u 'Keep history'; Start-Sleep -Milliseconds 400
    Check 'keep history keeps file' (@(Read-Events $dir).Count -ge 9) "lines=$(@(Read-Events $dir).Count)"
    Invoke-El $u 'Delete all history...'; Start-Sleep -Milliseconds 600; Invoke-El $u 'Delete permanently'; Start-Sleep 1
    Check 'delete history removes records' (@(Read-Breaks $dir).Count -eq 0) "breakRecords=$(@(Read-Breaks $dir).Count)"
    Invoke-El $u 'Dashboard' 'RadioButton'; Start-Sleep 1; $t = Texts $u
    Check 'dashboard cleared after delete' ($t -contains 'Breaks taken: None yet') (($t -match 'Breaks taken|Snoozed') -join ',')
} finally { Stop-Test }
