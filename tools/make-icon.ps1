# Draws the Vecto mark and writes assets\icon.ico (16 to 256 px) and assets\logo.png.
Add-Type -AssemblyName System.Drawing
$out = Join-Path (Split-Path $PSScriptRoot) 'assets'

function New-Mark([int]$s) {
    $b = New-Object Drawing.Bitmap $s, $s
    $g = [Drawing.Graphics]::FromImage($b)
    $g.SmoothingMode = 'AntiAlias'
    $r = [single]($s * 0.46)
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    $e = $s - $r
    $p.AddArc(0, 0, $r, $r, 180, 90); $p.AddArc($e, 0, $r, $r, 270, 90)
    $p.AddArc($e, $e, $r, $r, 0, 90); $p.AddArc(0, $e, $r, $r, 90, 90); $p.CloseFigure()
    $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 11, 12, 14))), $p)
    $poly = {
        param($color, $pts)
        $a = for ($i = 0; $i -lt $pts.Count; $i += 2) { New-Object Drawing.PointF ([single]($s * (0.22 + 0.56 * $pts[$i]))), ([single]($s * (0.21 + 0.56 * $pts[$i + 1]))) }
        $g.FillPolygon((New-Object Drawing.SolidBrush $color), [Drawing.PointF[]]$a)
    }
    & $poly ([Drawing.Color]::FromArgb(255, 45, 92, 158)) @(0.94, 0.14, 0.66, 0.14, 0.50, 0.63, 0.58, 0.88)
    & $poly ([Drawing.Color]::FromArgb(255, 90, 162, 255)) @(0.06, 0.14, 0.34, 0.14, 0.58, 0.88, 0.42, 0.88)
    $g.Dispose()
    $b
}

$sizes = 16, 20, 24, 32, 48, 64, 256
$pngs = foreach ($s in $sizes) {
    $b = New-Mark $s; $m = New-Object IO.MemoryStream
    $b.Save($m, [Drawing.Imaging.ImageFormat]::Png); $b.Dispose()
    , $m.ToArray()
}
$f = New-Object IO.MemoryStream
$w = New-Object IO.BinaryWriter $f
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$at = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $d = [byte]($sizes[$i] % 256)
    $w.Write($d); $w.Write($d); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$at); $at += $pngs[$i].Length
}
foreach ($p in $pngs) { $w.Write([byte[]]$p) }
[IO.File]::WriteAllBytes((Join-Path $out 'icon.ico'), $f.ToArray())
$b = New-Mark 256; $b.Save((Join-Path $out 'logo.png')); $b.Dispose()
