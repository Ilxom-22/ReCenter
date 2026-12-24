# Acceptance 1 on default intervals and lengths at speed 1000 (breaks flash for well under a second).
. "$PSScriptRoot\Lib.ps1"
try {
    Start-Watchdog 45
    $st = Settings   # PRD defaults, chime off
    $dir = New-Data 'ce' $st $null $null
    $p = Start-App $dir @('--speed', '1000', '--minimized')
    $sw = [Diagnostics.Stopwatch]::StartNew()
    [void](Wait-Until { @(Read-Events $dir | ?{ $_.kind -eq 'break' -and $_.type -eq 'long' }).Count -ge 1 } 30 100)
    $took = $sw.Elapsed.TotalSeconds
    Stop-App $p
    $active = 0; $rows = @()
    foreach ($e in Read-Events $dir) {
        if ($e.kind -eq 'active') { $active += $e.seconds; continue }
        $rows += "{0}@{1:N1}min({2} {3}s)" -f $e.type, ($active / 60), $e.outcome, $e.lengthSeconds
        if ($e.type -eq 'long') { break }
    }
    Info 'sequence by active time' "$($rows -join ', ') [$([math]::Round($took,1)) s real]"
    $got = ($rows | %{ $_ -replace '\(.*', '' }) -join ' '
    $want = 'eye@20.0min eye@40.0min move@60.0min eye@80.0min eye@100.0min move@120.0min eye@140.0min long@150.0min'
    Check 'acc1 live: eye 20/50 s, move at 60 replaces eye, long at 150' ($got -eq $want -and $rows[0] -match 'full 50s') "got: $got"
} finally { Stop-Test }
