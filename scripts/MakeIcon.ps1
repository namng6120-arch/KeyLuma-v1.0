Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent $PSScriptRoot
$iconPath = Join-Path $root 'assets\KeyLuma.ico'

$bitmap = [Drawing.Bitmap]::new(64,64)
$graphics = [Drawing.Graphics]::FromImage($bitmap)
$graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
$shape = [Drawing.Drawing2D.GraphicsPath]::new()
$shape.AddArc(1,1,28,28,180,90)
$shape.AddArc(35,1,28,28,270,90)
$shape.AddArc(35,35,28,28,0,90)
$shape.AddArc(1,35,28,28,90,90)
$shape.CloseFigure()
$gradient = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Rectangle]::new(0,0,64,64),[Drawing.Color]::FromArgb(212,188,255),[Drawing.Color]::FromArgb(132,104,247),120)
$graphics.FillPath($gradient,$shape)
$pen = [Drawing.Pen]::new([Drawing.Color]::FromArgb(37,26,62),4)
$pen.StartCap = $pen.EndCap = [Drawing.Drawing2D.LineCap]::Round
$pen.LineJoin = [Drawing.Drawing2D.LineJoin]::Round
$graphics.DrawLines($pen,[Drawing.Point[]]@([Drawing.Point]::new(14,37),[Drawing.Point]::new(24,21),[Drawing.Point]::new(32,32),[Drawing.Point]::new(40,21),[Drawing.Point]::new(50,37)))
$graphics.DrawLine($pen,14,45,50,45)
$png = [IO.MemoryStream]::new()
$bitmap.Save($png,[Drawing.Imaging.ImageFormat]::Png)
$out = [IO.BinaryWriter]::new([IO.File]::Create($iconPath))
$out.Write([uint16]0); $out.Write([uint16]1); $out.Write([uint16]1)
$out.Write([byte]64); $out.Write([byte]64); $out.Write([byte]0); $out.Write([byte]0)
$out.Write([uint16]1); $out.Write([uint16]32); $out.Write([uint32]$png.Length); $out.Write([uint32]22)
$out.Write($png.ToArray()); $out.Dispose()
$graphics.Dispose(); $bitmap.Dispose(); $gradient.Dispose(); $pen.Dispose(); $shape.Dispose(); $png.Dispose()
Write-Output "Generated: $iconPath"
