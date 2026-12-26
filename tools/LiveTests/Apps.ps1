# T12 with a chosen app: a small window of this script stands in for it. Real detection, about a minute. Do not use the PC meanwhile.
. "$PSScriptRoot\Lib.ps1"
$form = $null
function Pump([double]$s) { $w = [Diagnostics.Stopwatch]::StartNew(); while ($w.Elapsed.TotalSeconds -lt $s) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 30 } }
try {
    Start-Watchdog 100
    $me = (Get-Process -Id $PID).ProcessName
    $settings = Settings; $settings.holdForApps = @(@{ process = $me.ToUpper(); name = 'Test app' })
    $dir = New-Data 'apps' $settings (State 1192 100 100) $null   # eye due in 8 s
    $p = Start-App $dir; $h = Main-Win $p; $u = Ui $h
    $form = New-Object Windows.Forms.Form -Property @{ Width = 500; Height = 200; Text = 'Recenter test: chosen app' }
    $form.Show(); [void][W]::Key(0xE8, $true)   # a key that does nothing: Windows then allows the next line
    [void][W]::SetForegroundWindow($form.Handle)
    Pump 12
    $front = [W]::GetForegroundWindow() -eq $form.Handle; $t = Texts $u
    Check 'chosen app in front: due break waits' ($front -and -not (Cover-Win $p) -and [bool]($t -match 'break is waiting') -and [bool]($t -match 'using Test app')) "front=$front $(($t -match 'waiting|Smart') -join ' / ')"
    $form.Close(); $form = $null; [void][W]::SetForegroundWindow($h)
    $sw = [Diagnostics.Stopwatch]::StartNew(); $c = Wait-Cover $p 45
    Check 'break appears about 30 s after' ([bool]$c -and $sw.Elapsed.TotalSeconds -gt 26) "after $([math]::Round($sw.Elapsed.TotalSeconds, 1)) s"
} finally { if ($form) { $form.Close() }; Stop-Test }
