# Generates Clippped\app.ico — a multi-size icon (16/20/24/32/48/64/128/256)
# packed as PNG-encoded entries (modern Windows ICO format).
#
# Design: rounded square, gradient blue background, white clipboard glyph
# (clip + paper outline + 3 horizontal lines representing content).
# Three lines also nod to the triple-p in "Clippped".
#
# Run from repo root:  pwsh .\tools\generate-icon.ps1

Add-Type -AssemblyName System.Drawing

$sizes = @(16, 20, 24, 32, 48, 64, 128, 256)
$outDir = Join-Path $PSScriptRoot '..\Clippped'
$outIco = Join-Path $outDir 'app.ico'

function New-Bitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit

    # Background: rounded square with vertical gradient blue.
    $radius = [Math]::Max(2, [int]($size * 0.18))
    $rect = New-Object System.Drawing.Rectangle 0, 0, $size, $size

    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $radius * 2
    $path.AddArc($rect.X, $rect.Y, $d, $d, 180, 90)
    $path.AddArc($rect.Right - $d, $rect.Y, $d, $d, 270, 90)
    $path.AddArc($rect.Right - $d, $rect.Bottom - $d, $d, $d, 0, 90)
    $path.AddArc($rect.X, $rect.Bottom - $d, $d, $d, 90, 90)
    $path.CloseFigure()

    $top = [System.Drawing.Color]::FromArgb(255, 59, 130, 246)   # #3B82F6
    $bot = [System.Drawing.Color]::FromArgb(255, 30, 64, 175)    # #1E40AF
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, $top, $bot, 90.0
    $g.FillPath($brush, $path)
    $brush.Dispose()
    $path.Dispose()

    # Clipboard glyph (white):
    #   - paper rectangle (rounded)
    #   - clip tab on top
    #   - three horizontal content lines
    $white = [System.Drawing.Color]::White
    $whiteBrush = New-Object System.Drawing.SolidBrush $white

    # Paper rectangle
    $paperW = [int]($size * 0.52)
    $paperH = [int]($size * 0.62)
    $paperX = [int](($size - $paperW) / 2)
    $paperY = [int](($size - $paperH) / 2 + $size * 0.04)
    $paperR = [Math]::Max(1, [int]($size * 0.06))

    $paperPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $pd = $paperR * 2
    $paperPath.AddArc($paperX, $paperY, $pd, $pd, 180, 90)
    $paperPath.AddArc($paperX + $paperW - $pd, $paperY, $pd, $pd, 270, 90)
    $paperPath.AddArc($paperX + $paperW - $pd, $paperY + $paperH - $pd, $pd, $pd, 0, 90)
    $paperPath.AddArc($paperX, $paperY + $paperH - $pd, $pd, $pd, 90, 90)
    $paperPath.CloseFigure()
    $g.FillPath($whiteBrush, $paperPath)
    $paperPath.Dispose()

    # Clip tab on top
    $clipW = [int]($paperW * 0.55)
    $clipH = [Math]::Max(2, [int]($size * 0.10))
    $clipX = [int]($paperX + ($paperW - $clipW) / 2)
    $clipY = [int]($paperY - $clipH * 0.55)
    $clipR = [Math]::Max(1, [int]($size * 0.04))
    $clipPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $cd = $clipR * 2
    $clipPath.AddArc($clipX, $clipY, $cd, $cd, 180, 90)
    $clipPath.AddArc($clipX + $clipW - $cd, $clipY, $cd, $cd, 270, 90)
    $clipPath.AddArc($clipX + $clipW - $cd, $clipY + $clipH - $cd, $cd, $cd, 0, 90)
    $clipPath.AddArc($clipX, $clipY + $clipH - $cd, $cd, $cd, 90, 90)
    $clipPath.CloseFigure()
    $g.FillPath($whiteBrush, $clipPath)
    $clipPath.Dispose()

    # Three content lines on the paper (only at 24px+ — disappear at small sizes)
    if ($size -ge 24) {
        $blue = [System.Drawing.Color]::FromArgb(255, 30, 64, 175)
        $blueBrush = New-Object System.Drawing.SolidBrush $blue

        $lineH = [Math]::Max(1, [int]($size * 0.045))
        $lineW1 = [int]($paperW * 0.62)
        $lineW2 = [int]($paperW * 0.74)
        $lineW3 = [int]($paperW * 0.50)
        $lineX = $paperX + [int]($paperW * 0.13)
        $lineY1 = $paperY + [int]($paperH * 0.30)
        $gap = [int]($paperH * 0.16)

        $g.FillRectangle($blueBrush, $lineX, $lineY1, $lineW1, $lineH)
        $g.FillRectangle($blueBrush, $lineX, $lineY1 + $gap, $lineW2, $lineH)
        $g.FillRectangle($blueBrush, $lineX, $lineY1 + $gap * 2, $lineW3, $lineH)
        $blueBrush.Dispose()
    }

    $whiteBrush.Dispose()
    $g.Dispose()
    return $bmp
}

# Build PNG bytes for each size
$pngBlobs = foreach ($s in $sizes) {
    $bmp = New-Bitmap $s
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    [PSCustomObject]@{ Size = $s; Bytes = $ms.ToArray() }
}

# Write ICO container
# ICONDIR (6 bytes): reserved=0, type=1, count
# ICONDIRENTRY x N (16 bytes each)
# Then PNG data for each entry
$ico = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter $ico
$bw.Write([UInt16]0)                    # reserved
$bw.Write([UInt16]1)                    # type = 1 (icon)
$bw.Write([UInt16]$pngBlobs.Count)      # image count

$dataOffset = 6 + (16 * $pngBlobs.Count)
foreach ($blob in $pngBlobs) {
    $w = if ($blob.Size -ge 256) { 0 } else { [byte]$blob.Size }
    $h = $w
    $bw.Write([byte]$w)                 # width  (0 means 256)
    $bw.Write([byte]$h)                 # height (0 means 256)
    $bw.Write([byte]0)                  # palette colors
    $bw.Write([byte]0)                  # reserved
    $bw.Write([UInt16]1)                # color planes
    $bw.Write([UInt16]32)               # bits per pixel
    $bw.Write([UInt32]$blob.Bytes.Length)
    $bw.Write([UInt32]$dataOffset)
    $dataOffset += $blob.Bytes.Length
}
foreach ($blob in $pngBlobs) {
    $bw.Write($blob.Bytes)
}
$bw.Flush()

[System.IO.File]::WriteAllBytes($outIco, $ico.ToArray())
$bw.Dispose()
$ico.Dispose()

Write-Output "Wrote $outIco ($([System.IO.File]::ReadAllBytes($outIco).Length) bytes, $($pngBlobs.Count) sizes)"
