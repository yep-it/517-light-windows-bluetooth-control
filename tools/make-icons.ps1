# Draws the app icon, the same lamp shape as in the Android app, and a variant with a red dot for failures.
Add-Type -AssemblyName System.Drawing
$assets = Join-Path $PSScriptRoot '..\src\LampRemote.App\Assets'

function New-Picture([int]$size, [bool]$problem) {
    $b = [System.Drawing.Bitmap]::new($size, $size); $g = [System.Drawing.Graphics]::FromImage($b)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'; $g.ScaleTransform($size / 32, $size / 32)
    $r = 7; $back = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $back.AddArc(0, 0, 2*$r, 2*$r, 180, 90); $back.AddArc(32-2*$r, 0, 2*$r, 2*$r, 270, 90)
    $back.AddArc(32-2*$r, 32-2*$r, 2*$r, 2*$r, 0, 90); $back.AddArc(0, 32-2*$r, 2*$r, 2*$r, 90, 90); $back.CloseFigure()
    $g.FillPath([System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml('#1C1B22')), $back)
    function Get-Diamond([single]$d) { , [System.Drawing.PointF[]]@([System.Drawing.PointF]::new(16, 16-$d), [System.Drawing.PointF]::new(16+$d, 16), [System.Drawing.PointF]::new(16, 16+$d), [System.Drawing.PointF]::new(16-$d, 16)) }
    $ring = [System.Drawing.Drawing2D.GraphicsPath]::new([System.Drawing.Drawing2D.FillMode]::Alternate)
    $ring.AddPolygon((Get-Diamond 13)); $ring.AddPolygon((Get-Diamond 8.5))
    $g.FillPath([System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml('#FFC36B')), $ring)
    $g.FillPolygon([System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml('#FF5FA8')), (Get-Diamond 4.5))
    if ($problem) {
        $g.FillEllipse([System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml('#1C1B22')), 16, 16, 16, 16)
        $g.FillEllipse([System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml('#FF4D4D')), 18, 18, 13, 13)
    }
    $g.Dispose(); $m = [System.IO.MemoryStream]::new(); $b.Save($m, 'Png'); $b.Dispose(); , $m.ToArray()
}

function Save-Icon([string]$name, [bool]$problem) {
    $sizes = 16, 20, 24, 32, 48, 64, 256
    $pictures = foreach ($s in $sizes) { , (New-Picture $s $problem) }
    $w = [System.IO.BinaryWriter]::new([System.IO.File]::Create((Join-Path (Resolve-Path $assets) $name)))
    $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $side = [byte]($sizes[$i] % 256)
        $w.Write($side); $w.Write($side); $w.Write([byte]0); $w.Write([byte]0); $w.Write([uint16]1); $w.Write([uint16]32)
        $w.Write([uint32]$pictures[$i].Length); $w.Write([uint32]$offset); $offset += $pictures[$i].Length
    }
    foreach ($p in $pictures) { $w.Write([byte[]]$p) }
    $w.Dispose()
}

Save-Icon 'lamp.ico' $false
Save-Icon 'lamp-problem.ico' $true
