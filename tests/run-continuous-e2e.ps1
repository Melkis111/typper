$ErrorActionPreference = 'Stop'

$project = 'C:\Users\Vadik1337Bandit\Desktop\typper'
$exe = Join-Path $project 'dist\typper.exe'
$out = Join-Path $project 'tests\continuous-out.txt'
$err = Join-Path $project 'tests\continuous-err.txt'
$png = Join-Path $project 'tests\continuous-region.png'
$logPath = Join-Path $project 'dist\typper.log'
$seconds = 40

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

Add-Type @"
using System;
using System.Runtime.InteropServices;
public class ContinuityWin {
    [StructLayout(LayoutKind.Sequential)]
    public struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
    [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);
    [DllImport("kernel32.dll")] public static extern uint GetTickCount();
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint attach, uint attachTo, bool fAttach);
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
}
"@

[ContinuityWin]::SetProcessDPIAware() | Out-Null

function Get-IdleMs {
    $info = New-Object ContinuityWin+LASTINPUTINFO
    $info.cbSize = [uint32][System.Runtime.InteropServices.Marshal]::SizeOf($info)
    [ContinuityWin]::GetLastInputInfo([ref]$info) | Out-Null
    return ([ContinuityWin]::GetTickCount() - $info.dwTime)
}

function Wait-ForIdle([int]$ms, [int]$timeoutMs) {
    $clock = [System.Diagnostics.Stopwatch]::StartNew()
    while ($clock.Elapsed.TotalMilliseconds -lt $timeoutMs) {
        if ((Get-IdleMs) -ge $ms) { return $true }
        Start-Sleep -Milliseconds 250
    }
    return $false
}

function Force-Foreground([IntPtr]$hwnd) {
    $fg = [ContinuityWin]::GetForegroundWindow()
    $fgPid = 0
    $fgThread = [ContinuityWin]::GetWindowThreadProcessId($fg, [ref]$fgPid)
    $cur = [ContinuityWin]::GetCurrentThreadId()
    $attached = $false
    if ($fgThread -ne 0 -and $fgThread -ne $cur) {
        $attached = [ContinuityWin]::AttachThreadInput($fgThread, $cur, $true)
    }
    [ContinuityWin]::SetForegroundWindow($hwnd) | Out-Null
    if ($attached) { [ContinuityWin]::AttachThreadInput($fgThread, $cur, $false) | Out-Null }
}

$form = $null
$typperProc = $null

trap {
    if ($typperProc) { Stop-Process -Id $typperProc.Id -Force -ErrorAction SilentlyContinue }
    if ($form) { $form.Close() }
    Write-Output ('ERROR: ' + $_)
    Write-Output ($_.InvocationInfo.PositionMessage)
    exit 1
}

if (-not (Wait-ForIdle 2500 120000)) {
    Write-Output 'RESULT: SKIP user is active at the machine'
    exit 0
}

$cons = 'bcdfghjklmnprstvz'
$words = New-Object System.Collections.Generic.List[string]
for ($i = 0; $i -lt 150; $i++) {
    $word = [string]$cons[$i % 18] + 'a' + [string]$cons[[int][Math]::Floor($i / 18) % 18] + 'o' + [string]$cons[$i % 7]
    $words.Add($word)
}
if (($words | Sort-Object -Unique).Count -ne 150) { throw 'word list is not unique' }

$font = New-Object System.Drawing.Font('Consolas', 24, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Point)

$form = New-Object System.Windows.Forms.Form
$form.Text = 'typper scroller'
$form.FormBorderStyle = [System.Windows.Forms.FormBorderStyle]::FixedSingle
$form.StartPosition = [System.Windows.Forms.FormStartPosition]::Manual
$form.Location = New-Object System.Drawing.Point(60, 90)
$form.BackColor = [System.Drawing.Color]::White
$form.TopMost = $true

$label = New-Object System.Windows.Forms.Label
$label.AutoSize = $false
$label.Font = $font
$label.ForeColor = [System.Drawing.Color]::Black
$label.BackColor = [System.Drawing.Color]::White
$label.Location = New-Object System.Drawing.Point(30, 25)
$label.Size = New-Object System.Drawing.Size(1100, 220)
$form.Controls.Add($label)

$box = New-Object System.Windows.Forms.TextBox
$box.Location = New-Object System.Drawing.Point(30, 280)
$box.Size = New-Object System.Drawing.Size(800, 40)
$box.Font = New-Object System.Drawing.Font('Consolas', 18)
$form.Controls.Add($box)
$form.ClientSize = New-Object System.Drawing.Size(1160, 350)

$script:pos = 0
$script:correct = 0

function Update-Screen {
    $shown = New-Object System.Collections.Generic.List[string]
    for ($line = 0; $line -lt 3; $line++) {
        $part = New-Object System.Collections.Generic.List[string]
        for ($slot = 0; $slot -lt 6; $slot++) {
            $idx = $script:pos + $line * 6 + $slot
            if ($idx -lt $words.Count) { $part.Add($words[$idx]) }
        }
        $shown.Add(($part -join ' '))
    }
    $label.Text = ($shown -join "`r`n")
    $form.Text = 'typper C' + $script:pos + ' K' + $script:correct
}

Update-Screen

$box.add_KeyPress({
    param($sender, $e)
    if ($e.KeyChar -eq [char]32 -or $e.KeyChar -eq [char]13) {
        $e.Handled = $true
        if ($script:pos -lt $words.Count) {
            if ($sender.Text -eq $words[$script:pos]) { $script:correct++ }
            $script:pos++
        }
        $sender.Text = ''
        Update-Screen
    }
})

$form.Show()
$form.Activate()
Force-Foreground $form.Handle
Start-Sleep -Milliseconds 300

$g = $label.CreateGraphics()
$maxWidth = 0
$lineHeight = 0
for ($line = 0; $line -lt 3; $line++) {
    $sample = New-Object System.Collections.Generic.List[string]
    for ($slot = 0; $slot -lt 6; $slot++) { $sample.Add($words[$line * 6 + $slot]) }
    $size = $g.MeasureString(($sample -join ' '), $font)
    if ($size.Width -gt $maxWidth) { $maxWidth = $size.Width }
    if ($size.Height -gt $lineHeight) { $lineHeight = $size.Height }
}
$g.Dispose()

$label.Size = New-Object System.Drawing.Size(([int][Math]::Ceiling($maxWidth) + 20), ([int][Math]::Ceiling($lineHeight * 3) + 20))
$form.ClientSize = New-Object System.Drawing.Size(($label.Width + 60), ($label.Height + 140))
$box.Location = New-Object System.Drawing.Point(30, ($label.Height + 40))
$box.Size = New-Object System.Drawing.Size([Math]::Min(800, $form.ClientSize.Width - 60), 40)
Start-Sleep -Milliseconds 300

$origin = $label.PointToScreen([System.Drawing.Point]::new(0, 0))
$region = '' + $origin.X + ',' + $origin.Y + ',' + $label.Width + ',' + $label.Height
Write-Output ('region: ' + $region)
Write-Output ('window: ' + $form.Bounds)

$bmp = New-Object System.Drawing.Bitmap($label.Width, $label.Height)
$graphics = [System.Drawing.Graphics]::FromImage($bmp)
$graphics.CopyFromScreen($origin, [System.Drawing.Point]::Empty, $bmp.Size)
$graphics.Dispose()
$bmp.Save($png, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()

$pre = (& $exe --ocr-file $png --lang en 2>&1 | Out-String)
Write-Output '--- ocr precheck ---'
Write-Output $pre
if ($pre -notmatch [regex]::Escape($words[0])) {
    Write-Output 'RESULT: FAIL ocr precheck'
    $form.Close()
    exit 1
}

$logBefore = 0
if (Test-Path $logPath) { $logBefore = ([regex]::Matches((Get-Content $logPath -Raw), 'ocr:')).Count }

Get-Process typper -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400

Remove-Item $out, $err -ErrorAction SilentlyContinue
$armArgs = '--source ocr --region ' + $region + ' --lang en --wpm 150 --errors 0 --hotkey F8 --continuous on --arm'
$typperProc = Start-Process -FilePath $exe -ArgumentList $armArgs -WindowStyle Hidden -RedirectStandardOutput $out -RedirectStandardError $err -PassThru
Start-Sleep -Seconds 2

$armText = ''
if (Test-Path $out) { $armText = Get-Content $out -Raw }
Write-Output '--- arm stdout ---'
Write-Output $armText

Force-Foreground $form.Handle
Start-Sleep -Milliseconds 400

if ([ContinuityWin]::GetForegroundWindow() -ne $form.Handle) {
    Write-Output 'RESULT: FAIL scroller window does not have focus'
    Stop-Process -Id $typperProc.Id -Force -ErrorAction SilentlyContinue
    $form.Close()
    exit 1
}

[System.Windows.Forms.SendKeys]::SendWait('{F8}')
Start-Sleep -Milliseconds 500

$clock = [System.Diagnostics.Stopwatch]::StartNew()
while ($clock.Elapsed.TotalSeconds -lt $seconds) {
    [System.Windows.Forms.Application]::DoEvents()
    if ([ContinuityWin]::GetForegroundWindow() -ne $form.Handle) { Force-Foreground $form.Handle }
    Start-Sleep -Milliseconds 25
}

$typedWords = $script:pos
$correctWords = $script:correct
[System.Windows.Forms.SendKeys]::SendWait('{F8}')
Start-Sleep -Seconds 3
[System.Windows.Forms.Application]::DoEvents()

$fgPid = 0
[ContinuityWin]::GetWindowThreadProcessId([ContinuityWin]::GetForegroundWindow(), [ref]$fgPid) | Out-Null
$hiddenAfterStop = ($fgPid -ne $typperProc.Id)

[System.Windows.Forms.SendKeys]::SendWait('{F9}')
Start-Sleep -Seconds 2
$fgPid = 0
[ContinuityWin]::GetWindowThreadProcessId([ContinuityWin]::GetForegroundWindow(), [ref]$fgPid) | Out-Null
$shownOnF9 = ($fgPid -eq $typperProc.Id)
Write-Output ('console hidden after stop: ' + $hiddenAfterStop + ' shown on F9: ' + $shownOnF9)

$total = 0
$now = 0
if (Test-Path $logPath) { $now = ([regex]::Matches((Get-Content $logPath -Raw), 'ocr:')).Count }
$total = $now - $logBefore

Write-Output ('typed words: ' + $typedWords + ' correct: ' + $correctWords + ' captures: ' + $total)

$armText = ''
if (Test-Path $out) { $armText = Get-Content $out -Raw }
Write-Output '--- arm stdout after typing ---'
Write-Output $armText
Write-Output '--- typper.log tail ---'
if (Test-Path $logPath) { Get-Content $logPath -Tail 12 | Write-Output }

Stop-Process -Id $typperProc.Id -Force -ErrorAction SilentlyContinue
$form.Close()

$pass = ($typedWords -ge 30) -and ($correctWords -ge [Math]::Floor($typedWords * 0.75)) -and ($total -ge 5) -and ($armText -match 'WPM') -and $hiddenAfterStop -and $shownOnF9
if ($pass) {
    Remove-Item $out, $err, $png -ErrorAction SilentlyContinue
    Write-Output 'RESULT: PASS continuous typing'
    exit 0
}

Write-Output 'RESULT: FAIL continuous typing'
exit 1
