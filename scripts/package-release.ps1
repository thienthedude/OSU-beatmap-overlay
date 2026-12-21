param(
    [string]$Version = '1.0.0',
    [switch]$SkipBuild,
    [switch]$KeepOldReleases
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$root = Split-Path -Parent $PSScriptRoot
$appProj = Join-Path $root 'src\OsuBeatOverlay.App\OsuBeatOverlay.App.csproj'
$stageRoot = Join-Path $root 'publish\release-stage'
$selfDir = Join-Path $stageRoot 'self-contained'
$lightDir = Join-Path $stageRoot 'lightweight'
$outDir = Join-Path $root "publish\releases\v$Version"
$tosuExe = Join-Path $root 'tools\tosu\tosu.exe'

if (-not $SkipBuild) {
    $frontendDir = Join-Path $root 'src\frontend'
    Write-Host '==> Building React frontend...' -ForegroundColor Cyan
    Push-Location $frontendDir
    try {
        if (-not (Test-Path 'node_modules')) { npm install }
        npm run build
    } finally {
        Pop-Location
    }

    if (Test-Path $stageRoot) { Remove-Item -Recurse -Force $stageRoot }

    Write-Host '==> Publishing Self-Contained win-x64...' -ForegroundColor Cyan
    dotnet publish $appProj -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false `
        -o $selfDir

    Write-Host '==> Publishing Lightweight win-x64...' -ForegroundColor Cyan
    dotnet publish $appProj -c Release -r win-x64 --self-contained false `
        -p:PublishSingleFile=true -p:DebugType=none -p:DebugSymbols=false `
        -o $lightDir
}

# Clean unnecessary XML docs / PDB symbols from staging outputs
foreach ($dir in @($selfDir, $lightDir)) {
    if (Test-Path $dir) {
        Get-ChildItem -Path (Join-Path $dir '*') -Include '*.xml','*.pdb' -File -ErrorAction SilentlyContinue | Remove-Item -Force
    }
}

$releasesRoot = Join-Path $root 'publish\releases'
if (-not $KeepOldReleases -and (Test-Path $releasesRoot)) {
    Get-ChildItem -Path $releasesRoot -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -ne "v$Version" } |
        Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
}

if (Test-Path $outDir) { Remove-Item -Recurse -Force $outDir }
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$quickGuide = @"
OsuBeatOverlay v$Version — Hướng dẫn nhanh / Quick Start
========================================================

[Tiếng Việt]
1. Giải nén toàn bộ thư mục này ra bất kỳ đâu (khuyến nghị ngoài thư mục tạm).
2. Mở file OsuBeatOverlay.exe (ứng dụng sẽ chạy ngầm dưới System Tray).
3. Mở osu! (stable) ở chế độ Borderless hoặc Windowed (khuyên dùng, 100% Zero-Touch).
4. Bấm phím tắt Alt + D (hoặc nút nổi bên cạnh màn hình ở Song Select) để mở Overlay tải map, xem Profile và Cài đặt.
5. Hỗ trợ Exclusive Fullscreen:
   - Overlay tải map (Alt + D): Tự động thu nhỏ/trả lại Fullscreen khi mở và đóng.
   - Live PP HUD: Có thể chọn đẩy sang Màn hình phụ (Zero-Touch, không inject DLL) hoặc bật công tắc nâng cao "tosu In-Game Overlay" trong Cài đặt -> Live PP HUD (bấm Ctrl + Shift + Space trong game để thêm "OsuBeatOverlay Live PP HUD").
6. Live PP HUD & tosu:
   - Nếu dùng bản All-in-One: tosu.exe đã được đóng gói sẵn trong tools\tosu\tosu.exe và tự chạy ẩn cùng app (tự tắt khi đóng app).
   - Nếu dùng bản không kèm tosu: tải tosu.exe từ https://github.com/tosuapp/tosu/releases và đặt vào tools\tosu\tosu.exe hoặc chọn trong Cài đặt -> Live PP HUD.

[English]
1. Extract this archive to any folder.
2. Run OsuBeatOverlay.exe (lives in System Tray).
3. Launch osu! (stable) in Borderless or Windowed mode.
4. Press Alt + D (or click the edge floating handle in Song Select) to browse/download beatmaps, view Profile/Recent plays, or open Settings.
5. Anti-cheat safe: Zero DLL injection, zero OpenProcess / ReadProcessMemory in OsuBeatOverlay, and ENABLE_INGAME_OVERLAY=false enforced for bundled tosu.

GitHub: https://github.com/thienthedude/OSU-beatmap-overlay
"@

$tosuNotice = @"
Third-Party Notice: tosu
========================
This package bundles an unmodified executable of `tosu` (v4.27.0), an external memory reader
and PP provider for osu!, licensed under the GNU Lesser General Public License v3.0 (LGPL-3.0).

Source code & license: https://github.com/tosuapp/tosu
Releases:              https://github.com/tosuapp/tosu/releases

OsuBeatOverlay communicates with tosu solely over localhost WebSocket (127.0.0.1:24050)
and enforces ENABLE_INGAME_OVERLAY=false so no DLL is injected into osu!.exe.
You may replace tools\tosu\tosu.exe with any version of tosu at any time.
"@

function New-ReleaseZip {
    param(
        [string]$SourceDir,
        [string]$ZipName,
        [bool]$IncludeTosu
    )

    $tmpPack = Join-Path $stageRoot ("pack_" + [System.IO.Path]::GetFileNameWithoutExtension($ZipName))
    if (Test-Path $tmpPack) { Remove-Item -Recurse -Force $tmpPack }
    New-Item -ItemType Directory -Force -Path $tmpPack | Out-Null

    Copy-Item -Path (Join-Path $SourceDir '*') -Destination $tmpPack -Recurse -Force
    [System.IO.File]::WriteAllText((Join-Path $tmpPack 'README-HUONG-DAN.txt'), $quickGuide, [System.Text.UTF8Encoding]::new($true))

    if ($IncludeTosu -and (Test-Path $tosuExe)) {
        $destTosu = Join-Path $tmpPack 'tools\tosu'
        New-Item -ItemType Directory -Force -Path $destTosu | Out-Null
        Copy-Item -Path $tosuExe -Destination (Join-Path $destTosu 'tosu.exe') -Force
        [System.IO.File]::WriteAllText((Join-Path $destTosu 'NOTICE-LGPL3.txt'), $tosuNotice, [System.Text.UTF8Encoding]::new($false))
    }

    $zipPath = Join-Path $outDir $ZipName
    if (Test-Path $zipPath) { Remove-Item -Force $zipPath }
    [System.IO.Compression.ZipFile]::CreateFromDirectory($tmpPack, $zipPath, [System.IO.Compression.CompressionLevel]::Optimal, $false)
    Remove-Item -Recurse -Force $tmpPack
    return $zipPath
}

$zips = @()
if (Test-Path $tosuExe) {
    $zips += New-ReleaseZip -SourceDir $selfDir -ZipName "OsuBeatOverlay-v$Version-win-x64-Portable-AllInOne.zip" -IncludeTosu $true
}
$zips += New-ReleaseZip -SourceDir $selfDir -ZipName "OsuBeatOverlay-v$Version-win-x64-Portable-NoTosu.zip" -IncludeTosu $false
$zips += New-ReleaseZip -SourceDir $lightDir -ZipName "OsuBeatOverlay-v$Version-win-x64-Lightweight.zip" -IncludeTosu $false

$checksumLines = foreach ($z in $zips) {
    $h = (Get-FileHash -Path $z -Algorithm SHA256).Hash.ToLowerInvariant()
    "$h  $(Split-Path -Leaf $z)"
}
$checksumPath = Join-Path $outDir 'SHA256SUMS.txt'
[System.IO.File]::WriteAllLines($checksumPath, $checksumLines)

Write-Host "==> Community release packages ready in: $outDir" -ForegroundColor Green
Get-ChildItem $outDir | Select-Object Name, @{N='SizeMB';E={[math]::Round($_.Length / 1MB, 2)}} | Format-Table -AutoSize
