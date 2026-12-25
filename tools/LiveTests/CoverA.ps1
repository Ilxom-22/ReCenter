# Scheduled 10 s eye break at normal speed: coverage, blocking, first-second guard, caption, accuracy.
. "$PSScriptRoot\Lib.ps1"
try {
    Start-Watchdog 60
    $dir = New-Data 'ca' (Settings @(60, 10)) (State 48 48 48) $null
    $log = "$dir\dummy.log"
    $dp = Register-Proc (Start-Process powershell -WindowStyle Hidden -PassThru -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSScriptRoot\Dummy.ps1`"", '-Log', "`"$log`"", '-Seconds', '35')
    $dh = Wait-Until { [W]::Windows($dp.Id, 'EyeRest test dummy') | Select-Object -First 1 } 10
    $p = Start-App $dir @('--minimized')
    Start-Sleep 3
    [void][W]::SetForegroundWindow($dh)
    Info 'dummy foreground before break' "$([W]::GetForegroundWindow() -eq $dh)"
    $c = Wait-Cover $p 20
    $sw = [Diagnostics.Stopwatch]::StartNew()
    if (-not $c) { Check 'scheduled break appears' $false 'no cover in 20 s'; return }
    Check 'scheduled break appears at its interval' $true "hwnd=$c"
    # --- first second ---
    [void](Wait-Until { [W]::GetForegroundWindow() -eq $c } 0.4 10)
    $u = Ui $c
    $skip = Find-El $u 'Skip' 'Button'; $pos = Center $skip
    $k1 = Send-Chord $p @(9); $k2 = Send-Chord $p @(9); $k3 = Send-Chord $p @(13); $k4 = Click-Cover $p $pos[0] $pos[1]
    $sentAt = $sw.ElapsedMilliseconds
    Start-Sleep -Milliseconds 700
    Check 'first second ignored (Tab,Tab,Enter,click Skip)' ((Cover-Up $p) -and @(Read-Breaks $dir).Count -eq 0 -and $sentAt -lt 1000) "sent by $sentAt ms; $k4; records=$(@(Read-Breaks $dir).Count) coverStillUp=$([bool](Cover-Win $p))"
    # no initial focus
    $f = @(All-Elements $u | ?{ $_.Current.HasKeyboardFocus -and $_.Current.ControlType -eq [Windows.Automation.ControlType]::Button })
    Check 'no button has initial focus' ($f.Count -eq 0) "focusedButtons=$($f.Count)"
    Shot $p 'cover-early.png'
    # --- coverage ---
    $r = New-Object W+RECT; [void][W]::GetWindowRect($c, [ref]$r)
    $sx = [W]::GetSystemMetrics(0); $sy = [W]::GetSystemMetrics(1)
    Check 'cover = full monitor incl. taskbar' ($r.L -le 0 -and $r.T -le 0 -and $r.R -ge $sx -and $r.B -ge $sy) "cover=$($r.L),$($r.T),$($r.R),$($r.B) screen=${sx}x$sy monitors=$([Windows.Forms.Screen]::AllScreens.Count)"
    $ex = [W]::GetWindowLongPtr($c, -20).ToInt64()
    Check 'cover topmost' (($ex -band 8) -ne 0) ('exstyle=0x{0:X}' -f $ex)
    $miss = @()
    foreach ($xy in @(@(2, 2), @(($sx - 3), 2), @(2, ($sy - 3)), @(($sx - 3), ($sy - 3)), @([int]($sx / 2), ($sy - 20)), @([int]($sx / 2), [int]($sy / 2)))) {
        $pt = New-Object W+POINT; $pt.X = $xy[0]; $pt.Y = $xy[1]
        if ([W]::GetAncestor([W]::WindowFromPoint($pt), 2) -ne $c) { $miss += "$($xy[0]),$($xy[1])" }
    }
    Check 'all corners + taskbar point hit the cover' ($miss.Count -eq 0) "missed=[$($miss -join ' ')]"
    Info 'threads during break' (([W]::ThreadNames($p.Id) | ?{ $_ -match 'Recenter' }) -join ',')
    # --- keys ---
    Info 'control: Shift reaches system' (Send-Chord $p @(0xA0))
    foreach ($combo in @(@('Win', @(0x5B), $false), @('Win+D', @(0x5B, 0x44), $false), @('Alt+Tab', @(0xA4, 0x09), $false), @('Alt+Esc', @(0xA4, 0x1B), $false), @('Ctrl+Esc', @(0xA2, 0x1B), $false), @('Alt+F4', @(0xA4, 0x73), $false))) {
        $res = Send-Chord $p $combo[1]
        Start-Sleep -Milliseconds 120
        $fg = [W]::GetForegroundWindow()
        Check "blocked: $($combo[0])" ($res -eq 'lastKeyReachedSystem=False' -and $fg -eq $c -and [bool](Cover-Win $p)) "$res coverForeground=$($fg -eq $c)"
    }
    # --- clicks ---
    $before = @(Get-Content $log | ?{ $_ -match 'mousedown|keydown' }).Count
    $clicks = (Click-Cover $p 40 40), (Click-Cover $p ([int]($sx / 2)) ($sy - 15)), (Click-Cover $p ($sx - 15) ($sy - 15)), (Click-Cover $p 40 ($sy - 15))
    $null = Send-Chord $p @(0x20)
    Start-Sleep -Milliseconds 300
    $reached = @(Get-Content $log | ?{ $_ -match 'mousedown|keydown' })
    Check 'clicks/keys do not reach the dummy window' ($reached.Count -eq $before -and (Cover-Up $p)) "$($clicks -join '; '); dummyInputLines=$($reached.Count) [$($reached -join ' | ')]"
    # --- caption and countdown ---
    $samples = @()
    $cap = @()
    while ($sw.Elapsed.TotalSeconds -lt 13 -and (Cover-Win $p)) {
        try {
            $names = Texts $u
            $rem = ($names -match '^Time remaining')[0] -replace 'Time remaining ', ''
            $sk = ($names -match '^Skip')[0]
            $samples += "{0:N1}s={1}" -f $sw.Elapsed.TotalSeconds, $rem
            $cap += [pscustomobject]@{ t = $sw.Elapsed.TotalSeconds; rem = [int]$rem; skip = $sk }
        } catch {}
        if ($sw.Elapsed.TotalSeconds -gt 6.5 -and -not (Test-Path "$Out\cover-late.png.done")) { Shot $p 'cover-late.png'; $script:shot = 1 }
        Start-Sleep -Milliseconds 400
    }
    $gone = Wait-NoCover $p 8; $dur = $sw.Elapsed.TotalSeconds
    Check 'closes by itself at zero' ([bool]$gone) ("cover lifetime {0:N2} s" -f $dur)
    Check 'normal speed: 10 s break within 1 s' ([math]::Abs($dur - 10) -le 1) ("duration={0:N2}s" -f $dur)
    $first = @($cap | ?{ $_.skip -eq 'Skip (counts as partial)' })[0]; $lastPlain = @($cap | ?{ $_.skip -eq 'Skip' })[-1]
    Check 'Skip caption changes at 50%' ($lastPlain.rem -ge 5 -and $first.rem -le 5 -and $first) "last 'Skip' at remaining=$($lastPlain.rem) (t=$([math]::Round($lastPlain.t,1))), first 'partial' at remaining=$($first.rem) (t=$([math]::Round($first.t,1)))"
    Info 'countdown samples' ($samples -join ' ')
    Start-Sleep 1
    $b = @(Read-Breaks $dir)
    Check 'full completion recorded' ($b.Count -eq 1 -and $b[0].outcome -eq 'full' -and $b[0].source -eq 'scheduled') (($b | %{ Fmt-Break $_ }) -join ',')
    $st = Read-State $dir
    Info 'state.json 1 s after natural completion' (Fmt-State $st)
    Info 'threads after break' (([W]::ThreadNames($p.Id) | ?{ $_ -match 'Recenter' }) -join ',')
    Info 'dummy log' (@(Get-Content $log) -join ' | ')
    # completion, then an abrupt kill: is the reset on disk?
    Stop-App $p
    $st = Read-State $dir
    Check 'counters on disk reset after full break (then kill)' ($st.activeSeconds.eye -lt 10) (Fmt-State $st)
} finally { Stop-Test }
