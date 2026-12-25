# Acceptance 7: killing the app mid-break uncovers the screen at once and brings back the window that was there.
# (That a completed break survives a kill is checked at the end of CoverA.ps1.)
. "$PSScriptRoot\Lib.ps1"
function Owner { $pt = New-Object W+POINT; $pt.X = 960; $pt.Y = 600
    $w = [W]::GetAncestor([W]::WindowFromPoint($pt), 2); $id = 0; [void][Diag]::GetWindowThreadProcessId($w, [ref]$id)
    "hwnd=$w pid=$id process=$((Get-Process -Id $id -EA SilentlyContinue).ProcessName)" }
Add-Type 'using System; using System.Runtime.InteropServices; public class Diag { [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out int p); [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h); }'
try {
    Start-Watchdog 50
    $dir = New-Data 'kd' (Settings @(60, 10)) (State 55 48 48) $null
    $before = Owner
    $p = Start-App $dir @('--minimized')
    $c = Wait-Cover $p 20; if (-not $c) { throw 'no cover' }
    Start-Sleep 2; $during = Owner
    Stop-Process -Id $p.Id -Force; $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt 300) { Start-Sleep -Milliseconds 10 }
    $after = Owner
    Check 'acc7 kill mid-break: cover gone, previous window back' ($during -match 'Recenter' -and $after -eq $before -and -not [Diag]::IsWindow($c)) "before=[$before] during=[$during] after=[$after]"
} finally { Stop-Test }
