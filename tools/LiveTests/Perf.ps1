# CPU and memory, dashboard visible and hidden, plus a longer accelerated run. No break screen.
. "$PSScriptRoot\Lib.ps1"
try {
    Start-Watchdog 420
    function Sample($p, $label) {
        $p.Refresh()
        [pscustomobject]@{ label = $label; t = [DateTime]::Now; cpu = $p.TotalProcessorTime.TotalSeconds
            priv = [math]::Round($p.PrivateMemorySize64 / 1MB, 1); ws = [math]::Round($p.WorkingSet64 / 1MB, 1); h = $p.HandleCount
            gdi = [W]::GetGuiResources($p.Handle, 0); user = [W]::GetGuiResources($p.Handle, 1); th = $p.Threads.Count }
    }
    $normal = New-Data 'perfv' (Settings) (State) $null
    $hidden = New-Data 'perfh' (Settings) (State) $null
    $fast = New-Data 'perff' (Settings -enabled $false) $null $null
    $pv = Start-App $normal; $ph = Start-App $hidden @('--minimized'); $pf = Start-App $fast @('--speed', '1000')
    [void](Main-Win $pv); [void](Main-Win $pf)
    Start-Sleep 15
    $a = @((Sample $pv 'visible'), (Sample $ph 'hidden'), (Sample $pf 'fast'))
    Start-Sleep 60
    $b = @((Sample $pv 'visible'), (Sample $ph 'hidden'), (Sample $pf 'fast'))
    $cores = [Environment]::ProcessorCount
    for ($i = 0; $i -lt 3; $i++) {
        $pct = ($b[$i].cpu - $a[$i].cpu) / ($b[$i].t - $a[$i].t).TotalSeconds * 100
        $e = "cpu={0:N2}% of one core ({1:N3}% of {2} cores) private {3}->{4} MB ws={5} MB handles {6}->{7} gdi {8}->{9} user {10}->{11}" -f $pct, ($pct / $cores), $cores, $a[$i].priv, $b[$i].priv, $b[$i].ws, $a[$i].h, $b[$i].h, $a[$i].gdi, $b[$i].gdi, $a[$i].user, $b[$i].user
        Check "acc11 $($a[$i].label): under 1% CPU and 150 MB" (($pct / $cores) -lt 1 -and $b[$i].priv -lt 150) $e
    }
    for ($k = 1; $k -le 5; $k++) {
        Start-Sleep 40
        foreach ($s in (Sample $pf 'fast'), (Sample $pv 'visible')) { Info "series $($s.label) t+$(75 + 40*$k)s" "private=$($s.priv) ws=$($s.ws) handles=$($s.h) gdi=$($s.gdi) user=$($s.user) threads=$($s.th)" }
    }
    Info 'fast run data' "events=$((Get-Item "$fast\events.jsonl").Length) bytes"
} finally { Stop-Test }
