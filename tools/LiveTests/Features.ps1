# Real Chrome (throw-away profile) as a Google Meet window and as a music player; hold to skip with the real mouse.
# Covers the screen for a few seconds, three times. Sends F24 (no app uses it) and Ctrl+Alt+E. Plays a very quiet tone.
. "$PSScriptRoot\Lib.ps1"
$chrome = @("$env:ProgramFiles\Google\Chrome\Application\chrome.exe", "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe") | ?{ Test-Path $_ } | Select-Object -First 1
$profile1 = "$env:TEMP\eyerest-live-chrome-$PID"
function Page([string]$name, [string]$html) { $f = "$profile1-$name.html"; Write-Text $f $html; "file:///" + $f.Replace('\', '/') }
function Browser([string]$tag, [string]$url) {
    Start-Process $chrome -ArgumentList "--user-data-dir=`"$profile1-$tag`"", '--no-first-run', '--no-default-browser-check', '--autoplay-policy=no-user-gesture-required', '--window-size=500,300', "--app=$url" | Out-Null
}
function Close-Browser([string]$tag) { Get-CimInstance Win32_Process | ?{ $_.CommandLine -like "*$profile1-$tag*" -and $_.Name -match 'chrome|msedge' } | %{ Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue } }
function Titles() { Get-Process chrome, msedge -ErrorAction SilentlyContinue | %{ $_.MainWindowTitle } | ?{ $_ -like 'tone*' } }
function Low-History { 0..9 | %{ '{"kind":"break","type":"eye","outcome":"' + $(if ($_ -lt 4) { 'full' } else { 'skipped' }) + '","source":"scheduled","elapsedSeconds":2,"lengthSeconds":50,"at":"' + (Now-Iso (-7200 + $_ * 60)) + '"}' } }
try {
    Start-Watchdog 170
    # 1. Meeting without microphone
    Browser 'meet' (Page 'meet' '<title>Meet - tst-live-abc</title><body>EyeRest test page</body>')
    $dir = New-Data 'meet' (Settings) (State 1195 100 100) $null
    $p = Start-App $dir; $h = Main-Win $p; Start-Sleep 9
    $t = Texts (Ui $h)
    Check 'Meet window without microphone holds the break' (-not (Cover-Win $p) -and [bool]($t -match 'Google Meet meeting')) (($t -match 'Smart|waiting') -join ' / ')
    Stop-App $p; Close-Browser 'meet'

    # 2. Music pauses and continues; low adherence warns and Skip must be held
    Browser 'tone' (Page 'tone' @'
<title>tone</title><script>
const n=8000*40,b=new DataView(new ArrayBuffer(44+n*2)),w=(o,s)=>[...s].forEach((c,i)=>b.setUint8(o+i,c.charCodeAt()));
w(0,'RIFF');b.setUint32(4,36+n*2,true);w(8,'WAVEfmt ');b.setUint32(16,16,true);b.setUint16(20,1,true);b.setUint16(22,1,true);b.setUint32(24,8000,true);b.setUint32(28,16000,true);b.setUint16(32,2,true);b.setUint16(34,16,true);w(36,'data');b.setUint32(40,n*2,true);
for(let i=0;i<n;i++)b.setInt16(44+i*2,60*Math.sin(i/6),true);
const a=new Audio(URL.createObjectURL(new Blob([b],{type:'audio/wav'})));a.loop=true;
a.onplaying=()=>document.title='tone playing';a.onpause=()=>document.title='tone paused';a.play().catch(e=>document.title='tone blocked '+e.name);</script>
'@)
    $playing = Wait-Until { (Titles) -contains 'tone playing' } 25 200
    Start-Sleep 2
    $s = Settings; $s.holdDuringCalls = $false; $s.pauseMedia = $true
    $dir = New-Data 'low' $s (State 100 100 100) (Low-History)
    $p = Start-App $dir; $h = Main-Win $p; $u = Ui $h; Start-Sleep 1
    Check 'statistics warn in red' ([bool]((Texts $u) -match 'Below the goal: you took 40%')) (((Texts $u) -match 'Below') -join '')
    Invoke-El $u 'Eye break' 'Button'
    $c = Wait-Cover $p; $paused = Wait-Until { (Titles) -contains 'tone paused' } 5 100
    Check 'music pauses for the break' ([bool]$playing -and [bool]$paused) "before=playing:$([bool]$playing) during=$(Titles)"
    $cu = Ui $c; $ct = Texts $cu
    Check 'break screen warns' ([bool]($ct -match 'only 40% of your breaks')) (($ct -match 'only|Hold') -join ' / ')
    Start-Sleep -Milliseconds 1500
    $skip = Find-El $cu 'Hold to skip' 'Button'; $pos = Center $skip
    $r1 = Click-Cover $p $pos[0] $pos[1]; Start-Sleep -Milliseconds 700
    Check 'a short click does not skip' ([bool](Cover-Win $p) -and $r1 -like 'clicked*') $r1
    if (Cover-Up $p) {
        [void][W]::SetCursorPos($pos[0], $pos[1]); $sw = [Diagnostics.Stopwatch]::StartNew()
        try { [W]::Button($false); $gone = Wait-NoCover $p 4; $sw.Stop() } finally { [W]::Button($true) }
    }
    Check 'holding skips after about 2.5 s' ([bool]$gone -and $sw.Elapsed.TotalSeconds -gt 2.3 -and $sw.Elapsed.TotalSeconds -lt 3.3) "after $([math]::Round($sw.Elapsed.TotalSeconds, 2)) s; $(Fmt-Break (Read-Breaks $dir)[-1])"
    $again = Wait-Until { (Titles) -contains 'tone playing' } 5 100
    Check 'music continues' ([bool]$again) "$(Titles)"
    Stop-App $p; Close-Browser 'tone'
    $err = Test-Path "$dir\errors.log"
    $el = (Read-Breaks $dir)[-1].elapsedSeconds
    Check 'countdown ran, no errors logged' ($el -ge 4 -and -not $err) "elapsed=$el errors.log=$err"

    # 3. Typing, and the shortcut
    $s = Settings; $s.chimeEnabled = $false; $s.holdDuringCalls = $false; $s.pauseMedia = $false; $s.shortcut = 'ctrlAltE'; $s.waitWhileTyping = $true
    $dir = New-Data 'type' $s (State 1196 100 100) $null
    $p = Start-App $dir; $h = Main-Win $p; $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt 9) { [void][W]::Key(0x87, $false); [void][W]::Key(0x87, $true); Start-Sleep -Milliseconds 400 }
    $t = Texts (Ui $h); $sw.Restart()
    Check 'break waits while typing' (-not (Cover-Win $p) -and [bool]($t -match 'when you stop typing')) (($t -match 'typing') -join '')
    $c = Wait-Cover $p 10
    Check 'break appears 3 s after the last key' ([bool]$c -and $sw.Elapsed.TotalSeconds -gt 1.5 -and $sw.Elapsed.TotalSeconds -lt 6) "after $([math]::Round($sw.Elapsed.TotalSeconds, 1)) s"
    Start-Sleep -Milliseconds 1200; Invoke-El (Ui $c) 'Skip' 'Button'; [void](Wait-NoCover $p 3)
    try { foreach ($k in 0x11, 0x12, 0x45) { [void][W]::Key($k, $false) } } finally { foreach ($k in 0x45, 0x12, 0x11) { [void][W]::Key($k, $true) } }
    $c = Wait-Cover $p 3
    Check 'shortcut starts a break' ([bool]$c) "errors.log=$(Test-Path "$dir\errors.log")"
} finally {
    Close-Browser 'meet'; Close-Browser 'tone'; Stop-Test; Start-Sleep 1
    Remove-Item "$profile1*" -Recurse -Force -ErrorAction SilentlyContinue
}
