# Manual eye breaks at normal speed: keyboard Skip and Snooze, mouse Skip after 50%, second launch during a break.
. "$PSScriptRoot\Lib.ps1"
try {
    Start-Watchdog 70
    $dir = New-Data 'cb' (Settings @(1200, 10)) (State 100 200 300) $null
    $p = Start-App $dir; $h = Main-Win $p; Start-Sleep 1; $u = Ui $h
    function Focused($c) { @(All-Elements (Ui $c) | ?{ $_.Current.HasKeyboardFocus } | %{ $_.Current.Name }) -join ',' }
    function Open-Eye { Invoke-El $u 'Eye break'; $c = Wait-Cover $p 5; if (-not $c) { throw 'no cover' }; $c }

    $c = Open-Eye; Start-Sleep -Milliseconds 1400
    $r1 = Send-Chord $p @(9); Start-Sleep -Milliseconds 150; $f1 = Focused $c
    $r2 = Send-Chord $p @(9); Start-Sleep -Milliseconds 150; $f2 = Focused $c
    $r3 = Send-Chord $p @(13)
    $gone = Wait-NoCover $p 2; Start-Sleep -Milliseconds 500
    $b = @(Read-Breaks $dir)
    Check 'Tab, Tab, Enter after 1 s skips' ([bool]$gone -and $b.Count -eq 1 -and $f2 -eq 'Skip') "focus after Tab='$f1', after 2nd Tab='$f2'; $(Fmt-Break $b[0])"
    Check 'manual skip below 50% = skipped; only eye reset' ($b[0].outcome -eq 'skipped' -and $b[0].source -eq 'manual') "$(Fmt-Break $b[0]) state $(Fmt-State (Read-State $dir))"
    Info 'keyboard block thread after close' "[$((([W]::ThreadNames($p.Id)) | ?{ $_ -match 'keyboard' }) -join ',')]"

    Start-Sleep 1
    $c = Open-Eye; Start-Sleep -Milliseconds 6200
    $p2 = Start-App $dir; $ex = $p2.WaitForExit(2500); Start-Sleep -Milliseconds 700
    $fg = [W]::GetForegroundWindow() -eq $c
    $pt = New-Object W+POINT; $pt.X = 100; $pt.Y = 100
    Check 'second launch during a break: cover stays on top' ($ex -and $fg -and [W]::GetAncestor([W]::WindowFromPoint($pt), 2) -eq $c) "secondExited=$ex coverForeground=$fg"
    if (Cover-Win $p) {
        $skip = Find-El (Ui $c) 'Skip (counts as partial)' 'Button'; $pos = Center $skip
        $res = Click-Cover $p $pos[0] $pos[1]
        [void](Wait-NoCover $p 2)
    }
    Start-Sleep -Milliseconds 500
    $b = @(Read-Breaks $dir)
    Check 'mouse click Skip after 50% = partial' ($b.Count -eq 2 -and $b[1].outcome -eq 'partial') "$res; $(Fmt-Break $b[-1])"

    Start-Sleep 1
    $c = Open-Eye; Start-Sleep -Milliseconds 1400
    $r1 = Send-Chord $p @(9); Start-Sleep -Milliseconds 150; $f1 = Focused $c
    $r2 = Send-Chord $p @(0x20)
    $gone = Wait-NoCover $p 2; Start-Sleep -Milliseconds 700
    $b = @(Read-Breaks $dir)
    Check 'Tab, Space = Snooze' ([bool]$gone -and $b.Count -eq 3 -and $b[-1].kind -eq 'snooze') "focus='$f1'; $(Fmt-Break $b[-1])"
    $t = Texts $u
    Check 'dashboard shows snooze countdown' ([bool]($t -match 'snoozed')) (($t -match 'snoozed|^\d+:\d\d') -join ',')
} finally { Stop-Test }
