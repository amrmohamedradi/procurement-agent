# Starts Docker Desktop, PostgreSQL, the screens and the API, then opens the browser.
Set-Location $PSScriptRoot
$url = 'https://localhost:7180/'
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

# The API serves the built screens, so build them when the source is newer.
$built = Get-Item 'src/Mowared.Api/wwwroot/index.html' -ErrorAction SilentlyContinue
# A folder changes when a font is added, even if the file is old.
$newest = @(Get-Item 'web/fonts') + @(Get-ChildItem 'web/fonts' -Recurse -Directory) + @(Get-ChildItem 'web/src', 'web/public', 'web/index.html', 'web/package-lock.json', 'web/vite.config.ts' -Recurse -File) |
    Sort-Object LastWriteTime | Select-Object -Last 1
if (-not $built -or $built.LastWriteTime -lt $newest.LastWriteTime) {
    if (-not (Get-Command npm.cmd -ErrorAction SilentlyContinue)) { Write-Host 'Install Node.js to build the screens.' -ForegroundColor Red; exit 1 }
    Write-Host 'Building the screens...'
    if (-not (Test-Path 'web/node_modules')) { npm.cmd ci --prefix web }
    npm.cmd run build --prefix web
    if ($LASTEXITCODE -ne 0) { Write-Host 'The screens did not build.' -ForegroundColor Red; exit 1 }
}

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
