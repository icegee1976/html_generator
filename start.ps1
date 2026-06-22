param(
    [int]$Port = 5166,
    [switch]$NoBrowser,
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$appRoot = Join-Path $root 'HtmlGnrtrApp'
$project = Join-Path $appRoot 'HtmlGnrtrApp.csproj'
$dll = Join-Path $appRoot 'bin\Release\net9.0-windows10.0.19041.0\HtmlGnrtrApp.dll'
$dotnet = 'C:\Program Files\dotnet\dotnet.exe'

if (-not (Test-Path $project)) {
    throw "找不到專案檔：$project"
}

$env:DOTNET_CLI_HOME = Join-Path $root '.dotnet-home'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:NUGET_PACKAGES = Join-Path $root '.nuget\packages'
$env:APPDATA = Join-Path $root '.appdata'
$env:LOCALAPPDATA = Join-Path $root '.localappdata'
$env:HOME = Join-Path $root '.home'

New-Item -ItemType Directory -Force $env:DOTNET_CLI_HOME, $env:NUGET_PACKAGES, $env:APPDATA, $env:LOCALAPPDATA, $env:HOME | Out-Null

if (-not $SkipBuild) {
    Write-Host 'Building HTML GNRTR...' -ForegroundColor Cyan
    & $dotnet build $project -c Release
    if ($LASTEXITCODE -ne 0) {
        throw 'Build failed.'
    }
}
elseif (-not (Test-Path $dll)) {
    throw "找不到編譯好的執行檔：$dll"
}

$url = "http://localhost:$Port"
Write-Host "Starting HTML GNRTR on $url" -ForegroundColor Green

if (-not $NoBrowser) {
    Start-Process $url
}

Push-Location $appRoot
try {
    & $dotnet $dll --urls $url --contentRoot $appRoot
}
finally {
    Pop-Location
}
