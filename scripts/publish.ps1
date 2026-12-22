param(
    [switch]$SelfContained,
    [switch]$Lazer
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$frontendDir = Join-Path $root 'src\frontend'

if ($Lazer) {
    $appProj = Join-Path $root 'src\OsuBeatOverlay.Lazer.App\OsuBeatOverlay.Lazer.App.csproj'
    $editionLabel = 'OsuBeatOverlay-Lazer'
    $outDir = if ($SelfContained) { Join-Path $root 'publish\lazer-self-contained' } else { Join-Path $root 'publish\lazer-lightweight' }
} else {
    $appProj = Join-Path $root 'src\OsuBeatOverlay.App\OsuBeatOverlay.App.csproj'
    $editionLabel = 'OsuBeatOverlay (Stable)'
    $outDir = if ($SelfContained) { Join-Path $root 'publish\self-contained' } else { Join-Path $root 'publish\lightweight' }
}

Write-Host '==> Building React frontend into App/wwwroot...' -ForegroundColor Cyan
Push-Location $frontendDir
try {
    if (-not (Test-Path 'node_modules')) {
        npm install
    }
    npm run build
} finally {
    Pop-Location
}

$modeLabel = if ($SelfContained) { 'Self-Contained Single-File' } else { 'Lightweight Framework-Dependent' }
Write-Host "==> Publishing $editionLabel ($modeLabel)..." -ForegroundColor Cyan
if (Test-Path $outDir) {
    Remove-Item -Recurse -Force $outDir
}

if ($SelfContained) {
    dotnet publish $appProj `
        -c Release `
        -r win-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -o $outDir
} else {
    $extraArgs = @()
    if ($Lazer) {
        $extraArgs += '-p:IncludeNativeLibrariesForSelfExtract=true'
    }
    dotnet publish $appProj `
        -c Release `
        -r win-x64 `
        --self-contained false `
        -p:PublishSingleFile=true `
        @extraArgs `
        -o $outDir
}

# Copy local tosu companion if present in workspace tools/tosu
$localTosuDir = Join-Path $root 'tools\tosu'
if (Test-Path (Join-Path $localTosuDir 'tosu.exe')) {
    $destTosuDir = Join-Path $outDir 'tools\tosu'
    New-Item -ItemType Directory -Force -Path $destTosuDir | Out-Null
    Copy-Item -Path (Join-Path $localTosuDir 'tosu.exe') -Destination (Join-Path $destTosuDir 'tosu.exe') -Force
    Write-Host "==> Bundled local tosu.exe into: $destTosuDir" -ForegroundColor Cyan
}

Write-Host "==> Published cleanly to: $outDir" -ForegroundColor Green
