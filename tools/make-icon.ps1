param(
    [string]$Out = "$PSScriptRoot\..\src\DesktopFX\app.ico"
)

Add-Type -AssemblyName System.Drawing

$size = 256
$bmp = [System.Drawing.Bitmap]::new($size, $size)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.Clear([System.Drawing.Color]::Transparent)

# round background
$cOuter = [System.Drawing.Color]::FromArgb(255, 24, 33, 58)
$cInner = [System.Drawing.Color]::FromArgb(255, 11, 14, 23)
$bg = [System.Drawing.SolidBrush]::new($cOuter)
$inner = [System.Drawing.SolidBrush]::new($cInner)
$g.FillEllipse($bg, 6, 6, $size - 12, $size - 12)
$g.FillEllipse($inner, 26, 26, $size - 52, $size - 52)

# six-arm snowflake
$cLine = [System.Drawing.Color]::FromArgb(255, 150, 196, 255)
$pen = [System.Drawing.Pen]::new($cLine, 12)
$pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
$pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
$cx = 128.0
$cy = 128.0
for ($i = 0; $i -lt 6; $i++) {
    $a = $i * [Math]::PI / 3.0 - [Math]::PI / 2.0
    $x2 = $cx + [Math]::Cos($a) * 82
    $y2 = $cy + [Math]::Sin($a) * 82
    $g.DrawLine($pen, [single]$cx, [single]$cy, [single]$x2, [single]$y2)

    $bx = $cx + [Math]::Cos($a) * 48
    $by = $cy + [Math]::Sin($a) * 48
    foreach ($off in @(-0.55, 0.55)) {
        $ba = $a + $off
        $ex = $bx + [Math]::Cos($ba) * 26
        $ey = $by + [Math]::Sin($ba) * 26
        $g.DrawLine($pen, [single]$bx, [single]$by, [single]$ex, [single]$ey)
    }
}

# center highlight
$white = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::White)
$g.FillEllipse($white, 116, 116, 24, 24)

# PNG data
$ms = [System.IO.MemoryStream]::new()
$bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
$png = $ms.ToArray()

$g.Dispose()
$pen.Dispose()
$white.Dispose()
$bg.Dispose()
$inner.Dispose()
$bmp.Dispose()

# assemble ICO (single 256x256 PNG entry)
$outMs = [System.IO.MemoryStream]::new()
$bw = [System.IO.BinaryWriter]::new($outMs)
$bw.Write([UInt16]0)          # reserved
$bw.Write([UInt16]1)          # type = icon
$bw.Write([UInt16]1)          # count
$bw.Write([Byte]0)            # width 256
$bw.Write([Byte]0)            # height 256
$bw.Write([Byte]0)            # colors
$bw.Write([Byte]0)            # reserved
$bw.Write([UInt16]1)          # planes
$bw.Write([UInt16]32)         # bpp
$bw.Write([UInt32]$png.Length)
$bw.Write([UInt32]22)         # offset
$bw.Write($png)
$bw.Flush()

$dir = Split-Path -Parent $Out
if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
[System.IO.File]::WriteAllBytes($Out, $outMs.ToArray())
$bw.Dispose()
$outMs.Dispose()
$ms.Dispose()
Write-Host "icon written: $Out"
