$ErrorActionPreference = 'Stop'

$project = 'C:\Users\Vadik1337Bandit\Desktop\typper'
$tests = Join-Path $project 'tests'
$out = Join-Path $tests 'type-test-out.txt'
$err = Join-Path $tests 'type-test-err.txt'
$token = 'abc123 xyz'

Add-Type @"
using System;
using System.Runtime.InteropServices;
public class TypperNotepadWin {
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
    $info = New-Object TypperNotepadWin+LASTINPUTINFO
    $info.cbSize = [uint32][System.Runtime.InteropServices.Marshal]::SizeOf($info)
    [TypperNotepadWin]::GetLastInputInfo([ref]$info) | Out-Null
    return ([TypperNotepadWin]::GetTickCount() - $info.dwTime)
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
    $fg = [TypperNotepadWin]::GetForegroundWindow()
    $fgPid = 0
    $fgThread = [TypperNotepadWin]::GetWindowThreadProcessId($fg, [ref]$fgPid)
    $cur = [TypperNotepadWin]::GetCurrentThreadId()
    $attached = $false
    if ($fgThread -ne 0 -and $fgThread -ne $cur) {
        $attached = [TypperNotepadWin]::AttachThreadInput($fgThread, $cur, $true)
    }
    [TypperNotepadWin]::SetForegroundWindow($hwnd) | Out-Null
    if ($attached) { [TypperNotepadWin]::AttachThreadInput($fgThread, $cur, $false) | Out-Null }
}

trap {
    Stop-Process -Id $pad.Id -Force -ErrorAction SilentlyContinue
    Write-Output ('ERROR: ' + $_)
    break
}

Remove-Item $out, $err -ErrorAction SilentlyContinue
Write-Output ('waiting for idle, now ' + (Get-IdleMs) + ' ms')
Write-Output ('idle reached: ' + (Wait-ForIdle 2500 180000))

$pad = Start-Process -FilePath 'notepad.exe' -PassThru
Start-Sleep -Seconds 2
$hwnd = $pad.MainWindowHandle
if ($hwnd -eq [IntPtr]::Zero) { $pad.Refresh(); $hwnd = $pad.MainWindowHandle }
if ($hwnd -eq [IntPtr]::Zero) { throw 'no notepad window' }

$rect = [TypperNotepadWin+RECT]::new()
[TypperNotepadWin]::GetWindowRect($hwnd, [ref]$rect) | Out-Null

$typper = Join-Path $project 'bin\Debug\net9.0-windows10.0.19041.0\typper.exe'
$clip = $null
for ($attempt = 1; $attempt -le 3; $attempt++) {
    Focus-Window $hwnd
    Start-Sleep -Milliseconds 300
    [TypperNotepadWin]::SetCursorPos($rect.Left + 200, $rect.Top + 90) | Out-Null
    [TypperNotepadWin]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
    [TypperNotepadWin]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 400

    $fg = [TypperNotepadWin]::GetForegroundWindow()
    $pidPre = 0
    [TypperNotepadWin]::GetWindowThreadProcessId($fg, [ref]$pidPre) | Out-Null
    if ($pidPre -ne $pad.Id) {
        Write-Output ('attempt ' + $attempt + ': focus lost before typing, foreground pid=' + $pidPre)
        continue
    }

    Start-Process -FilePath $typper -ArgumentList ('--type-test "' + $token + '" --errors 0 --wpm 300 --delay 1') -WindowStyle Hidden -RedirectStandardOutput $out -RedirectStandardError $err
    Start-Sleep -Seconds 5

    $fgAfter = [TypperNotepadWin]::GetForegroundWindow()
    $pid3 = 0
    [TypperNotepadWin]::GetWindowThreadProcessId($fgAfter, [ref]$pid3) | Out-Null
    Write-Output ('attempt ' + $attempt + ': foreground pid=' + $pid3 + ' notepad pid=' + $pad.Id)
    if ($pid3 -ne $pad.Id) { continue }

    Add-Type -AssemblyName System.Windows.Forms
    [System.Windows.Forms.SendKeys]::SendWait('^a')
    Start-Sleep -Milliseconds 300
    [System.Windows.Forms.SendKeys]::SendWait('^c')
    Start-Sleep -Milliseconds 500
    $clip = Get-Clipboard -Raw
    if ($null -ne $clip) { $clip = $clip.TrimEnd([char]13, [char]10) }
    Write-Output ('attempt ' + $attempt + ': clipboard=[' + $clip + ']')
    if ($clip -eq $token) { break }
}

Write-Output '--- stdout ---'
if (Test-Path $out) { Get-Content $out -Raw | Write-Output }
Write-Output '--- stderr ---'
if (Test-Path $err) { Get-Content $err -Raw | Write-Output }

Stop-Process -Id $pad.Id -Force -ErrorAction SilentlyContinue

if ($clip -eq $token) { Write-Output 'RESULT: PASS notepad text' } else { Write-Output 'RESULT: FAIL notepad text' }
Write-Output 'done'
