# Damaged, read-only and locked data files. All break types disabled where possible, so no break screen.
. "$PSScriptRoot\Lib.ps1"
try {
    Start-Watchdog 200
    function Probe($tag, $dir, $extra = @()) {
        $p = Start-App $dir $extra
        $h = Main-Win $p 8
        Start-Sleep 3
        $alive = -not $p.HasExited
        $ok = $false; $n = 0
        if ($h -and $alive) { try { $n = @(Texts (Ui $h)).Count; $ok = $n -gt 10 } catch {} }
        $corrupt = @(Get-ChildItem $dir -Filter '*.corrupt-*' | %{ $_.Name }) -join ','
        $log = if (Test-Path "$dir\errors.log") { (Get-Content "$dir\errors.log" -TotalCount 1) }
        Check "start with $tag" ($alive -and $ok) "alive=$alive window=$([bool]$h) uiElements=$n setAside=[$corrupt] exit=$(if(-not $alive){$p.ExitCode}) log=$log"
        Stop-App $p
    }
    $off = Settings -enabled $false
    Probe 'garbage in all three files' (New-Data 'g' '{{{ not json' 'xx' @('garbage', '{"kind":"nope"}', "$([char]0)$([char]0)", '{"kind":"break"}', 'null', '[]'))
    Probe 'empty files' (New-Data 'e' ' ' ' ' @(''))
    Probe 'json null' (New-Data 'n' 'null' 'null' @('null'))
    Probe 'wrong types' (New-Data 'w' '{"eye":5,"move":"x","long":[]}' '{"activeSeconds":"a","pauses":1}' @('{"kind":"active","at":"nope","seconds":"x"}'))
    Probe 'null members' (New-Data 'nm' '{"eye":null,"move":null,"long":null}' '{"activeSeconds":null,"pauses":null}' $null)
    Probe 'out of range settings' (New-Data 'r' (Settings @(1,1)) (State -5) $null)
    Probe 'state counter 1e300' (New-Data 'big' $off '{"activeSeconds":{"eye":1e300},"pauses":{}}' $null)
    Probe 'state counter 1e12' (New-Data 'big2' $off '{"activeSeconds":{"eye":1e12},"pauses":{}}' $null)
    Probe 'state heartbeat year 9999' (New-Data 'fut' $off '{"activeSeconds":{"eye":5},"pauses":{},"lastHeartbeat":"9999-12-31T23:59:59+00:00"}' $null)
    Probe 'event dated 9999-12-31' (New-Data 'ev9' $off $null @('{"kind":"active","at":"9999-12-31T23:00:00+00:00","seconds":5}'))
    Probe 'event dated 0001-01-01' (New-Data 'ev1' $off $null @('{"kind":"active","at":"0001-01-01T00:00:00+00:00","seconds":5}'))

    $dir = New-Data 'dirs' $off $null $null
    New-Item -ItemType Directory "$dir\events.jsonl", "$dir\state.json" | Out-Null
    Probe 'folders in place of events.jsonl and state.json' $dir @('--speed', '200')

    $dir = New-Data 'ro' $off (State 10 20 30) @('{"kind":"active","at":"' + (Now-Iso -60) + '","seconds":5}')
    Get-ChildItem $dir -File | %{ $_.IsReadOnly = $true }
    $p = Start-App $dir @('--speed', '200'); $h = Main-Win $p; Start-Sleep 3; $u = Ui $h
    Check 'start with read-only files' (-not $p.HasExited -and [bool]$h) "alive=$(-not $p.HasExited)"
    Invoke-El $u 'Settings' 'RadioButton'; Start-Sleep -Milliseconds 800
    Set-Val $u 'Eye break length, custom value in seconds' '30'; Start-Sleep -Milliseconds 300
    Invoke-El $u 'Save'; Start-Sleep 1
    $msg = (Texts $u | ?{ $_ -match 'saved' }) -join '/'
    $kept = (Get-Content "$dir\settings.json" -Raw | ConvertFrom-Json).eye.lengthSeconds
    Check 'save to read-only settings: message, no crash' (-not $p.HasExited -and $msg -match 'could not' -and $kept -eq 50) "message='$msg' fileLength=$kept alive=$(-not $p.HasExited)"
    Start-Sleep 3
    Info 'read-only run' "leftover=[$((Get-ChildItem $dir | %{$_.Name}) -join ',')] errorLogBytes=$((Get-Item "$dir\errors.log" -ErrorAction SilentlyContinue).Length)"
    Stop-App $p
    Get-ChildItem $dir -File | %{ $_.IsReadOnly = $false }

    foreach ($share in 'None', 'Read') {
        $dir = New-Data 'lock' $off $null @('{"kind":"active","at":"' + (Now-Iso -60) + '","seconds":5}')
        $fs = [IO.File]::Open("$dir\events.jsonl", 'Open', 'ReadWrite', $share)
        try {
            $p = Start-App $dir @('--speed', '200'); $h = Main-Win $p; Start-Sleep 6; $u = Ui $h
            $t = Texts $u
            Check "events.jsonl locked (share $share): starts and keeps running" (-not $p.HasExited -and $t.Count -gt 10) "alive=$(-not $p.HasExited) $(($t -match '^Screen time:') -join '') errorLogBytes=$((Get-Item "$dir\errors.log" -ErrorAction SilentlyContinue).Length)"
            $len = $fs.Length
        } finally { $fs.Close() }
        Start-Sleep 3
        Info "after unlock (share $share)" "bytes $len -> $((Get-Item "$dir\events.jsonl").Length); alive=$(-not $p.HasExited)"
        Stop-App $p
    }
} finally { Stop-Test }
