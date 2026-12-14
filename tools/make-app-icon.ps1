param(
    [string]$Out = "$PSScriptRoot\..\src\DesktopFX\app.ico"
)

Add-Type -AssemblyName System.Drawing

function New-RoundedPath([double]$x, [double]$y, [double]$w, [double]$h, [double]$r) {
    $p = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $d = $r * 2
    $p.AddArc([single]$x, [single]$y, [single]$d, [single]$d, 180, 90)
    $p.AddArc([single]($x + $w - $d), [single]$y, [single]$d, [single]$d, 270, 90)
    $p.AddArc([single]($x + $w - $d), [single]($y + $h - $d), [single]$d, [single]$d, 0, 90)
    $p.AddArc([single]$x, [single]($y + $h - $d), [single]$d, [single]$d, 90, 90)
    $p.CloseFigure()
    return $p
}

function New-StarPath([double]$cx, [double]$cy, [double]$outer, [double]$inner) {
    $p = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $k = $inner * 0.70710678
    $points = @(
        [System.Drawing.PointF]::new([single]$cx, [single]($cy - $outer)),
        [System.Drawing.PointF]::new([single]($cx + $k), [single]($cy - $k)),
        [System.Drawing.PointF]::new([single]($cx + $outer), [single]$cy),
        [System.Drawing.PointF]::new([single]($cx + $k), [single]($cy + $k)),
        [System.Drawing.PointF]::new([single]$cx, [single]($cy + $outer)),
        [System.Drawing.PointF]::new([single]($cx - $k), [single]($cy + $k)),
        [System.Drawing.PointF]::new([single]($cx - $outer), [single]$cy),
        [System.Drawing.PointF]::new([single]($cx - $k), [single]($cy - $k))
    )
    $p.AddPolygon($points)
    return $p
}

function New-IconPng([int]$size) {
    $scale = $size / 256.0
    $bmp = [System.Drawing.Bitmap]::new($size, $size)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    # Dark rounded background
    $inset = 8 * $scale
    $bgPath = New-RoundedPath $inset $inset (256 * $scale - $inset * 2) (256 * $scale - $inset * 2) (54 * $scale)
    $bgBrush = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
        [System.Drawing.PointF]::new(28 * $scale, 18 * $scale),
        [System.Drawing.PointF]::new(232 * $scale, 244 * $scale),
        [System.Drawing.Color]::FromArgb(255, 28, 37, 66),
        [System.Drawing.Color]::FromArgb(255, 9, 12, 21))
    $g.FillPath($bgBrush, $bgPath)

    if ($size -ge 24) {
        $border = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(110, 66, 86, 132), [single](1.6 * $scale))
        $g.DrawPath($border, $bgPath)
        $border.Dispose()
    }

    $cx = 124 * $scale
    $cy = 131 * $scale

    # Soft golden halo
    if ($size -ge 32) {
        $haloPath = [System.Drawing.Drawing2D.GraphicsPath]::new()
        $haloPath.AddEllipse([single]($cx - 102 * $scale), [single]($cy - 102 * $scale),
                             [single](204 * $scale), [single](204 * $scale))
        $halo = [System.Drawing.Drawing2D.PathGradientBrush]::new($haloPath)
        $halo.CenterColor = [System.Drawing.Color]::FromArgb(58, 255, 201, 120)
        $halo.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 255, 201, 120))
        $halo.CenterPoint = [System.Drawing.PointF]::new([single]$cx, [single]$cy)
        $g.FillPath($halo, $haloPath)
        $halo.Dispose()
        $haloPath.Dispose()
    }

    # Main four-point glimmer
    $star = New-StarPath $cx $cy (86 * $scale) (28 * $scale)
    $starBrush = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
        [System.Drawing.PointF]::new(($cx - 52 * $scale), ($cy - 72 * $scale)),
        [System.Drawing.PointF]::new(($cx + 64 * $scale), ($cy + 82 * $scale)),
        [System.Drawing.Color]::FromArgb(255, 255, 247, 214),
        [System.Drawing.Color]::FromArgb(255, 255, 169, 82))
    $g.FillPath($starBrush, $star)

    # White core
    $core = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(235, 255, 255, 255))
    $cr = 15 * $scale
    $g.FillEllipse($core, [single]($cx - $cr), [single]($cy - $cr), [single]($cr * 2), [single]($cr * 2))

    # Small blue glimmer at upper right
    $sx = 191 * $scale
    $sy = 71 * $scale
    if ($size -ge 32) {
        $smallStar = New-StarPath $sx $sy (27 * $scale) (8.5 * $scale)
        $smallBrush = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
            [System.Drawing.PointF]::new(($sx - 18 * $scale), ($sy - 22 * $scale)),
            [System.Drawing.PointF]::new(($sx + 18 * $scale), ($sy + 22 * $scale)),
            [System.Drawing.Color]::FromArgb(255, 233, 250, 255),
            [System.Drawing.Color]::FromArgb(255, 79, 195, 247))
        $g.FillPath($smallBrush, $smallStar)
        $g.FillEllipse($core, [single]($sx - 4.5 * $scale), [single]($sy - 4.5 * $scale),
                       [single](9 * $scale), [single](9 * $scale))
        $smallBrush.Dispose()
        $smallStar.Dispose()
    }
    else {
        $dot = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 123, 214, 255))
        $dr = 3.4 * $scale
        $g.FillEllipse($dot, [single]($sx - $dr), [single]($sy - $dr), [single]($dr * 2), [single]($dr * 2))
        $dot.Dispose()
    }

    # Tiny sparks
    if ($size -ge 40) {
        $gold = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(210, 255, 205, 132))
        $blue = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(200, 123, 214, 255))
        $white = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(180, 255, 255, 255))
        $g.FillEllipse($gold, [single](66 * $scale), [single](194 * $scale), [single](6.4 * $scale), [single](6.4 * $scale))
        $g.FillEllipse($blue, [single](200 * $scale), [single](170 * $scale), [single](4.6 * $scale), [single](4.6 * $scale))
        $g.FillEllipse($white, [single](82 * $scale), [single](66 * $scale), [single](3.6 * $scale), [single](3.6 * $scale))
        $gold.Dispose(); $blue.Dispose(); $white.Dispose()
    }

    $core.Dispose()
    $starBrush.Dispose()
    $star.Dispose()
    $bgBrush.Dispose()
    $bgPath.Dispose()
    $g.Dispose()

    $ms = [System.IO.MemoryStream]::new()
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bytes = $ms.ToArray()
    $ms.Dispose()
    $bmp.Dispose()
    return ,$bytes
}

$sizes = @(16, 20, 24, 32, 48, 64, 128, 256)
$blobs = [System.Collections.Generic.List[byte[]]]::new()
foreach ($s in $sizes) {
    $blobs.Add((New-IconPng $s))
}

$outMs = [System.IO.MemoryStream]::new()
$bw = [System.IO.BinaryWriter]::new($outMs)
$bw.Write([UInt16]0)
$bw.Write([UInt16]1)
$bw.Write([UInt16]$sizes.Count)

$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $blob = $blobs[$i]
    $dim = if ($s -ge 256) { 0 } else { $s }
    $bw.Write([Byte]$dim)
    $bw.Write([Byte]$dim)
    $bw.Write([Byte]0)
    $bw.Write([Byte]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]32)
    $bw.Write([UInt32]$blob.Length)
    $bw.Write([UInt32]$offset)
    $offset += $blob.Length
}
foreach ($blob in $blobs) {
    $bw.Write($blob)
}
$bw.Flush()

$dir = Split-Path -Parent $Out
if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
[System.IO.File]::WriteAllBytes($Out, $outMs.ToArray())
$bw.Dispose()
$outMs.Dispose()

$preview = Join-Path $env:TEMP "glimmer-icon-256.png"
[System.IO.File]::WriteAllBytes($preview, $blobs[$sizes.Count - 1])
Write-Host "icon written: $Out"
Write-Host "preview: $preview"
