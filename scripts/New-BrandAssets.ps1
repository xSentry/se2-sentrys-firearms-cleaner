#Requires -Version 7.0
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$assetDirectory = Join-Path (Split-Path -Parent $PSScriptRoot) 'packaging\Assets'
New-Item -ItemType Directory -Force -Path $assetDirectory | Out-Null

function Write-Mark {
    param([int]$Size, [string]$FileName)

    $bitmap = [System.Drawing.Bitmap]::new($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $gold = [System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml('#FFCA62'))
    $ink = [System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml('#171C23'))
    try {
        $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.Clear([System.Drawing.Color]::Transparent)
        $scale = [single]($Size * 0.79 / 52)
        $graphics.TranslateTransform([single](($Size - 46 * $scale) / 2), [single](($Size - 52 * $scale) / 2))
        $graphics.ScaleTransform($scale, $scale)

        $shield = [System.Drawing.PointF[]]@(
            [System.Drawing.PointF]::new(2, 2), [System.Drawing.PointF]::new(44, 2),
            [System.Drawing.PointF]::new(44, 31), [System.Drawing.PointF]::new(23, 49), [System.Drawing.PointF]::new(2, 31))
        $mark = [System.Drawing.PointF[]]@(
            [System.Drawing.PointF]::new(11, 11), [System.Drawing.PointF]::new(36, 11), [System.Drawing.PointF]::new(36, 18),
            [System.Drawing.PointF]::new(19, 18), [System.Drawing.PointF]::new(19, 22), [System.Drawing.PointF]::new(32, 22),
            [System.Drawing.PointF]::new(32, 31), [System.Drawing.PointF]::new(24, 38), [System.Drawing.PointF]::new(15, 31),
            [System.Drawing.PointF]::new(22, 31), [System.Drawing.PointF]::new(26, 27), [System.Drawing.PointF]::new(11, 27))
        $graphics.FillPolygon($gold, $shield)
        $graphics.FillPolygon($ink, $mark)
        $bitmap.Save($FileName, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $gold.Dispose()
        $ink.Dispose()
        $graphics.Dispose()
        $bitmap.Dispose()
    }
}

Write-Mark 44 (Join-Path $assetDirectory 'Square44x44Logo.png')
Write-Mark 150 (Join-Path $assetDirectory 'Square150x150Logo.png')
Write-Mark 50 (Join-Path $assetDirectory 'StoreLogo.png')
$iconImage = Join-Path ([System.IO.Path]::GetTempPath()) ('firearms-icon-' + [guid]::NewGuid().ToString('N') + '.png')
try {
    Write-Mark 256 $iconImage
    $iconPayload = [System.IO.File]::ReadAllBytes($iconImage)
    $writer = [System.IO.BinaryWriter]::new([System.IO.File]::Create((Join-Path $assetDirectory 'Cleaner.ico')))
    try {
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]1)
        $writer.Write([uint32]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$iconPayload.Length)
        $writer.Write([uint32]22)
        $writer.Write($iconPayload)
    }
    finally {
        $writer.Dispose()
    }
}
finally {
    if (Test-Path -LiteralPath $iconImage) { Remove-Item -LiteralPath $iconImage }
}
