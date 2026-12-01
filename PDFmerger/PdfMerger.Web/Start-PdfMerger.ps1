$ErrorActionPreference = 'Stop'
$address = 'http://localhost:5000/'
$exe = Join-Path $PSScriptRoot 'PdfMerger.Web.exe'
$mutex = [Threading.Mutex]::new($false, 'Local\PdfMerger.Launcher')
$locked = $false
try {
    try { $locked = $mutex.WaitOne([TimeSpan]::FromSeconds(45)) }
    catch [Threading.AbandonedMutexException] { $locked = $true }
    if (-not $locked) { throw 'Another launcher is still starting PDF Merger. Please try again.' }
    if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'PdfMerger.Web.exe was not found next to the startup script.' }

    $existing = @(Get-Process -Name 'PdfMerger.Web' -ErrorAction SilentlyContinue)
    $listeners = @(Get-NetTCPConnection -LocalPort 5000 -State Listen -ErrorAction SilentlyContinue)
    if ($listeners.Count -gt 0) {
        $owners = @($existing | Where-Object { $id = $_.Id; $listeners | Where-Object { $_.OwningProcess -eq $id } })
        if ($owners.Count -eq 0) { throw 'Port 5000 is already in use by another application. PDF Merger was not started.' }
        $app = $owners[0]
    }
    elseif ($existing.Count -gt 0) {
        $app = $existing[0]
    }
    else {
        $env:ASPNETCORE_ENVIRONMENT = 'Production'
        $env:DOTNET_ENVIRONMENT = 'Production'
        $app = Start-Process -FilePath $exe -ArgumentList @('--urls', 'http://localhost:5000') -WorkingDirectory $PSScriptRoot -WindowStyle Hidden -PassThru
    }

    $deadline = [DateTime]::UtcNow.AddSeconds(30)
    $ready = $false
    while ([DateTime]::UtcNow -lt $deadline) {
        $app.Refresh()
        if ($app.HasExited) { throw 'PDF Merger exited before it became ready.' }
        $owned = @(Get-NetTCPConnection -LocalPort 5000 -State Listen -ErrorAction SilentlyContinue | Where-Object { $_.OwningProcess -eq $app.Id })
        if ($owned.Count -gt 0) {
            try {
                $response = Invoke-WebRequest -Uri $address -UseBasicParsing -TimeoutSec 2
                if ($response.StatusCode -eq 200) { $ready = $true; break }
            } catch { }
        }
        Start-Sleep -Milliseconds 500
    }
    if (-not $ready) { throw 'PDF Merger did not become available at localhost:5000 within 30 seconds.' }
    Start-Process $address
}
catch {
    Write-Host "Unable to start PDF Merger: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
finally {
    if ($locked) { $mutex.ReleaseMutex() }
    $mutex.Dispose()
}
