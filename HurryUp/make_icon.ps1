Add-Type -AssemblyName System.Drawing

$outDir = Join-Path $PSScriptRoot "Assets\Icons"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$outPath = Join-Path $outDir "hurryup.ico"

function Fill-GridRect {
    param(
        [System.Drawing.Graphics]$Graphics,
        [double]$Unit,
        [int]$X, [int]$Y, [int]$W, [int]$H,
        [string]$Hex
    )
    $px1 = [int][Math]::Round($X * $Unit)
    $py1 = [int][Math]::Round($Y * $Unit)
    $px2 = [int][Math]::Round(($X + $W) * $Unit)
    $py2 = [int][Math]::Round(($Y + $H) * $Unit)
    $brush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml($Hex))
    try {
        $Graphics.FillRectangle($brush, $px1, $py1, ($px2 - $px1), ($py2 - $py1))
    } finally {
        $brush.Dispose()
    }
}

$sizes = @(16, 32, 48, 256)
$pngList = New-Object 'System.Collections.Generic.List[byte[]]'

foreach ($size in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::None
        $g.Clear([System.Drawing.Color]::Transparent)

        $u = $size / 16.0

        # Peeking pink post-it (top right)
        Fill-GridRect $g $u 11 4 4 6 "#4D3F6B"
        Fill-GridRect $g $u 12 5 2 4 "#FFE3E8"
        Fill-GridRect $g $u 12 6 1 1 "#E05A6D"

        # Peeking yellow post-it (bottom right)
        Fill-GridRect $g $u 11 9 4 4 "#4D3F6B"
        Fill-GridRect $g $u 12 10 2 2 "#FFF4C7"

        # Main notebook outer ink border
        Fill-GridRect $g $u 1 1 11 14 "#4D3F6B"

        # Purple title bar + mini corner dots
        Fill-GridRect $g $u 2 2 9 3 "#9E8AD1"
        Fill-GridRect $g $u 3 3 1 1 "#FFFFFF"
        Fill-GridRect $g $u 9 3 1 1 "#FFFFFF"

        # Title divider + white paper body
        Fill-GridRect $g $u 2 5 9 1 "#4D3F6B"
        Fill-GridRect $g $u 2 6 9 8 "#FFFFFF"

        # Task 1 line + green progress bar
        Fill-GridRect $g $u 3 7 5 1 "#4D3F6B"
        Fill-GridRect $g $u 3 8 7 2 "#E5EAFA"
        Fill-GridRect $g $u 3 8 5 2 "#63B884"

        # Task 2 line + yellow progress bar
        Fill-GridRect $g $u 3 11 4 1 "#9D88D0"
        Fill-GridRect $g $u 3 12 7 1 "#E5EAFA"
        Fill-GridRect $g $u 3 12 3 1 "#F0BE45"

        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $pngList.Add($ms.ToArray())
        $ms.Dispose()
    } finally {
        $g.Dispose()
        $bmp.Dispose()
    }
}

$fs = [System.IO.File]::Create($outPath)
$bw = New-Object System.IO.BinaryWriter($fs)
try {
    # ICONDIR header
    $bw.Write([uint16]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]$pngList.Count)

    $offset = 6 + (16 * $pngList.Count)
    for ($i = 0; $i -lt $pngList.Count; $i++) {
        $dim = if ($sizes[$i] -eq 256) { [byte]0 } else { [byte]$sizes[$i] }
        $bytes = $pngList[$i]

        # ICONDIRENTRY
        $bw.Write([byte]$dim)
        $bw.Write([byte]$dim)
        $bw.Write([byte]0)
        $bw.Write([byte]0)
        $bw.Write([uint16]1)
        $bw.Write([uint16]32)
        $bw.Write([uint32]$bytes.Length)
        $bw.Write([uint32]$offset)

        $offset += $bytes.Length
    }

    foreach ($bytes in $pngList) {
        $bw.Write($bytes)
    }
} finally {
    $bw.Dispose()
    $fs.Dispose()
}

Write-Host "Generated: $outPath"