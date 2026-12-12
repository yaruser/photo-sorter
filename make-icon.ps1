Add-Type -AssemblyName System.Drawing

$out = Join-Path $PSScriptRoot 'app.ico'

function New-RoundedPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $p.AddArc($x, $y, $r * 2, $r * 2, 180, 90)
    $p.AddArc($x + $w - $r * 2, $y, $r * 2, $r * 2, 270, 90)
    $p.AddArc($x + $w - $r * 2, $y + $h - $r * 2, $r * 2, $r * 2, 0, 90)
    $p.AddArc($x, $y + $h - $r * 2, $r * 2, $r * 2, 90, 90)
    $p.CloseFigure()
    return $p
}

function Draw-Card($g, [float]$cx, [float]$cy, [float]$w, [float]$h, [float]$angle) {
    $state = $g.Save()
    $g.TranslateTransform($cx, $cy)
    $g.RotateTransform($angle)
    $x = -$w / 2
    $y = -$h / 2

    $p = New-RoundedPath $x $y $w $h 8
    $brush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 255, 255))
    $g.FillPath($brush, $p)
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(80, 90, 90, 90)), 2
    $g.DrawPath($pen, $p)
    $brush.Dispose(); $pen.Dispose(); $p.Dispose()

    $ix = $x + 6; $iy = $y + 6; $iw = $w - 12; $ih = $h - 12
    $inner = New-RoundedPath $ix $iy $iw $ih 5
    $sky = New-Object System.Drawing.Drawing2D.LinearGradientBrush `
        ([System.Drawing.PointF]::new(0, $iy)), ([System.Drawing.PointF]::new(0, $iy + $ih)), `
        ([System.Drawing.Color]::FromArgb(255, 143, 197, 235)), ([System.Drawing.Color]::FromArgb(255, 216, 237, 248))
    $g.FillPath($sky, $inner)
    $sky.Dispose()

    $g.SetClip($inner)
    $mountain = New-Object System.Drawing.Drawing2D.GraphicsPath
    $mountain.AddPolygon([System.Drawing.PointF[]]@(
        [System.Drawing.PointF]::new($ix, $iy + $ih),
        [System.Drawing.PointF]::new($ix + $iw * 0.38, $iy + $ih * 0.42),
        [System.Drawing.PointF]::new($ix + $iw * 0.62, $iy + $ih * 0.66),
        [System.Drawing.PointF]::new($ix + $iw * 0.80, $iy + $ih * 0.50),
        [System.Drawing.PointF]::new($ix + $iw, $iy + $ih)))
    $green = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 47, 122, 74))
    $g.FillPath($green, $mountain)
    $green.Dispose(); $mountain.Dispose()

    $sun = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 247, 178, 60))
    $g.FillEllipse($sun, $ix + $iw * 0.62, $iy + $ih * 0.12, $iw * 0.20, $iw * 0.20)
    $sun.Dispose()

    $g.ResetClip()
    $inner.Dispose()
    $g.Restore($state)
}

function Draw-Icon([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.ScaleTransform(($size / 256.0), ($size / 256.0))

    Draw-Card $g 96 116 96 122 -8
    Draw-Card $g 156 108 90 116 7

    if ($size -ge 32) {
        $tab = New-RoundedPath 34 92 104 34 8
        $back = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 197, 133, 24))
        $g.FillPath($back, $tab)
        $tab.Dispose(); $back.Dispose()
    }

    $bodyPath = New-RoundedPath 22 116 212 118 16
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush `
        ([System.Drawing.PointF]::new(0, 116)), ([System.Drawing.PointF]::new(0, 234)), `
        ([System.Drawing.Color]::FromArgb(255, 255, 208, 102)), ([System.Drawing.Color]::FromArgb(255, 233, 156, 30))
    $g.FillPath($grad, $bodyPath)
    $grad.Dispose()

    $penEdge = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(90, 150, 96, 10)), 2
    $g.DrawPath($penEdge, $bodyPath)
    $penEdge.Dispose()
    $bodyPath.Dispose()

    $gloss = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(70, 255, 255, 255))
    $g.FillRectangle($gloss, 34, 126, 188, 9)
    $gloss.Dispose()

    $g.Dispose()
    return $bmp
}

# BMP-представление кадра (так иконку понимают все версии Windows и .NET)
function Get-IconDibData([System.Drawing.Bitmap]$bmp) {
    $w = $bmp.Width
    $h = $bmp.Height
    $rect = New-Object System.Drawing.Rectangle 0, 0, $w, $h
    $data = $bmp.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $stride = $data.Stride
    $raw = New-Object byte[] ($stride * $h)
    [System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $raw, 0, $raw.Length)
    $bmp.UnlockBits($data)

    $maskRow = [int][Math]::Ceiling($w / 32.0) * 4
    $xorSize = $w * $h * 4
    $andSize = $maskRow * $h
    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter($ms)

    # BITMAPINFOHEADER
    $bw.Write([UInt32]40)
    $bw.Write([Int32]$w)
    $bw.Write([Int32]($h * 2))
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]32)
    $bw.Write([UInt32]0)
    $bw.Write([UInt32]($xorSize + $andSize))
    $bw.Write([Int32]0)
    $bw.Write([Int32]0)
    $bw.Write([UInt32]0)
    $bw.Write([UInt32]0)

    # пиксели снизу вверх (BGRA)
    for ($y = $h - 1; $y -ge 0; $y--) {
        $rowStart = $y * $stride
        for ($x = 0; $x -lt $w; $x++) {
            $i = $rowStart + $x * 4
            $bw.Write($raw[$i])
            $bw.Write($raw[$i + 1])
            $bw.Write($raw[$i + 2])
            $bw.Write($raw[$i + 3])
        }
    }
    # AND-маска
    for ($i = 0; $i -lt $andSize; $i++) { $bw.Write([byte]0) }

    $bw.Flush()
    $bytes = $ms.ToArray()
    $bw.Dispose(); $ms.Dispose()
    return ,$bytes
}

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$frames = New-Object System.Collections.ArrayList
foreach ($s in $sizes) {
    $bmp = Draw-Icon $s
    [void]$frames.Add((Get-IconDibData $bmp))
    $bmp.Dispose()
}

$ms = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($ms)
$bw.Write([UInt16]0)
$bw.Write([UInt16]1)
$bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $dim = if ($s -ge 256) { 0 } else { $s }
    $bw.Write([byte]$dim)
    $bw.Write([byte]$dim)
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]32)
    $bw.Write([UInt32]$frames[$i].Length)
    $bw.Write([UInt32]$offset)
    $offset += $frames[$i].Length
}
foreach ($f in $frames) { $bw.Write($f) }
$bw.Flush()
[System.IO.File]::WriteAllBytes($out, $ms.ToArray())
$bw.Dispose(); $ms.Dispose()

Write-Host ("ICO: {0}  {1:N0} bytes" -f $out, (Get-Item $out).Length)
