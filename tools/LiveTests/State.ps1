# Restart gaps (T8), pause persistence and expiry (T9), T3 merging on the dashboard. No break screen.
. "$PSScriptRoot\Lib.ps1"
try {
    Start-Watchdog 180
    foreach ($case in @(@(20, 'eye=500 move=600 long=700'), @(30, 'eye=0 move=600 long=700'), @(120, 'eye=0 move=600 long=700'), @(420, 'eye=0 move=0 long=700'), @(2400, 'eye=0 move=0 long=0'))) {
        $dir = New-Data 't8' (Settings) (State 500 600 700 @{} $case[0]) $null
        $p = Start-App $dir; $h = Main-Win $p; Start-Sleep 1; $u = Ui $h
        $t = (Texts $u | ?{ $_ -match '^\d+:\d\d( h)?$' }) -join '; '
        $m = [regex]::Match($case[1], 'eye=(\d+) move=(\d+) long=(\d+)')
        $left = @((1200 - [int]$m.Groups[1].Value), (3600 - [int]$m.Groups[2].Value), (9000 - [int]$m.Groups[3].Value))
        # "h:mm h" drops the seconds, so such a value covers the whole minute above it.
        $shown = @($t -split '; ' | %{ $x = 0; ($_ -replace ' h$') -split ':' | %{ $x = $x * 60 + [int]$_ }; if ($_ -match ' h$') { @{ low = $x * 60; high = $x * 60 + 59 } } else { @{ low = $x; high = $x } } })
        $ok = $shown.Count -ge 4
        for ($i = 0; $i -lt 3 -and $ok; $i++) { if ($left[$i] -lt $shown[$i + 1].low - 12 -or $left[$i] -gt $shown[$i + 1].high + 12) { $ok = $false } }
        Check "T8 gap $($case[0]) s -> $($case[1])" ($ok -and @(Read-Breaks $dir).Count -eq 0) "countdowns(next,eye,move,long)=$t breakRecords=$(@(Read-Breaks $dir).Count)"
        Stop-App $p
    }

    $dir = New-Data 'rot' (Settings) (State 100 100 100) $null
    $p = Start-App $dir; $h = Main-Win $p; Start-Sleep 1; $u = Ui $h
    Invoke-El $u 'Pause breaks'; Start-Sleep -Milliseconds 400; Invoke-El $u 'Pause for the rest of today'; Start-Sleep 1
    $s = Read-State $dir
    $mid = [DateTime]::Today.AddDays(1)
    Check 'acc5 rest of today: until = local midnight' ([DateTimeOffset]::Parse(($s.pauses.eye.until | Get-Date -Format o)).LocalDateTime -eq $mid -and [bool]$s.pauses.move -and [bool]$s.pauses.long) "until=$($s.pauses.eye.until | Get-Date -Format o)"
    Stop-App $p
    $p = Start-App $dir; $h = Main-Win $p; Start-Sleep 2; $u = Ui $h
    $a = Texts $u
    Check 'acc5 pause survives restart' (($a -contains 'Breaks are paused') -and [bool]($a -match 'rest of today')) (($a -match 'aused') -join '/')
    Stop-App $p

    # expiry: preset an end time a few seconds ahead
    $dir = New-Data 'exp' (Settings) (State 100 100 100 @{ eye = @{ until = (Now-Iso 9) }; move = @{ until = (Now-Iso 9) }; long = @{ until = (Now-Iso 9) } }) $null
    $p = Start-App $dir; $h = Main-Win $p; Start-Sleep 2; $u = Ui $h
    $a = Texts $u; Start-Sleep 10; $b = Texts $u
    Check 'pause ends at its end time' (($a -contains 'Breaks are paused') -and -not ($b -contains 'Breaks are paused') -and [bool]($b -match '^Eye break in$')) "before: $(($a -match 'aused|^Next| break in$') -join '/'); after: $(($b -match 'aused|^Next| break in$') -join '/')"
    Stop-App $p

    # midnight reached by accelerated clock: rest-of-today pause must end
    $secs = ([DateTime]::Today.AddDays(1) - [DateTime]::Now).TotalSeconds
    $speed = [math]::Min(1000, [math]::Ceiling($secs / 12))
    $u0 = (New-Object DateTimeOffset ([DateTime]::Today.AddDays(1))).ToString('o')
    $st = Settings @(7200, 300) @(14400, 1800) @(28800, 3600)
    $dir = New-Data 'mid' $st (State 100 100 100 @{ eye = @{ until = $u0 }; move = @{ until = $u0 }; long = @{ until = $u0 } }) $null
    if ($secs / $speed -lt 40) {
        $p = Start-App $dir @('--speed', "$speed"); $h = Main-Win $p; Start-Sleep 2; $u = Ui $h
        $a = Texts $u
        $gone = Wait-Until { -not ((Texts $u) -contains 'Breaks are paused') } ($secs / $speed + 4) 200
        Check 'acc5 rest-of-today pause ends at midnight (accelerated)' (($a -contains 'Breaks are paused') -and [bool]$gone) "speed=$speed secondsToMidnight=$([int]$secs) resumed=$([bool]$gone)"
        Stop-App $p
    } else { Info 'midnight' 'skipped: too far' }

    # T3 merge as predicted on the dashboard
    $dir = New-Data 't3' (Settings) (State 1150 3500 0) $null
    $p = Start-App $dir; $h = Main-Win $p; Start-Sleep 1; $u = Ui $h
    $a = Texts $u
    Check 'T3 eye due in 50 s, move in 100 s -> next is move' ([bool]($a -match '^Move break in$')) (($a -match '^Next| break in$|^\d+:\d\d') -join ',')
    Stop-App $p
} finally { Stop-Test }
