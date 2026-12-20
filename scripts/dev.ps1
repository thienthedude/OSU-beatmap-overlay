$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$frontendDir = Join-Path $root 'src\frontend'
$appProj = Join-Path $root 'src\OsuBeatOverlay.App\OsuBeatOverlay.App.csproj'

Write-Host '==> Starting Vite dev server on http://localhost:5179 ...' -ForegroundColor Cyan
$viteProc = Start-Process -FilePath 'cmd.exe' -ArgumentList '/c', 'npm run dev' -WorkingDirectory $frontendDir -PassThru

try {
    Start-Sleep -Seconds 2
    Write-Host '==> Launching OsuBeatOverlay in dev mode (OSU_OVERLAY_DEV_URL=http://localhost:5179)...' -ForegroundColor Cyan
    $env:OSU_OVERLAY_DEV_URL = 'http://localhost:5179'
    dotnet run --project $appProj
} finally {
    if ($viteProc -and -not $viteProc.HasExited) {
        Stop-Process -Id $viteProc.Id -Force -ErrorAction SilentlyContinue
    }
}
