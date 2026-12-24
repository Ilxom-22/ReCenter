# Speed 60: outcomes and counters per type, snooze return, full completion, manual start while paused.
. "$PSScriptRoot\Lib.ps1"
try {
    Start-Watchdog 90
    $dir = New-Data 'cc' (Settings @(7200, 300) @(14400, 360) @(28800, 480)) (State 1000 2000 3000) $null
    $p = Start-App $dir @('--speed', '60'); $h = Main-Win $p; Start-Sleep -Milliseconds 800; $u = Ui $h
    function Save-Now { Invoke-El $u 'Pause breaks'; Start-Sleep -Milliseconds 150; Invoke-El $u 'Pause for 30 min'; Start-Sleep -Milliseconds 200; Invoke-El $u 'Resume all breaks'; Start-Sleep -Milliseconds 200; Read-State $dir }
    # starts a break, presses a button after the given real seconds (0 = let it finish)
    function Run-Break($type, [double]$after, [string]$button = 'Skip') {
        $before = Read-State $dir
        Invoke-El $u "$type break"
        $c = Wait-Cover $p 3; if (-not $c) { throw "no cover for $type" }
        $sw = [Diagnostics.Stopwatch]::StartNew()
        if ($after -gt 0) {
            $cu = Ui $c
            Start-Sleep -Milliseconds ([int]($after * 1000))
            $name = if ($button -eq 'Skip') { (Texts $cu | ?{ $_ -like 'Skip*' })[0] } else { $button }
            Invoke-El $cu $name
        }
        [void](Wait-NoCover $p 12)
        $script:dur = $sw.Elapsed.TotalSeconds
        Start-Sleep -Milliseconds 300
    }
    $s0 = Save-Now; Info 'start counters' (Fmt-State $s0)

    Run-Break 'Eye' 1.2; $b = @(Read-Breaks $dir)[-1]; $s = Read-State $dir
    Check 'eye skip <50%: skipped, only eye reset' ($b.outcome -eq 'skipped' -and $s.activeSeconds.eye -lt 100 -and $s.activeSeconds.move -ge 2000 -and $s.activeSeconds.long -ge 3000) "$(Fmt-Break $b) state $(Fmt-State $s)"

    Start-Sleep 2
    $x = Save-Now
    Run-Break 'Eye' 2.6; $b = @(Read-Breaks $dir)[-1]; $s = Read-State $dir
    Check 'eye skip >50%: partial, only eye reset' ($b.outcome -eq 'partial' -and $s.activeSeconds.eye -lt 30 -and $s.activeSeconds.move -ge 2000) "$(Fmt-Break $b) state before $(Fmt-State $x) after $(Fmt-State $s)"

    Start-Sleep 2
    $x = Save-Now
    Run-Break 'Move' 1.3; $b = @(Read-Breaks $dir)[-1]; $s = Read-State $dir
    Check 'move skip <50%: skipped, move reset, eye and long kept' ($b.type -eq 'move' -and $b.outcome -eq 'skipped' -and $s.activeSeconds.move -lt 30 -and $s.activeSeconds.eye -ge $x.activeSeconds.eye -and $x.activeSeconds.eye -gt 60 -and $s.activeSeconds.long -ge 3000) "$(Fmt-Break $b) before $(Fmt-State $x) after $(Fmt-State $s)"

    Start-Sleep 2
    $x = Save-Now
    Run-Break 'Move' 0; $b = @(Read-Breaks $dir)[-1]; $d = $script:dur
    Info 'state.json right after natural completion' (Fmt-State (Read-State $dir))
    $s = Save-Now
    Check 'move full: move and eye reset, long kept' ($b.outcome -eq 'full' -and $b.elapsedSeconds -eq 360 -and $s.activeSeconds.move -lt 120 -and $s.activeSeconds.eye -lt 120 -and $s.activeSeconds.long -ge 3000) "$(Fmt-Break $b) cover=$([math]::Round($d,1)) s real; after $(Fmt-State $s)"

    Run-Break 'Long' 4.8; $b = @(Read-Breaks $dir)[-1]; $s = Read-State $dir
    Check 'long skip >=50%: partial, all reset' ($b.type -eq 'long' -and $b.outcome -eq 'partial' -and $s.activeSeconds.long -lt 30 -and $s.activeSeconds.move -lt 30) "$(Fmt-Break $b) after $(Fmt-State $s)"

    # pause everything, then a manual start still works
    Invoke-El $u 'Pause breaks'; Start-Sleep -Milliseconds 150; Invoke-El $u 'Pause until resumed'; Start-Sleep -Milliseconds 300
    $n = @(Read-Breaks $dir).Count
    Run-Break 'Eye' 1.3 'Snooze 5 min'
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $b = @(Read-Breaks $dir)[-1]
    Check 'manual start while paused, then snooze' (@(Read-Breaks $dir).Count -eq $n + 1 -and $b.kind -eq 'snooze') (Fmt-Break $b)
    $c = Wait-Cover $p 8; $back = $sw.Elapsed.TotalSeconds
    if ($c) {
        $rem = (Texts (Ui $c) | ?{ $_ -match '^Time remaining' })[0]
        Check 'snooze returns after 5 min (5 s at speed 60)' ([math]::Abs($back - 4.7) -le 1.5) "returned after $([math]::Round($back,1)) s real (+0.3 s settle); first reading '$rem' of 5:00 length"
        [void](Wait-NoCover $p 10); $life = $sw.Elapsed.TotalSeconds - $back
        Start-Sleep -Milliseconds 400; $b = @(Read-Breaks $dir)[-1]
        Check 'returned break runs full length and completes' ($b.outcome -eq 'full' -and $b.elapsedSeconds -eq 300 -and $b.source -eq 'manual') "$(Fmt-Break $b); cover=$([math]::Round($life,1)) s real"
    } else { Check 'snooze returns' $false 'no cover within 8 s' }
    Info 'all records' ((@(Read-Breaks $dir) | %{ Fmt-Break $_ }) -join ', ')
    Invoke-El $u 'Resume all breaks'; Start-Sleep 1
    $p.Refresh(); Info 'after 7 covers' "private=$([math]::Round($p.PrivateMemorySize64/1MB,1)) MB handles=$($p.HandleCount) gdi=$([W]::GetGuiResources($p.Handle,0)) user=$([W]::GetGuiResources($p.Handle,1))"
} finally { Stop-Test }
