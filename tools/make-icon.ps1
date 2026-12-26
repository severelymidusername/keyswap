# Draws KeySwap/images/icon.png: the header's keyboard between the movement button's two half arrows.
# Run with Windows PowerShell from anywhere.
Add-Type -AssemblyName System.Drawing

$size = 512
$bitmap = New-Object System.Drawing.Bitmap $size, $size
$g = [System.Drawing.Graphics]::FromImage($bitmap)
$g.SmoothingMode = 'AntiAlias'
$g.Clear([System.Drawing.Color]::Transparent)

# The window's palette (UI/Theme.cs).
function Get-Color($hex) { [System.Drawing.ColorTranslator]::FromHtml($hex) }
$accent = Get-Color '#8FD3F4'
$deep = Get-Color '#2E6C94'
$night = Get-Color '#10161E'
$white = Get-Color '#E8F4FB'

function New-RoundedPath($x, $y, $w, $h, $r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $path
}

# Tile
$tile = New-RoundedPath 8 8 496 496 104
$g.FillPath((New-Object System.Drawing.SolidBrush $night), $tile)
$g.DrawPath((New-Object System.Drawing.Pen $deep, 14), $tile)

# Keyboard
$g.FillPath((New-Object System.Drawing.SolidBrush $white), (New-RoundedPath 126 174 260 164 26))
$key = New-Object System.Drawing.SolidBrush $night
foreach ($row in 0, 1) {
    foreach ($column in 0..4) {
        $g.FillPath($key, (New-RoundedPath (148 + $column * 46) (198 + $row * 44) 32 30 7))
    }
}
$g.FillPath($key, (New-RoundedPath 148 286 32 30 7))
$g.FillPath($key, (New-RoundedPath 194 286 124 30 7))
$g.FillPath($key, (New-RoundedPath 332 286 32 30 7))

# Half arrows, both running clockwise
$radius = 198
$centre = 256
$pen = New-Object System.Drawing.Pen $accent, 30
$pen.StartCap = 'Round'
$brush = New-Object System.Drawing.SolidBrush $accent
foreach ($start in 115, 295) {
    $sweep = 122
    $g.DrawArc($pen, $centre - $radius, $centre - $radius, 2 * $radius, 2 * $radius, $start, $sweep)

    $angle = ($start + $sweep) * [Math]::PI / 180
    $outX = [Math]::Cos($angle); $outY = [Math]::Sin($angle)
    $aheadX = - $outY; $aheadY = $outX
    $endX = $centre + $radius * $outX; $endY = $centre + $radius * $outY
    $head = [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF ($endX + 58 * $aheadX), ($endY + 58 * $aheadY)),
        (New-Object System.Drawing.PointF ($endX + 40 * $outX), ($endY + 40 * $outY)),
        (New-Object System.Drawing.PointF ($endX - 40 * $outX), ($endY - 40 * $outY)))
    $g.FillPolygon($brush, $head)
}

$folder = Join-Path $PSScriptRoot '..\KeySwap\images'
New-Item -ItemType Directory -Force $folder | Out-Null
$bitmap.Save((Join-Path $folder 'icon.png'), [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose()
$bitmap.Dispose()
