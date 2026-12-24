param(
    [string]$Version = '1.5.0',
    [switch]$SkipBuild,
    [switch]$KeepOldReleases
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$root = Split-Path -Parent $PSScriptRoot
$stableProj = Join-Path $root 'src\OsuBeatOverlay.App\OsuBeatOverlay.App.csproj'
$lazerProj = Join-Path $root 'src\OsuBeatOverlay.Lazer.App\OsuBeatOverlay.Lazer.App.csproj'
$stageRoot = Join-Path $root 'publish\release-stage'

$stableSelfDir = Join-Path $stageRoot 'self-contained'
$stableLightDir = Join-Path $stageRoot 'lightweight'
$lazerSelfDir = Join-Path $stageRoot 'lazer-self-contained'
$lazerLightDir = Join-Path $stageRoot 'lazer-lightweight'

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

    Write-Host '==> Publishing osu! stable (Self-Contained win-x64)...' -ForegroundColor Cyan
    dotnet publish $stableProj -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false `
        -o $stableSelfDir

    Write-Host '==> Publishing osu! stable (Lightweight win-x64)...' -ForegroundColor Cyan
    dotnet publish $stableProj -c Release -r win-x64 --self-contained false `
        -p:PublishSingleFile=true -p:DebugType=none -p:DebugSymbols=false `
        -o $stableLightDir

    Write-Host '==> Publishing osu!lazer (Self-Contained win-x64)...' -ForegroundColor Cyan
    dotnet publish $lazerProj -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false `
        -o $lazerSelfDir

    Write-Host '==> Publishing osu!lazer (Lightweight win-x64)...' -ForegroundColor Cyan
    dotnet publish $lazerProj -c Release -r win-x64 --self-contained false `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=none -p:DebugSymbols=false `
        -o $lazerLightDir
}

# Clean unnecessary XML docs / PDB symbols from staging outputs
foreach ($dir in @($stableSelfDir, $stableLightDir, $lazerSelfDir, $lazerLightDir)) {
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

$stableQuickGuide = @"
OsuBeatOverlay v$Version (osu! stable) — Hướng dẫn nhanh / Quick Start
======================================================================

[Tiếng Việt]
1. Giải nén toàn bộ thư mục này ra bất kỳ đâu (khuyến nghị ngoài thư mục tạm).
2. Mở file OsuBeatOverlay.exe (ứng dụng sẽ chạy ngầm dưới System Tray).
3. Mở osu! (stable) ở chế độ Borderless hoặc Windowed (khuyên dùng, 100% Zero-Touch).
4. Bấm phím tắt Alt + D (hoặc nút nổi bên cạnh màn hình ở Song Select) để mở Overlay tải map, xem Profile, BXH Quốc gia và Cài đặt.
5. Hỗ trợ Exclusive Fullscreen:
   - Overlay tải map (Alt + D): Tự động thu nhỏ/trả lại Fullscreen khi mở và đóng.
   - Live PP HUD: Có thể chọn đẩy sang Màn hình phụ (Zero-Touch, không inject DLL) hoặc bật công tắc nâng cao "tosu In-Game Overlay" trong Cài đặt -> Live PP HUD (bấm Ctrl + Shift + Space trong game để thêm "OsuBeatOverlay Live PP HUD").
6. Khởi chạy thông minh theo osu! (Không cần chạy sẵn ở Startup):
   - Mở Cài đặt -> Hệ thống để chọn 1 trong 2 cách (chỉ cần thiết lập 1 lần duy nhất):
     + Cách 1: Tạo Shortcut "osu! (with OsuBeatOverlay)" ngoài Desktop (0% RAM nền, không cần Admin, tự thoát theo game).
     + Cách 2: Bật tự khởi chạy theo osu!.exe qua Windows Task Scheduler Event 4688 (Admin 1 lần duy nhất, bấm icon osu! gốc ở đâu cũng tự mở overlay và tự tắt khi đóng game).
7. Live PP HUD & Cập nhật tosu 1-click:
   - Mặc định tosu.exe chỉ tự khởi chạy khi phát hiện osu! đang mở (tự tắt sau 5s khi đóng game để tiết kiệm RAM).
   - Có thể bấm "Kiểm tra & Cập nhật tosu" ngay trong Cài đặt -> Live PP HUD để tự tải bản mới nhất từ GitHub tosuapp/tosu.

[English]
1. Extract this archive to any folder.
2. Run OsuBeatOverlay.exe (lives in System Tray).
3. Launch osu! (stable) in Borderless or Windowed mode.
4. Press Alt + D (or click the edge floating handle in Song Select) to browse/download beatmaps, view Profile/Country Ranking, or open Settings.
5. Anti-cheat safe: Zero DLL injection, zero OpenProcess / ReadProcessMemory in OsuBeatOverlay, and ENABLE_INGAME_OVERLAY=false enforced for bundled tosu.

GitHub: https://github.com/thienthedude/OSU-beatmap-overlay
"@

$lazerQuickGuide = @"
OsuBeatOverlay Lazer v$Version (osu!lazer) — Hướng dẫn nhanh / Quick Start
==========================================================================

[Tiếng Việt]
1. Giải nén toàn bộ thư mục này ra bất kỳ đâu (khuyến nghị ngoài thư mục tạm).
2. Mở file OsuBeatOverlay-Lazer.exe (ứng dụng chạy ngầm dưới System Tray, cấu hình riêng biệt không đụng bản stable).
3. Mở osu!lazer ở chế độ Borderless hoặc Windowed (khuyên dùng, 100% Zero-Touch).
4. Bấm phím tắt Alt + D (hoặc nút nổi bên mép màn hình) để mở Overlay tải map, xem Profile, BXH Quốc gia (mặc định tính điểm Lazer) và Cài đặt.
5. Cách hoạt động với osu!lazer:
   - Tự nhận thư mục dữ liệu %APPDATA%\osu (kể cả khi bạn đã chuyển ổ đĩa qua storage.ini).
   - Đọc thư viện beatmap & điểm local từ client.realm bằng bản sao snapshot Read-Only hoàn toàn tách biệt (không bao giờ khóa database của game).
   - Tải map mới sẽ tự nạp vào osu!lazer qua IPC tiêu chuẩn (osu!.exe "<file.osz>") và tự chờ bạn chơi xong bài nếu đang trong gameplay.
6. Khởi chạy thông minh theo osu!lazer (Không cần chạy sẵn ở Startup):
   - Mở Cài đặt -> Hệ thống (chỉ cần thiết lập 1 lần duy nhất): tạo Shortcut "osu!lazer (with OsuBeatOverlay)" ngoài Desktop hoặc bật Windows Task Scheduler Event 4688 để bấm icon osu!lazer gốc ở đâu cũng tự mở overlay và tự thoát khi đóng game.
7. Live PP HUD & Cập nhật tosu 1-click (Rất quan trọng cho osu!lazer):
   - Mặc định tosu.exe chỉ tự bật khi osu!lazer đang mở và tự tắt sau 5s khi đóng game.
   - Khi osu!lazer có bản update lớn làm thay đổi bộ nhớ, chỉ cần mở Cài đặt -> Live PP HUD -> bấm "Kiểm tra & Cập nhật tosu" để tự tải bản tosu.exe mới nhất từ GitHub tosuapp/tosu.
8. 100% Anti-Cheat Safe:
   - Không inject DLL, không OpenProcess / ReadProcessMemory, không cài custom ruleset/plugin vào osu!lazer, và ép ENABLE_INGAME_OVERLAY=false mặc định cho tosu.

[English]
1. Extract this archive to any folder.
2. Run OsuBeatOverlay-Lazer.exe (lives in System Tray; uses isolated config under %APPDATA%\OsuBeatOverlay-Lazer).
3. Launch osu!lazer in Borderless or Windowed mode.
4. Press Alt + D to browse/download beatmaps (imported via standard osu!lazer IPC), inspect Country Rankings (Lazer scoring by default), or open Settings.
5. Reads client.realm safely via lock-free read-only DynamicRealm snapshots. Use Settings -> Live PP HUD -> Check & Update tosu whenever osu!lazer updates break memory offsets.
6. Anti-cheat safe: Zero DLL injection, zero OpenProcess / ReadProcessMemory, zero custom rulesets/plugins.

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
You may replace tools\tosu\tosu.exe with any version of tosu at any time (or update via Settings -> Live PP HUD).
"@

function New-ReleaseZip {
    param(
        [string]$SourceDir,
        [string]$ZipName,
        [bool]$IncludeTosu,
        [string]$GuideContent
    )

    $tmpPack = Join-Path $stageRoot ("pack_" + [System.IO.Path]::GetFileNameWithoutExtension($ZipName))
    if (Test-Path $tmpPack) { Remove-Item -Recurse -Force $tmpPack }
    New-Item -ItemType Directory -Force -Path $tmpPack | Out-Null

    Copy-Item -Path (Join-Path $SourceDir '*') -Destination $tmpPack -Recurse -Force
    [System.IO.File]::WriteAllText((Join-Path $tmpPack 'README-HUONG-DAN.txt'), $GuideContent, [System.Text.UTF8Encoding]::new($true))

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

# --- osu! stable Edition ---
if (Test-Path $stableSelfDir) {
    if (Test-Path $tosuExe) {
        $zips += New-ReleaseZip -SourceDir $stableSelfDir -ZipName "OsuBeatOverlay-v$Version-win-x64-Portable-AllInOne.zip" -IncludeTosu $true -GuideContent $stableQuickGuide
    }
    $zips += New-ReleaseZip -SourceDir $stableSelfDir -ZipName "OsuBeatOverlay-v$Version-win-x64-Portable-NoTosu.zip" -IncludeTosu $false -GuideContent $stableQuickGuide
}
if (Test-Path $stableLightDir) {
    $zips += New-ReleaseZip -SourceDir $stableLightDir -ZipName "OsuBeatOverlay-v$Version-win-x64-Lightweight.zip" -IncludeTosu $false -GuideContent $stableQuickGuide
}

# --- osu!lazer Edition ---
if (Test-Path $lazerSelfDir) {
    if (Test-Path $tosuExe) {
        $zips += New-ReleaseZip -SourceDir $lazerSelfDir -ZipName "OsuBeatOverlay-Lazer-v$Version-win-x64-Portable-AllInOne.zip" -IncludeTosu $true -GuideContent $lazerQuickGuide
    }
    $zips += New-ReleaseZip -SourceDir $lazerSelfDir -ZipName "OsuBeatOverlay-Lazer-v$Version-win-x64-Portable-NoTosu.zip" -IncludeTosu $false -GuideContent $lazerQuickGuide
}
if (Test-Path $lazerLightDir) {
    $zips += New-ReleaseZip -SourceDir $lazerLightDir -ZipName "OsuBeatOverlay-Lazer-v$Version-win-x64-Lightweight.zip" -IncludeTosu $false -GuideContent $lazerQuickGuide
}

$checksumLines = foreach ($z in $zips) {
    $h = (Get-FileHash -Path $z -Algorithm SHA256).Hash.ToLowerInvariant()
    "$h  $(Split-Path -Leaf $z)"
}
$checksumPath = Join-Path $outDir 'SHA256SUMS.txt'
[System.IO.File]::WriteAllLines($checksumPath, $checksumLines)

Write-Host "==> Community release packages ready in: $outDir" -ForegroundColor Green
Get-ChildItem $outDir | Select-Object Name, @{N='SizeMB';E={[math]::Round($_.Length / 1MB, 2)}} | Format-Table -AutoSize
