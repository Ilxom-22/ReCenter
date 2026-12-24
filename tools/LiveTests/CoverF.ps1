# Memory across ten one-second breaks (speed 60), then one minute idle.
. "$PSScriptRoot\Lib.ps1"
try {
    Start-Watchdog 150
    $dir = New-Data 'cf' (Settings @(7200, 60) @(14400, 1800) @(28800, 3600)) $null $null
    $p = Start-App $dir @('--speed', '60'); $h = Main-Win $p; Start-Sleep 5; $u = Ui $h
    function Mem { $p.Refresh(); $pws = (Get-CimInstance Win32_PerfFormattedData_PerfProc_Process -Filter "IDProcess=$($p.Id)").WorkingSetPrivate
        "private={0:N0}MB ws={1:N0}MB privateWS={2:N0}MB handles={3} gdi={4} user={5}" -f ($p.PrivateMemorySize64/1MB), ($p.WorkingSet64/1MB), ($pws/1MB), $p.HandleCount, [W]::GetGuiResources($p.Handle,0), [W]::GetGuiResources($p.Handle,1) }
    Info 'before any break' (Mem)
    for ($i = 1; $i -le 10; $i++) {
        Invoke-El $u 'Eye break'
        [void](Wait-Cover $p 3); [void](Wait-NoCover $p 6); Start-Sleep -Milliseconds 700
        if ($i -in 1, 2, 5, 10) { Info "after break $i" (Mem) }
    }
    Info 'records' "$(@(Read-Breaks $dir | ?{ $_.outcome -eq 'full' }).Count) full"
    Start-Sleep 45
    Info '45 s after last break, dashboard visible' (Mem)
    $u.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close(); Start-Sleep 20
    Info '20 s after hiding' (Mem)
} finally { Stop-Test }
