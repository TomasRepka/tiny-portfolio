param(
    [string] $OutputDirectory = (Join-Path $PSScriptRoot 'generated')
)

$ErrorActionPreference = 'Stop'
$outputPath = [System.IO.Path]::GetFullPath($OutputDirectory)
$targets = @(
    @{ Name = 'large-100kib.json'; Bytes = 100KB },
    @{ Name = 'large-1mib.json'; Bytes = 1MB },
    @{ Name = 'large-10mib.json'; Bytes = 10MB },
    @{ Name = 'large-50mib.json'; Bytes = 50MB }
)

[System.IO.Directory]::CreateDirectory($outputPath) | Out-Null
foreach ($target in $targets) {
    $targetPath = Join-Path $outputPath $target.Name
    if ([System.IO.File]::Exists($targetPath)) {
        throw "File already exists; choose an empty output directory: $targetPath"
    }
}

$padding = 'abcdefghijklmnopqrstuvwxyz0123456789' * 27
foreach ($target in $targets) {
    $targetPath = Join-Path $outputPath $target.Name
    $stream = [System.IO.File]::Open($targetPath, [System.IO.FileMode]::CreateNew, [System.IO.FileAccess]::Write, [System.IO.FileShare]::None)
    try {
        $writer = [System.IO.StreamWriter]::new($stream, [System.Text.UTF8Encoding]::new($false), 65536, $true)
        try {
            $writer.Write('{"items":[')
            $written = 10
            $index = 0
            while ($written -lt ($target.Bytes - 2)) {
                $prefix = if ($index -eq 0) { '' } else { ',' }
                $record = $prefix + '{"id":' + $index + ',"name":"' + $padding + '","active":true}'
                $writer.Write($record)
                $written += $record.Length
                $index++
            }
            $writer.Write(']}')
        }
        finally { $writer.Dispose() }
    }
    finally { $stream.Dispose() }
    Get-Item -LiteralPath $targetPath | Select-Object FullName, Length
}
