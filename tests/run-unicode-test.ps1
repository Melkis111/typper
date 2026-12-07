param([switch]$Ru, [switch]$PreRu)

$ErrorActionPreference = 'Stop'

$chrome = 'C:\Program Files\Google\Chrome\Application\chrome.exe'
$project = 'C:\Users\Vadik1337Bandit\Desktop\typper'
$tests = Join-Path $project 'tests'
$profile = Join-Path $env:TEMP 'typper-chrome-test'
$page = 'file:///' + (Join-Path $tests 'unicode-test.html').Replace('\', '/')
$port = 9333
if ($Ru) {
    $codes = @(0x043F,0x0440,0x0438,0x0432,0x0435,0x0442,0x0020,0x043C,0x0438,0x0440)
    $token = -join ($codes | ForEach-Object { [char]$_ })
} else {
    $token = 'zzq9x 77'
}
$out = Join-Path $tests 'type-test-out.txt'
$err = Join-Path $tests 'type-test-err.txt'

Add-Type @"
using System;
using System.Runtime.InteropServices;
public class TypperTestWin {
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int X, int Y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint attach, uint attachTo, bool fAttach);
    [DllImport("user32.dll")] public static extern IntPtr GetKeyboardLayout(uint idThread);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr LoadKeyboardLayout(string klid, uint flags);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    [StructLayout(LayoutKind.Sequential)]
    public struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
    [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);
    [DllImport("kernel32.dll")] public static extern uint GetTickCount();
}
"@

function Get-IdleMs {
    $info = New-Object TypperTestWin+LASTINPUTINFO
    $info.cbSize = [uint32][System.Runtime.InteropServices.Marshal]::SizeOf($info)
    [TypperTestWin]::GetLastInputInfo([ref]$info) | Out-Null
    return ([TypperTestWin]::GetTickCount() - $info.dwTime)
}

function Wait-ForIdle([int]$ms, [int]$timeoutMs) {
    $clock = [System.Diagnostics.Stopwatch]::StartNew()
    while ($clock.Elapsed.TotalMilliseconds -lt $timeoutMs) {
        if ((Get-IdleMs) -ge $ms) { return $true }
        Start-Sleep -Milliseconds 200
    }
    return $false
}

function Focus-Window([IntPtr]$hwnd) {
    $fg = [TypperTestWin]::GetForegroundWindow()
    $fgPid = 0
    $fgThread = [TypperTestWin]::GetWindowThreadProcessId($fg, [ref]$fgPid)
    $cur = [TypperTestWin]::GetCurrentThreadId()
    $attached = $false
    if ($fgThread -ne 0 -and $fgThread -ne $cur) {
        $attached = [TypperTestWin]::AttachThreadInput($fgThread, $cur, $true)
    }
    [TypperTestWin]::SetForegroundWindow($hwnd) | Out-Null
    if ($attached) { [TypperTestWin]::AttachThreadInput($fgThread, $cur, $false) | Out-Null }
}

function Get-PageTitle {
    $list = Invoke-RestMethod ('http://127.0.0.1:' + $port + '/json/list') -TimeoutSec 5
    $target = $list | Where-Object { $_.type -eq 'page' } | Select-Object -First 1
    if (-not $target) { return $null }
    return [string]$target.title
}

trap {
    Stop-Process -Id $browser.Id -Force -ErrorAction SilentlyContinue
    Write-Output ('ERROR: ' + $_)
    break
}

Write-Output ('waiting for idle, now ' + (Get-IdleMs) + ' ms')
$idle = Wait-ForIdle 2500 180000
Write-Output ('idle reached: ' + $idle)

$browser = Start-Process -FilePath $chrome -ArgumentList @(
    '--user-data-dir=' + $profile,
    '--no-first-run',
    '--no-default-browser-check',
    '--remote-debugging-port=' + $port,
    '--app=' + $page,
    '--window-position=100,100',
    '--window-size=1200,800'
) -PassThru

Start-Sleep -Seconds 6

$hwnd = $browser.MainWindowHandle
if ($hwnd -eq [IntPtr]::Zero) { throw 'no browser window handle' }

for ($i = 0; $i -lt 10; $i++) {
    Focus-Window $hwnd
    Start-Sleep -Milliseconds 250
    $fg = [TypperTestWin]::GetForegroundWindow()
    $pid2 = 0
    [TypperTestWin]::GetWindowThreadProcessId($fg, [ref]$pid2) | Out-Null
    if ($pid2 -eq $browser.Id) { break }
}
if ($pid2 -ne $browser.Id) { throw ('focus failed, foreground pid=' + $pid2 + ' expected=' + $browser.Id) }

$rect = [TypperTestWin+RECT]::new()
[TypperTestWin]::GetWindowRect($hwnd, [ref]$rect) | Out-Null
Write-Output ('window rect: ' + $rect.Left + ',' + $rect.Top + ' ' + ($rect.Right - $rect.Left) + 'x' + ($rect.Bottom - $rect.Top))

[TypperTestWin]::SetCursorPos($rect.Left + 400, $rect.Top + 120) | Out-Null
[TypperTestWin]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
[TypperTestWin]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 600

if ($PreRu) {
    $ruHkl = [TypperTestWin]::LoadKeyboardLayout('00000419', 0)
    $langNow = 0
    $pidPre2 = 0
    for ($k = 0; $k -lt 20; $k++) {
        [TypperTestWin]::PostMessage($hwnd, 0x0050, [IntPtr]::Zero, $ruHkl) | Out-Null
        Start-Sleep -Milliseconds 100
        $tidPre = [TypperTestWin]::GetWindowThreadProcessId($hwnd, [ref]$pidPre2)
        $langNow = ([TypperTestWin]::GetKeyboardLayout($tidPre).ToInt64() -band 0xFFFF)
        if ($langNow -eq 0x0419) { break }
    }
    Write-Output ('forced ru: 0x{0:x4}' -f $langNow)
}

Write-Output ('title before: ' + (Get-PageTitle))

$typper = Join-Path $project 'bin\Debug\net9.0-windows10.0.19041.0\typper.exe'
$title = $null
for ($attempt = 1; $attempt -le 4; $attempt++) {
    Focus-Window $hwnd
    Start-Sleep -Milliseconds 300
    [TypperTestWin]::SetCursorPos($rect.Left + 400, $rect.Top + 120) | Out-Null
    [TypperTestWin]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
    [TypperTestWin]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 400

    $fg = [TypperTestWin]::GetForegroundWindow()
    $pidPre = 0
    [TypperTestWin]::GetWindowThreadProcessId($fg, [ref]$pidPre) | Out-Null
    if ($pidPre -ne $browser.Id) {
        Write-Output ('attempt ' + $attempt + ': focus lost, foreground pid=' + $pidPre)
        continue
    }

    Remove-Item $out, $err -ErrorAction SilentlyContinue
    $argsLine = '--type-test "' + $token + '" --errors 0 --wpm 300 --delay 1'
    Start-Process -FilePath $typper -ArgumentList $argsLine -WindowStyle Hidden -RedirectStandardOutput $out -RedirectStandardError $err
    $seen = @{}
    $langs = @{}
    for ($s = 0; $s -lt 32; $s++) {
        $fgS = [TypperTestWin]::GetForegroundWindow()
        $pidS = 0
        $tidS = [TypperTestWin]::GetWindowThreadProcessId($fgS, [ref]$pidS)
        $seen[[string]$pidS] = $true
        if ($pidS -eq $browser.Id) {
            $hklS = [TypperTestWin]::GetKeyboardLayout($tidS)
            $langs[('0x{0:x4}' -f ($hklS.ToInt64() -band 0xFFFF))] = $true
        }
        Start-Sleep -Milliseconds 100
    }

    $fgAfter = [TypperTestWin]::GetForegroundWindow()
    $pid3 = 0
    [TypperTestWin]::GetWindowThreadProcessId($fgAfter, [ref]$pid3) | Out-Null
    Write-Output ('attempt ' + $attempt + ': foreground pids seen=' + (($seen.Keys | Sort-Object) -join ',') + ' browser pid=' + $browser.Id)
    Write-Output ('attempt ' + $attempt + ': chrome hkl seen=' + (($langs.Keys | Sort-Object) -join ','))

    $title = Get-PageTitle
    Write-Output ('attempt ' + $attempt + ': title=' + $title)
    if ($title -match ('typper D\d+ V[\s\S]*' + [regex]::Escape($token) + '$')) { break }
}
if (-not $title) { throw 'no title from page' }

Add-Type -AssemblyName System.Drawing
[TypperTestWin]::GetWindowRect($hwnd, [ref]$rect) | Out-Null
$width = $rect.Right - $rect.Left
$height = $rect.Bottom - $rect.Top
$bmp = New-Object System.Drawing.Bitmap($width, $height)
$graphics = [System.Drawing.Graphics]::FromImage($bmp)
$graphics.CopyFromScreen($rect.Left, $rect.Top, 0, 0, (New-Object System.Drawing.Size($width, $height)))
$bmp.Save((Join-Path $tests 'screen-window.png'), [System.Drawing.Imaging.ImageFormat]::Png)
$graphics.Dispose()
$bmp.Dispose()

Write-Output '--- stdout ---'
if (Test-Path $out) { Get-Content $out -Raw | Write-Output }
Write-Output '--- stderr ---'
if (Test-Path $err) { Get-Content $err -Raw | Write-Output }

if ($title -match ('typper D0 V[\s\S]*' + [regex]::Escape($token) + '$')) {
    Write-Output 'RESULT: PARTIAL text entered, no keydown events'
} elseif ($title -match ('typper D\d+ V[\s\S]*' + [regex]::Escape($token) + '$')) {
    Write-Output 'RESULT: PASS vk keydown + text'
} else {
    Write-Output ('RESULT: FAIL expected title to end with ' + $token)
}

Stop-Process -Id $browser.Id -Force -ErrorAction SilentlyContinue
Write-Output 'done'
