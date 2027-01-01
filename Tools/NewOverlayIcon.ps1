param([Parameter(Mandatory)][string]$OutputPath)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

# Draw in a 64 x 64 coordinate space so the tray and desktop use the same silhouette.
function Add-OverlayFacet($Canvas, [string]$Color, [int[]]$Coordinates) {
    $points = for ($i = 0; $i -lt $Coordinates.Length; $i += 2) {
        [Drawing.Point]::new($Coordinates[$i], $Coordinates[$i + 1])
    }
    $brush = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($Color))
    try { $Canvas.FillPolygon($brush, [Drawing.Point[]]$points) }
    finally { $brush.Dispose() }
}

$frames = foreach ($size in 16, 20, 24, 32, 48, 64, 256) {
    $image = [Drawing.Bitmap]::new($size, $size)
    $canvas = [Drawing.Graphics]::FromImage($image)
    $png = [IO.MemoryStream]::new()
    try {
        $canvas.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $canvas.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::Half
        $canvas.ScaleTransform($size / 64, $size / 64)
        $ink = '#170E24'

        # The upper diamonds overlap the lower ones, leaving two violet chevrons.
        Add-OverlayFacet $canvas $ink      (32, 26, 64, 44, 32, 63, 0, 44)
        Add-OverlayFacet $canvas '#9055DC' (32, 31, 56, 44, 32, 58, 8, 44)
        Add-OverlayFacet $canvas '#6239A7' (32, 31, 56, 44, 32, 58)
        Add-OverlayFacet $canvas $ink      (32, 13, 64, 31, 32, 50, 0, 31)
        Add-OverlayFacet $canvas '#C49AFF' (32, 18, 56, 31, 32, 45, 8, 31)
        Add-OverlayFacet $canvas '#9D66EA' (32, 18, 56, 31, 32, 45)

        Add-OverlayFacet $canvas $ink      (32, 0, 64, 18, 32, 37, 0, 18)
        Add-OverlayFacet $canvas '#D8BFFF' (32, 5, 56, 18, 32, 32, 8, 18)
        Add-OverlayFacet $canvas '#F8EDFF' (32, 5, 32, 18, 8, 18)
        Add-OverlayFacet $canvas '#AA77F1' (32, 18, 56, 18, 32, 32)
        Add-OverlayFacet $canvas '#F1E3FF' (32, 11, 45, 18, 32, 25, 19, 18)

        $image.Save($png, [Drawing.Imaging.ImageFormat]::Png)
        [pscustomobject]@{ Size = $size; Bytes = $png.ToArray() }
    } finally {
        $png.Dispose()
        $canvas.Dispose()
        $image.Dispose()
    }
}

# ICO directory followed by one transparent PNG per size. A zero dimension means 256.
$writer = [IO.BinaryWriter]::new([IO.File]::Create($OutputPath))
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$frames.Count)
    $offset = 6 + 16 * $frames.Count
    foreach ($frame in $frames) {
        $writer.Write([byte]($frame.Size % 256))
        $writer.Write([byte]($frame.Size % 256))
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$frame.Bytes.Length)
        $writer.Write([uint32]$offset)
        $offset += $frame.Bytes.Length
    }
    foreach ($frame in $frames) { $writer.Write($frame.Bytes) }
} finally { $writer.Dispose() }
