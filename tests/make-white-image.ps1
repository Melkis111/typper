$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$project = 'C:\Users\Vadik1337Bandit\Desktop\typper'
$path = Join-Path $project 'tests\ocr-white.png'

$bmp = New-Object System.Drawing.Bitmap(1200, 200)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.Clear([System.Drawing.Color]::White)
$font = New-Object System.Drawing.Font('Consolas', 22)
$brush = [System.Drawing.Brushes]::Black
$g.DrawString('the quick brown fox jumps over the lazy dog', $font, $brush, 20, 20)
$g.DrawString('white background should read fine 789', $font, $brush, 20, 70)
$g.DrawString('third line for OCR test', $font, $brush, 20, 120)
$g.Dispose()
$bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
Write-Output ('saved ' + $path)
