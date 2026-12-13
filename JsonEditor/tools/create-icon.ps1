param(
    [string] $OutputPath = (Join-Path $PSScriptRoot '../JsonEditor.Desktop/Assets/JsonEditor.ico')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$sizes = @(16, 32, 48, 256)
$images = [System.Collections.Generic.List[byte[]]]::new()
foreach ($size in $sizes) {
    $bitmap = [System.Drawing.Bitmap]::new($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
        $graphics.Clear([System.Drawing.Color]::Transparent)
        $shape = [System.Drawing.Drawing2D.GraphicsPath]::new()
        $radius = [single]($size * 0.18)
        $side = [single]($size - 1)
        $shape.AddArc(0, 0, $radius, $radius, 180, 90)
        $shape.AddArc(($side - $radius), 0, $radius, $radius, 270, 90)
        $shape.AddArc(($side - $radius), ($side - $radius), $radius, $radius, 0, 90)
        $shape.AddArc(0, ($side - $radius), $radius, $radius, 90, 90)
        $shape.CloseFigure()
        $background = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(24, 76, 122))
        $foreground = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::White)
        $font = [System.Drawing.Font]::new('Consolas', [single]($size * 0.48), [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
        $format = [System.Drawing.StringFormat]::new()
        $format.Alignment = [System.Drawing.StringAlignment]::Center
        $format.LineAlignment = [System.Drawing.StringAlignment]::Center
        try {
            $graphics.FillPath($background, $shape)
            $graphics.DrawString('{ }', $font, $foreground, [System.Drawing.RectangleF]::new(0, 0, $size, $size), $format)
        }
        finally { $format.Dispose(); $font.Dispose(); $foreground.Dispose(); $background.Dispose(); $shape.Dispose() }
        $buffer = [System.IO.MemoryStream]::new()
        try { $bitmap.Save($buffer, [System.Drawing.Imaging.ImageFormat]::Png); $images.Add($buffer.ToArray()) }
        finally { $buffer.Dispose() }
    }
    finally { $graphics.Dispose(); $bitmap.Dispose() }
}

$absoluteOutput = [System.IO.Path]::GetFullPath($OutputPath)
[System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($absoluteOutput)) | Out-Null
$stream = [System.IO.File]::Open($absoluteOutput, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write, [System.IO.FileShare]::None)
$writer = [System.IO.BinaryWriter]::new($stream)
try {
    $writer.Write([ushort]0); $writer.Write([ushort]1); $writer.Write([ushort]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($index = 0; $index -lt $sizes.Count; $index++) {
        $dimension = if ($sizes[$index] -eq 256) { 0 } else { $sizes[$index] }
        $writer.Write([byte]$dimension); $writer.Write([byte]$dimension); $writer.Write([byte]0); $writer.Write([byte]0)
        $writer.Write([ushort]1); $writer.Write([ushort]32); $writer.Write([uint32]$images[$index].Length); $writer.Write([uint32]$offset)
        $offset += $images[$index].Length
    }
    foreach ($image in $images) { $writer.Write($image) }
}
finally { $writer.Dispose(); $stream.Dispose() }
Get-Item -LiteralPath $absoluteOutput | Select-Object FullName, Length
