# Repeats the damaged-file failures. All break types disabled, so no break screen.
. "$PSScriptRoot\Lib.ps1"
try {
    Start-Watchdog 100
    $off = Settings -enabled $false
    foreach ($v in '1e12', '9.3e11', '9e11') {
        $dir = New-Data 'r1' $off "{`"activeSeconds`":{`"eye`":$v},`"pauses`":{}}" $null
        foreach ($n in 1, 2) {
            $p = Start-App $dir; $dead = $p.WaitForExit(6000)
            Info "state eye=$v launch $n" "exited=$dead code=$(if($dead){$p.ExitCode}) stateStillThere=$(Test-Path "$dir\state.json") setAside=$(@(Get-ChildItem $dir -Filter '*.corrupt-*').Count)"
            Stop-App $p
        }
    }
    foreach ($at in '9999-12-31T23:00:00+00:00', '0001-01-01T00:00:00+00:00') {
        $dir = New-Data 'r2' $off $null @("{`"kind`":`"active`",`"at`":`"$at`",`"seconds`":5}")
        $p = Start-App $dir; $h = Main-Win $p 8; Start-Sleep 4
        $len1 = (Get-Item "$dir\errors.log" -ErrorAction SilentlyContinue).Length
        $p2 = Start-App $dir; [void]$p2.WaitForExit(8000); $h2 = Main-Win $p 4; Start-Sleep 4
        $len2 = (Get-Item "$dir\errors.log" -ErrorAction SilentlyContinue).Length
        $n = if ($h2) { @(Texts (Ui $h2)).Count }
        Info "event at $at" "alive=$(-not $p.HasExited) windowAtStart=$([bool]$h) windowAfterSecondLaunch=$([bool]$h2) uiElements=$n errorLog $len1 -> $len2 bytes"
        Get-Content "$dir\errors.log" | Select-Object -First 8
        Stop-App $p
    }
} finally { Stop-Test }
