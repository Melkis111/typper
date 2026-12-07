$ErrorActionPreference = 'Stop'

$project = 'C:\Users\Vadik1337Bandit\Desktop\typper'
$tests = Join-Path $project 'tests'
$out = Join-Path $tests 'arm-out.txt'
$err = Join-Path $tests 'arm-err.txt'
$token = 'hotkey works 123'

Add-Type @"
using System;
using System.Runtime.InteropServices;
public class TypperHotkeyWin {
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int X, int Y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint attach, uint attachTo, bool fAttach);
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    [StructLayout(LayoutKind.Sequential)]
    public struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
    [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);
    [DllImport("kernel32.dll")] public static extern uint GetTickCount();
}
"@

function Get-IdleMs {
    $info = New-Object TypperHotkeyWin+LASTINPUTINFO
    $info.cbSize = [uint32][System.Runtime.InteropServices.Marshal]::SizeOf($info)
    [TypperHotkeyWin]::GetLastInputInfo([ref]$info) | Out-Null
    return ([TypperHotkeyWin]::GetTickCount() - $info.dwTime)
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
    $fg = [TypperHotkeyWin]::GetForegroundWindow()
    $fgPid = 0
    $fgThread = [TypperHotkeyWin]::GetWindowThreadProcessId($fg, [ref]$fgPid)
    $cur = [TypperHotkeyWin]::GetCurrentThreadId()
    $attached = $false
    if ($fgThread -ne 0 -and $fgThread -ne $cur) {
        $attached = [TypperHotkeyWin]::AttachThreadInput($fgThread, $cur, $true)
    }
    [TypperHotkeyWin]::SetForegroundWindow($hwnd) | Out-Null
    if ($attached) { [TypperHotkeyWin]::AttachThreadInput($fgThread, $cur, $false) | Out-Null }
}

trap {
    Stop-Process -Id $pad.Id -Force -ErrorAction SilentlyContinue
    if ($armProc) { Stop-Process -Id $armProc.Id -Force -ErrorAction SilentlyContinue }
    Write-Output ('ERROR: ' + $_)
    break
}

Add-Type -AssemblyName System.Windows.Forms
Remove-Item $out, $err -ErrorAction SilentlyContinue
Write-Output ('idle reached: ' + (Wait-ForIdle 2500 180000))

$pad = Start-Process -FilePath 'notepad.exe' -PassThru
$hwnd = [IntPtr]::Zero
for ($i = 0; $i -lt 20; $i++) {
    Start-Sleep -Milliseconds 300
    $pad.Refresh()
    $hwnd = $pad.MainWindowHandle
    if ($hwnd -ne [IntPtr]::Zero) { break }
}
if ($hwnd -eq [IntPtr]::Zero) { throw 'no notepad window' }

Focus-Window $hwnd
Start-Sleep -Milliseconds 400

$rect = [TypperHotkeyWin+RECT]::new()
[TypperHotkeyWin]::GetWindowRect($hwnd, [ref]$rect) | Out-Null
[TypperHotkeyWin]::SetCursorPos($rect.Left + 200, $rect.Top + 100) | Out-Null
[TypperHotkeyWin]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
[TypperHotkeyWin]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 300

$seed = Join-Path $project 'dist\typper.exe'
Start-Process -FilePath $seed -ArgumentList ('--type-test "' + $token + '" --errors 0 --wpm 300 --delay 1') -WindowStyle Hidden
Start-Sleep -Seconds 4
Focus-Window $hwnd
Start-Sleep -Milliseconds 300

$region = '' + ($rect.Left + 8) + ',' + ($rect.Top + 55) + ',760,90'
Write-Output ('region: ' + $region)

$typper = Join-Path $project 'dist\typper.exe'
$armArgs = '--source ocr --region ' + $region + ' --lang en --wpm 120 --errors 0 --hotkey F8 --arm'
$armProc = Start-Process -FilePath $typper -ArgumentList $armArgs -WindowStyle Hidden -RedirectStandardOutput $out -RedirectStandardError $err -PassThru
Start-Sleep -Seconds 2

$armText = ''
if (Test-Path $out) { $armText = Get-Content $out -Raw }
Write-Output ('arm started: ' + ($armText -like '*F8*'))
Write-Output '--- arm stdout ---'
Write-Output $armText

Focus-Window $hwnd
Start-Sleep -Milliseconds 500

$fg = [TypperHotkeyWin]::GetForegroundWindow()
$pidPre = 0
[TypperHotkeyWin]::GetWindowThreadProcessId($fg, [ref]$pidPre) | Out-Null
Write-Output ('foreground before F8 pid=' + $pidPre + ' notepad pid=' + $pad.Id)
if ($pidPre -ne $pad.Id) { throw 'notepad lost focus before F8' }

[System.Windows.Forms.SendKeys]::SendWait('{F8}')
Start-Sleep -Milliseconds 800
$fgMid = [TypperHotkeyWin]::GetForegroundWindow()
$pidMid = 0
[TypperHotkeyWin]::GetWindowThreadProcessId($fgMid, [ref]$pidMid) | Out-Null
Write-Output ('foreground 800ms after F8 pid=' + $pidMid + ' notepad pid=' + $pad.Id)
Start-Sleep -Seconds 10

[System.Windows.Forms.SendKeys]::SendWait('^a')
Start-Sleep -Milliseconds 300
[System.Windows.Forms.SendKeys]::SendWait('^c')
Start-Sleep -Milliseconds 500
$clip = Get-Clipboard -Raw
Write-Output ('clipboard: [' + $clip + ']')

Write-Output '--- arm stdout after typing ---'
if (Test-Path $out) { Get-Content $out -Raw | Write-Output }
Write-Output '--- arm stderr ---'
if (Test-Path $err) { Get-Content $err -Raw | Write-Output }

$count = 0
if ($clip) { $count = ([regex]::Matches($clip, [regex]::Escape($token))).Count }
Write-Output ('token occurrences: ' + $count)

$logPath = Join-Path $project 'dist\typper.log'
Write-Output '--- typper.log ---'
if (Test-Path $logPath) { Get-Content $logPath -Tail 20 | Write-Output }

Stop-Process -Id $pad.Id -Force -ErrorAction SilentlyContinue
Stop-Process -Id $armProc.Id -Force -ErrorAction SilentlyContinue

if ($count -ge 2) { Write-Output 'RESULT: PASS hotkey ocr typing' } else { Write-Output 'RESULT: FAIL hotkey ocr typing' }
Write-Output 'done'
