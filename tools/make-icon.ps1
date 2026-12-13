# Draws the Peninsula app icon (an island pill on a gradient tile) and writes it as a multi-size .ico.
#   powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1
# The output, src\Peninsula.App\Assets\peninsula.ico, is committed; rerun this only to change the design.
Add-Type -AssemblyName System.Drawing

function New-RoundedPath([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
  $p = New-Object System.Drawing.Drawing2D.GraphicsPath
  $d = $r * 2
  $p.AddArc($x, $y, $d, $d, 180, 90)
  $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
  $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
  $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
  $p.CloseFigure()
  return $p
}

function New-IconPng([int]$size) {
  $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode = 'AntiAlias'
  $g.Clear([System.Drawing.Color]::Transparent)
  $s = [single]$size

  # Tile: a rounded square with a blue-to-violet gradient.
  $tile = New-RoundedPath ($s * 0.03) ($s * 0.03) ($s * 0.94) ($s * 0.94) ($s * 0.22)
  $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush ((New-Object System.Drawing.PointF 0, 0), (New-Object System.Drawing.PointF $s, $s), ([System.Drawing.Color]::FromArgb(255, 79, 140, 255)), ([System.Drawing.Color]::FromArgb(255, 139, 92, 246)))
  $g.FillPath($grad, $tile)

  # The island: a dark pill near the top, like the real one on screen.
  $pill = New-RoundedPath ($s * 0.17) ($s * 0.30) ($s * 0.66) ($s * 0.26) ($s * 0.13)
  $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 14, 14, 20))), $pill)

  # A bright dot (the disc) and two bars (the visualizer) inside it.
  $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
  $g.FillEllipse($white, $s * 0.215, $s * 0.345, $s * 0.17, $s * 0.17)
  $g.FillPath($white, (New-RoundedPath ($s * 0.58) ($s * 0.375) ($s * 0.045) ($s * 0.11) ($s * 0.0225)))
  $g.FillPath($white, (New-RoundedPath ($s * 0.65) ($s * 0.34) ($s * 0.045) ($s * 0.18) ($s * 0.0225)))
  $g.FillPath($white, (New-RoundedPath ($s * 0.72) ($s * 0.39) ($s * 0.045) ($s * 0.08) ($s * 0.0225)))
  $g.Dispose()

  $ms = New-Object System.IO.MemoryStream
  $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
  $bmp.Dispose()
  return ,$ms.ToArray()
}

$sizes = 16, 24, 32, 48, 64, 128, 256
$images = foreach ($size in $sizes) { ,(New-IconPng $size) }

$out = Join-Path $PSScriptRoot '..\src\Peninsula.App\Assets\peninsula.ico'
New-Item -ItemType Directory -Force (Split-Path $out) | Out-Null
$stream = [System.IO.File]::Create($out)
$w = New-Object System.IO.BinaryWriter $stream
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
$w.Dispose(); $stream.Dispose()
"Wrote $out"
