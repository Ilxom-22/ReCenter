# T12 with a real full-screen window (black, about 12 s) and real detection. Do not run during a call.
. "$PSScriptRoot\Lib.ps1"
$form = $null
function Pump([double]$s) { $w = [Diagnostics.Stopwatch]::StartNew(); while ($w.Elapsed.TotalSeconds -lt $s) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 30 } }
try {
    Start-Watchdog 100
    $dir = New-Data 'smart' (Settings) (State 1192 100 100) $null   # eye due in 8 s
    $p = Start-App $dir; $h = Main-Win $p; $u = Ui $h
    $form = New-Object Windows.Forms.Form -Property @{ FormBorderStyle = 'None'; WindowState = 'Maximized'; BackColor = 'Black'; TopMost = $true; Text = 'EyeRest smart mode test' }
    $form.Show(); $form.Activate(); [void][W]::SetForegroundWindow($form.Handle)
    Pump 12
    $cover = [bool](Cover-Win $p); $t = Texts $u
    Check 'full screen: due break waits' (-not $cover -and [bool]($t -match 'break is waiting') -and [bool]($t -match 'full screen')) (($t -match 'waiting|Smart') -join ' / ')
    Info 'cpu while held' "cpu=$([math]::Round($p.TotalProcessorTime.TotalSeconds, 2)) s"
    $form.Close(); $form = $null
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $c = Wait-Cover $p 45
    Check 'break appears about 30 s after' ([bool]$c -and $sw.Elapsed.TotalSeconds -gt 27) "after $([math]::Round($sw.Elapsed.TotalSeconds, 1)) s"
} finally { if ($form) { $form.Close() }; Stop-Test }
