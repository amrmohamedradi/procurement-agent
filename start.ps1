# Starts Docker Desktop, PostgreSQL and the API, then opens the browser.
Set-Location $PSScriptRoot
$url = 'https://localhost:7180/swagger/index.html'
$dockerBin = 'C:\Program Files\Docker\Docker\resources\bin'
if (Test-Path $dockerBin) { $env:PATH += ";$dockerBin" }

function Test-Engine { cmd /c 'docker info >nul 2>nul'; return $LASTEXITCODE -eq 0 }

if (-not (Test-Path '\\.\pipe\dockerDesktopLinuxEngine') -or -not (Test-Engine)) {
    Write-Host 'Starting Docker Desktop. This can take a minute...'
    Start-Process 'C:\Program Files\Docker\Docker\Docker Desktop.exe'
    $deadline = (Get-Date).AddMinutes(3)
    while (-not ((Test-Path '\\.\pipe\dockerDesktopLinuxEngine') -and (Test-Engine))) {
        if ((Get-Date) -gt $deadline) { Write-Host 'Docker did not start. Open Docker Desktop and look for an error.' -ForegroundColor Red; exit 1 }
        Start-Sleep 2
    }
}

Write-Host 'Starting the database...'
docker compose up -d --wait
if ($LASTEXITCODE -ne 0) { Write-Host 'The database did not start.' -ForegroundColor Red; exit 1 }

if (Get-NetTCPConnection -LocalPort 7180 -State Listen -ErrorAction SilentlyContinue) {
    Write-Host 'The API is already running. Opening the browser.'
    Start-Process $url
    exit 0
}

# Opens the browser once the API answers.
Start-Job -ArgumentList $url {
    param($url)
    foreach ($i in 1..90) {
        $client = New-Object Net.Sockets.TcpClient
        try { $client.Connect('localhost', 7180); Start-Process $url; break } catch { Start-Sleep 1 } finally { $client.Dispose() }
    }
} | Out-Null

Write-Host 'Starting the API. Keep this window open.' -ForegroundColor Green
dotnet run --project src/Mowared.Api
