param(
    [string]$OutDir = "$PSScriptRoot\..\src\DesktopFX\icons"
)

Add-Type -AssemblyName System.Drawing

New-Item -ItemType Directory -Path $OutDir -Force | Out-Null

function New-Canvas {
    $bmp = New-Object System.Drawing.Bitmap 256, 256
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $bg = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 24, 33, 58))
    $inner = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 11, 14, 23))
    $g.FillEllipse($bg, 6, 6, 244, 244)
    $g.FillEllipse($inner, 26, 26, 204, 204)
    $bg.Dispose()
    $inner.Dispose()

    return @($bmp, $g)
}

function Save-Ico([System.Drawing.Bitmap]$bmp, [string]$path) {
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $png = $ms.ToArray()

    $out = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter $out
    $bw.Write([UInt16]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]1)
    $bw.Write([Byte]0)
    $bw.Write([Byte]0)
    $bw.Write([Byte]0)
    $bw.Write([Byte]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]32)
    $bw.Write([UInt32]$png.Length)
    $bw.Write([UInt32]22)
    $bw.Write($png)
    $bw.Flush()

    [System.IO.File]::WriteAllBytes($path, $out.ToArray())
    $bw.Dispose()
    $out.Dispose()
    $ms.Dispose()
}

# ---- Sparkle ----
$canvas = New-Canvas
$bmp = $canvas[0]; $g = $canvas[1]
$pts = @(
    (New-Object System.Drawing.PointF 128, 14),
    (New-Object System.Drawing.PointF 156, 100),
    (New-Object System.Drawing.PointF 242, 128),
    (New-Object System.Drawing.PointF 156, 156),
    (New-Object System.Drawing.PointF 128, 242),
    (New-Object System.Drawing.PointF 100, 156),
    (New-Object System.Drawing.PointF 14, 128),
    (New-Object System.Drawing.PointF 100, 100)
)
$path = New-Object System.Drawing.Drawing2D.GraphicsPath
$path.AddPolygon($pts)
$brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush (
    (New-Object System.Drawing.PointF 60, 40),
    (New-Object System.Drawing.PointF 196, 216),
    [System.Drawing.Color]::FromArgb(255, 255, 244, 196),
    [System.Drawing.Color]::FromArgb(255, 255, 173, 92))
$g.FillPath($brush, $path)
$white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(235, 255, 255, 255))
$g.FillEllipse($white, 112, 112, 32, 32)
$brush.Dispose(); $path.Dispose(); $white.Dispose(); $g.Dispose()
Save-Ico $bmp (Join-Path $OutDir "sparkle.ico")
$bmp.Dispose()

# ---- Firefly ----
$canvas = New-Canvas
$bmp = $canvas[0]; $g = $canvas[1]
foreach ($layer in @(@(96, 32), @(66, 80), @(36, 190), @(18, 255))) {
    $r = [int]$layer[0]; $a = [int]$layer[1]
    $b = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb($a, 255, 209, 102))
    $g.FillEllipse($b, 128 - $r, 128 - $r, $r * 2, $r * 2)
    $b.Dispose()
}
$core = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 255, 250, 225))
$g.FillEllipse($core, 116, 116, 24, 24)
$core.Dispose(); $g.Dispose()
Save-Ico $bmp (Join-Path $OutDir "firefly.ico")
$bmp.Dispose()

# ---- Leaf ----
$canvas = New-Canvas
$bmp = $canvas[0]; $g = $canvas[1]
$g.TranslateTransform(128, 128)
$g.RotateTransform(-35)
$leaf = New-Object System.Drawing.Drawing2D.GraphicsPath
$leaf.AddEllipse(-46, -80, 92, 160)
$leafBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush (
    (New-Object System.Drawing.PointF -40, -70),
    (New-Object System.Drawing.PointF 40, 70),
    [System.Drawing.Color]::FromArgb(255, 150, 255, 170),
    [System.Drawing.Color]::FromArgb(255, 40, 190, 120))
$g.FillPath($leafBrush, $leaf)
$vein = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(160, 20, 90, 60), 6)
$g.DrawLine($vein, 0, -62, 0, 62)
$leafBrush.Dispose(); $leaf.Dispose(); $vein.Dispose()
$g.ResetTransform(); $g.Dispose()
Save-Ico $bmp (Join-Path $OutDir "leaf.ico")
$bmp.Dispose()

# ---- Bubble ----
$canvas = New-Canvas
$bmp = $canvas[0]; $g = $canvas[1]
$fill = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(36, 126, 231, 255))
$g.FillEllipse($fill, 48, 48, 160, 160)
$pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 126, 231, 255), 12)
$pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
$pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
$g.DrawEllipse($pen, 48, 48, 160, 160)
$shine = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(220, 255, 255, 255))
$g.FillEllipse($shine, 84, 68, 44, 28)
$fill.Dispose(); $pen.Dispose(); $shine.Dispose(); $g.Dispose()
Save-Ico $bmp (Join-Path $OutDir "bubble.ico")
$bmp.Dispose()

# ---- Planet ----
$canvas = New-Canvas
$bmp = $canvas[0]; $g = $canvas[1]
$planet = New-Object System.Drawing.Drawing2D.LinearGradientBrush (
    (New-Object System.Drawing.PointF 78, 70),
    (New-Object System.Drawing.PointF 178, 186),
    [System.Drawing.Color]::FromArgb(255, 196, 160, 255),
    [System.Drawing.Color]::FromArgb(255, 120, 80, 220))
$g.FillEllipse($planet, 58, 58, 140, 140)
$ring = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 255, 209, 102), 10)
$g.TranslateTransform(128, 128)
$g.RotateTransform(-18)
$g.DrawEllipse($ring, -118, -34, 236, 68)
$g.ResetTransform()
$planet.Dispose(); $ring.Dispose(); $g.Dispose()
Save-Ico $bmp (Join-Path $OutDir "planet.ico")
$bmp.Dispose()

# ---- Moon ----
$canvas = New-Canvas
$bmp = $canvas[0]; $g = $canvas[1]
$moon = New-Object System.Drawing.Drawing2D.LinearGradientBrush (
    (New-Object System.Drawing.PointF 60, 50),
    (New-Object System.Drawing.PointF 200, 210),
    [System.Drawing.Color]::FromArgb(255, 255, 245, 190),
    [System.Drawing.Color]::FromArgb(255, 255, 190, 80))
$g.FillEllipse($moon, 54, 54, 148, 148)
$cut = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 11, 14, 23))
$g.FillEllipse($cut, 100, 46, 148, 148)
$star = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 255, 255, 255))
$g.FillEllipse($star, 172, 62, 14, 14)
$moon.Dispose(); $cut.Dispose(); $star.Dispose(); $g.Dispose()
Save-Ico $bmp (Join-Path $OutDir "moon.ico")
$bmp.Dispose()

# ---- Cloud ----
$canvas = New-Canvas
$bmp = $canvas[0]; $g = $canvas[1]
$cloud = New-Object System.Drawing.Drawing2D.LinearGradientBrush (
    (New-Object System.Drawing.PointF 70, 80),
    (New-Object System.Drawing.PointF 190, 180),
    [System.Drawing.Color]::FromArgb(255, 235, 246, 255),
    [System.Drawing.Color]::FromArgb(255, 150, 200, 240))
$g.FillEllipse($cloud, 56, 108, 84, 84)
$g.FillEllipse($cloud, 96, 74, 104, 104)
$g.FillEllipse($cloud, 150, 108, 74, 74)
$g.FillRectangle($cloud, 62, 146, 150, 40)
$cloud.Dispose(); $g.Dispose()
Save-Ico $bmp (Join-Path $OutDir "cloud.ico")
$bmp.Dispose()

# ---- Heart ----
$canvas = New-Canvas
$bmp = $canvas[0]; $g = $canvas[1]
$heart = New-Object System.Drawing.Drawing2D.LinearGradientBrush (
    (New-Object System.Drawing.PointF 70, 60),
    (New-Object System.Drawing.PointF 190, 220),
    [System.Drawing.Color]::FromArgb(255, 255, 140, 175),
    [System.Drawing.Color]::FromArgb(255, 224, 52, 104))
$g.FillEllipse($heart, 52, 58, 92, 92)
$g.FillEllipse($heart, 112, 58, 92, 92)
$heartPath = New-Object System.Drawing.Drawing2D.GraphicsPath
$heartPath.AddPolygon(@(
    (New-Object System.Drawing.PointF 52, 104),
    (New-Object System.Drawing.PointF 204, 104),
    (New-Object System.Drawing.PointF 128, 222)))
$g.FillPath($heart, $heartPath)
$heart.Dispose(); $heartPath.Dispose(); $g.Dispose()
Save-Ico $bmp (Join-Path $OutDir "heart.ico")
$bmp.Dispose()

# ---- Diamond ----
$canvas = New-Canvas
$bmp = $canvas[0]; $g = $canvas[1]
$diamond = New-Object System.Drawing.Drawing2D.LinearGradientBrush (
    (New-Object System.Drawing.PointF 80, 40),
    (New-Object System.Drawing.PointF 180, 210),
    [System.Drawing.Color]::FromArgb(255, 200, 248, 255),
    [System.Drawing.Color]::FromArgb(255, 56, 189, 248))
$diamondPath = New-Object System.Drawing.Drawing2D.GraphicsPath
$diamondPath.AddPolygon(@(
    (New-Object System.Drawing.PointF 128, 34),
    (New-Object System.Drawing.PointF 198, 86),
    (New-Object System.Drawing.PointF 128, 222),
    (New-Object System.Drawing.PointF 58, 86)))
$g.FillPath($diamond, $diamondPath)
$facets = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(180, 255, 255, 255), 4)
$g.DrawLine($facets, 58, 86, 198, 86)
$g.DrawLine($facets, 128, 34, 108, 86)
$g.DrawLine($facets, 128, 34, 148, 86)
$diamond.Dispose(); $diamondPath.Dispose(); $facets.Dispose(); $g.Dispose()
Save-Ico $bmp (Join-Path $OutDir "diamond.ico")
$bmp.Dispose()

# ---- Flame ----
$canvas = New-Canvas
$bmp = $canvas[0]; $g = $canvas[1]
$flame = New-Object System.Drawing.Drawing2D.LinearGradientBrush (
    (New-Object System.Drawing.PointF 128, 50),
    (New-Object System.Drawing.PointF 128, 220),
    [System.Drawing.Color]::FromArgb(255, 255, 224, 120),
    [System.Drawing.Color]::FromArgb(255, 255, 92, 40))
$flamePath = New-Object System.Drawing.Drawing2D.GraphicsPath
$flamePath.StartFigure()
$flamePath.AddBezier(128, 226, 48, 168, 76, 104, 104, 80)
$flamePath.AddBezier(104, 80, 112, 118, 136, 122, 132, 60)
$flamePath.AddBezier(132, 60, 202, 128, 208, 178, 128, 226)
$flamePath.CloseFigure()
$g.FillPath($flame, $flamePath)
$inner = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(220, 255, 255, 220))
$g.FillEllipse($inner, 106, 150, 44, 52)
$flame.Dispose(); $flamePath.Dispose(); $inner.Dispose(); $g.Dispose()
Save-Ico $bmp (Join-Path $OutDir "flame.ico")
$bmp.Dispose()

# ---- Bolt ----
$canvas = New-Canvas
$bmp = $canvas[0]; $g = $canvas[1]
$bolt = New-Object System.Drawing.Drawing2D.LinearGradientBrush (
    (New-Object System.Drawing.PointF 100, 30),
    (New-Object System.Drawing.PointF 170, 220),
    [System.Drawing.Color]::FromArgb(255, 255, 246, 170),
    [System.Drawing.Color]::FromArgb(255, 255, 190, 40))
$boltPath = New-Object System.Drawing.Drawing2D.GraphicsPath
$boltPath.AddPolygon(@(
    (New-Object System.Drawing.PointF 142, 28),
    (New-Object System.Drawing.PointF 72, 140),
    (New-Object System.Drawing.PointF 118, 140),
    (New-Object System.Drawing.PointF 102, 228),
    (New-Object System.Drawing.PointF 188, 104),
    (New-Object System.Drawing.PointF 138, 104)))
$g.FillPath($bolt, $boltPath)
$bolt.Dispose(); $boltPath.Dispose(); $g.Dispose()
Save-Ico $bmp (Join-Path $OutDir "bolt.ico")
$bmp.Dispose()

Write-Host "icons written: $OutDir"
