# Draws the Nova app icon (a four-point star) and writes src/Nova.App/nova.ico.
# Only needed if you change the artwork; the generated .ico is part of the project.
Add-Type -AssemblyName System.Drawing

$out = Join-Path $PSScriptRoot "..\src\Nova.App\nova.ico"
$sizes = 16, 24, 32, 48, 64, 128, 256
$images = @()

foreach ($size in $sizes) {
    $bitmap = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $s = $size / 32.0
    $rect = New-Object System.Drawing.RectangleF 0, 0, $size, $size
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect,
        ([System.Drawing.Color]::FromArgb(139, 124, 255)), ([System.Drawing.Color]::FromArgb(53, 201, 214)), 45.0
    $g.FillEllipse($brush, 0, 0, $size - 1, $size - 1)

    $star = New-Object System.Drawing.Drawing2D.GraphicsPath
    $curves = @(
        @(16, 5, 17.3, 12, 20, 14.7, 27, 16),
        @(27, 16, 20, 17.3, 17.3, 20, 16, 27),
        @(16, 27, 14.7, 20, 12, 17.3, 5, 16),
        @(5, 16, 12, 14.7, 14.7, 12, 16, 5)
    )
    foreach ($c in $curves) {
        $star.AddBezier([single]($c[0]*$s), [single]($c[1]*$s), [single]($c[2]*$s), [single]($c[3]*$s),
                        [single]($c[4]*$s), [single]($c[5]*$s), [single]($c[6]*$s), [single]($c[7]*$s))
    }
    $star.CloseFigure()
    $g.FillPath([System.Drawing.Brushes]::White, $star)
    $g.Dispose()

    $stream = New-Object System.IO.MemoryStream
    $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    $images += , $stream.ToArray()
    $bitmap.Dispose()
}

# ICO container holding PNG images (supported since Windows Vista).
$ico = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $ico
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$images[$i].Length); $w.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($image in $images) { $w.Write($image) }
$w.Flush()
[System.IO.File]::WriteAllBytes([System.IO.Path]::GetFullPath($out), $ico.ToArray())
Write-Output "Wrote $([System.IO.Path]::GetFullPath($out))"
