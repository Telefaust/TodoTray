# TodoTray — Copyright (c) Andrey "Telefaust" Bogachev
# Генерирует src\app.ico и src\app_alert.ico (с красной точкой) — 16..256 px, PNG внутри ICO.
Add-Type -AssemblyName System.Drawing

function New-TodoIcon([string]$out, [bool]$alert) {
    $sizes = 16, 20, 24, 32, 40, 48, 64, 256
    $pngs = @()
    foreach ($s in $sizes) {
        $bmp = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.SmoothingMode = 'AntiAlias'
        $g.Clear([System.Drawing.Color]::Transparent)
        $m = [math]::Max(1, [int]($s / 16))
        $r = [int]($s * 0.22)
        $w = $s - 2 * $m - 1
        $path = New-Object System.Drawing.Drawing2D.GraphicsPath
        $path.AddArc($m, $m, $r, $r, 180, 90)
        $path.AddArc($m + $w - $r, $m, $r, $r, 270, 90)
        $path.AddArc($m + $w - $r, $m + $w - $r, $r, $r, 0, 90)
        $path.AddArc($m, $m + $w - $r, $r, $r, 90, 90)
        $path.CloseFigure()
        $br = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 37, 99, 200))
        $g.FillPath($br, $path)
        $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), ([single]([math]::Max(2.0, $s * 0.13)))
        $pen.StartCap = 'Round'; $pen.EndCap = 'Round'; $pen.LineJoin = 'Round'
        $pts = [System.Drawing.PointF[]]@(
            (New-Object System.Drawing.PointF ($s * 0.26), ($s * 0.52)),
            (New-Object System.Drawing.PointF ($s * 0.43), ($s * 0.69)),
            (New-Object System.Drawing.PointF ($s * 0.75), ($s * 0.33)))
        $g.DrawLines($pen, $pts)
        if ($alert) {
            $d = [int]($s * 9 / 16)
            $dot = New-Object System.Drawing.Rectangle ($s - $d), ($s - $d), ($d - 1), ($d - 1)
            $red = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 220, 30, 30))
            $g.FillEllipse($red, $dot)
            $wp = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), ([single]([math]::Max(1.0, $s / 16.0)))
            $g.DrawEllipse($wp, $dot)
        }
        $g.Dispose()
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $pngs += , $ms.ToArray()
        $bmp.Dispose()
    }
    $fs = [System.IO.File]::Create($out)
    $bw = New-Object System.IO.BinaryWriter $fs
    $bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $s = $sizes[$i]; $b = if ($s -ge 256) { 0 } else { $s }
        $bw.Write([byte]$b); $bw.Write([byte]$b); $bw.Write([byte]0); $bw.Write([byte]0)
        $bw.Write([uint16]1); $bw.Write([uint16]32)
        $bw.Write([uint32]$pngs[$i].Length); $bw.Write([uint32]$offset)
        $offset += $pngs[$i].Length
    }
    foreach ($p in $pngs) { $bw.Write($p) }
    $bw.Close()
    Write-Host "Written $out"
}

$src = Join-Path $PSScriptRoot '..\src'
New-TodoIcon (Join-Path $src 'app.ico') $false
New-TodoIcon (Join-Path $src 'app_alert.ico') $true
