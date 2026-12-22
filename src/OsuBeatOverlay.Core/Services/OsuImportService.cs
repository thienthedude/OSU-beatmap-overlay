using System.Collections.Concurrent;
using System.Diagnostics;
using OsuBeatOverlay.Core.Models;
using OsuBeatOverlay.Core.Native;

namespace OsuBeatOverlay.Core.Services;

public interface IOsuImportLauncher
{
    void LaunchOszWithOsu(string osuExePath, string oszFilePath);
}

public sealed class ProcessOsuImportLauncher : IOsuImportLauncher
{
    public void LaunchOszWithOsu(string osuExePath, string oszFilePath)
    {
        if (File.Exists(osuExePath))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = osuExePath,
                Arguments = $"\"{oszFilePath}\"",
                UseShellExecute = false,
            });
        }
        else
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = oszFilePath,
                UseShellExecute = true,
            });
        }
    }
}

public sealed record ImportResult(string FinalStatus, string? FinalFilePath, string? Message);

public sealed class OsuImportService
{
    private sealed record PendingImport(
        string TaskId,
        long BeatmapsetId,
        string OszFilePath,
        Action<string, string, string?> StatusCallback);

    private readonly SettingsService _settings;
    private readonly ILocalLibraryService _library;
    private readonly IOsuImportLauncher _launcher;
    private readonly string _lazerImportsDir;
    private readonly ConcurrentQueue<PendingImport> _pendingImports = new();
    private readonly SemaphoreSlim _flushLock = new(1, 1);

    private OsuWindowState _lastOsuState = OsuWindowState.NotRunning;
    private volatile bool _isPlayingViaTelemetry;

    public event Action<int>? PendingCountChanged;

    public int PendingImportCount => _pendingImports.Count;

    public OsuImportService(
        SettingsService settings,
        ILocalLibraryService library,
        IOsuImportLauncher? launcher = null,
        string? appDataFolderName = null)
    {
        _settings = settings;
        _library = library;
        _launcher = launcher ?? new ProcessOsuImportLauncher();
        var folder = string.IsNullOrWhiteSpace(appDataFolderName)
            ? (library.IsLazerEdition ? "OsuBeatOverlay-Lazer" : "OsuBeatOverlay")
            : appDataFolderName;
        _lazerImportsDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            folder,
            "imports");
    }

    public void UpdateTelemetryGameplayState(bool isPlayingMap)
    {
        var wasPlaying = _isPlayingViaTelemetry;
        _isPlayingViaTelemetry = isPlayingMap;
        if (wasPlaying && !isPlayingMap && _lastOsuState.IsRunning && !_pendingImports.IsEmpty)
        {
            _ = FlushPendingImportsAsync();
        }
    }

    private bool IsCurrentlyPlaying => _lastOsuState.IsPlayingMap || _isPlayingViaTelemetry;

    public void UpdateOsuWindowState(OsuWindowState state)
    {
        var wasPlaying = IsCurrentlyPlaying;
        _lastOsuState = state;

        if (!string.IsNullOrWhiteSpace(state.OsuExecutablePath))
        {
            _library.UpdateFromOsuExecutable(state.OsuExecutablePath);
        }

        // Flush deferred imports once gameplay ends (or osu! becomes ready)
        if (state.IsRunning && !IsCurrentlyPlaying && !_pendingImports.IsEmpty && (wasPlaying || !_pendingImports.IsEmpty))
        {
            _ = FlushPendingImportsAsync();
        }
    }

    public async Task<ImportResult> ImportDownloadedOszAsync(
        string taskId,
        long beatmapsetId,
        string oszFilePath,
        Action<string, string, string?> statusCallback)
    {
        var currentSettings = _settings.Current;
        var state = _lastOsuState;

        if (_library.IsLazerEdition)
        {
            // osu!lazer has no Songs/ folder — always stage cleanly and import via osu!.exe IPC
            var stagedPath = StageOszForLazerImport(oszFilePath);
            if (state.IsRunning && IsCurrentlyPlaying)
            {
                _pendingImports.Enqueue(new PendingImport(taskId, beatmapsetId, stagedPath, statusCallback));
                PendingCountChanged?.Invoke(_pendingImports.Count);
                return new ImportResult(
                    DownloadStatuses.WaitingForGameplayEnd,
                    stagedPath,
                    "Queued until current Lazer play finishes");
            }

            return await ExecuteLazerImportAsync(beatmapsetId, stagedPath, state.IsRunning);
        }

        if (currentSettings.ImportMode == "SilentSongs" || !state.IsRunning)
        {
            var destPath = CopyIntoSongsFolder(oszFilePath);
            _library.MarkOwned(beatmapsetId);
            return new ImportResult(
                DownloadStatuses.Completed,
                destPath,
                state.IsRunning ? "Saved into Songs/ folder" : "Saved into Songs/ (osu! not running)");
        }

        // InstantSmart mode while osu! is running:
        // If user is actively playing a map, wait until gameplay finishes to avoid stealing focus!
        if (IsCurrentlyPlaying)
        {
            _pendingImports.Enqueue(new PendingImport(taskId, beatmapsetId, oszFilePath, statusCallback));
            PendingCountChanged?.Invoke(_pendingImports.Count);
            return new ImportResult(
                DownloadStatuses.WaitingForGameplayEnd,
                oszFilePath,
                "Queued until current map finishes");
        }

        return await ExecuteInstantImportAsync(beatmapsetId, oszFilePath);
    }

    public async Task FlushPendingImportsAsync()
    {
        if (!await _flushLock.WaitAsync(0))
            return;

        try
        {
            while (_lastOsuState.IsRunning && !IsCurrentlyPlaying && _pendingImports.TryDequeue(out var pending))
            {
                PendingCountChanged?.Invoke(_pendingImports.Count);
                pending.StatusCallback(pending.TaskId, DownloadStatuses.Importing, null);

                try
                {
                    var result = _library.IsLazerEdition
                        ? await ExecuteLazerImportAsync(pending.BeatmapsetId, pending.OszFilePath, osuRunning: true)
                        : await ExecuteInstantImportAsync(pending.BeatmapsetId, pending.OszFilePath);
                    pending.StatusCallback(pending.TaskId, result.FinalStatus, result.Message);
                }
                catch (Exception ex)
                {
                    pending.StatusCallback(pending.TaskId, DownloadStatuses.Failed, ex.Message);
                }

                // Small spacing so osu! IPC handles multiple queued .osz cleanly
                await Task.Delay(350);
            }
        }
        finally
        {
            PendingCountChanged?.Invoke(_pendingImports.Count);
            _flushLock.Release();
        }
    }

    private Task<ImportResult> ExecuteLazerImportAsync(long beatmapsetId, string stagedOszPath, bool osuRunning)
    {
        var lazerExe = _lastOsuState.OsuExecutablePath ?? _library.GetOsuExecutablePath();
        if (!string.IsNullOrWhiteSpace(lazerExe) && File.Exists(lazerExe))
        {
            _launcher.LaunchOszWithOsu(lazerExe, stagedOszPath);
            _library.MarkOwned(beatmapsetId);
            return Task.FromResult(new ImportResult(
                DownloadStatuses.Completed,
                stagedOszPath,
                osuRunning ? "Imported into osu!lazer via IPC" : "Launched osu!lazer to import .osz"));
        }

        // If lazer executable wasn't located yet, keep the staged .osz ready for manual drag-drop/open
        _library.MarkOwned(beatmapsetId);
        return Task.FromResult(new ImportResult(
            DownloadStatuses.Completed,
            stagedOszPath,
            "Saved .osz to imports/ (select osu!.exe Lazer in Settings for 1-click auto-import)"));
    }

    private string StageOszForLazerImport(string sourceOszPath)
    {
        try
        {
            Directory.CreateDirectory(_lazerImportsDir);
            var fileName = Path.GetFileName(sourceOszPath);
            var destPath = Path.Combine(_lazerImportsDir, fileName);
            if (!string.Equals(Path.GetFullPath(sourceOszPath), Path.GetFullPath(destPath), StringComparison.OrdinalIgnoreCase))
            {
                File.Move(sourceOszPath, destPath, overwrite: true);
            }
            return destPath;
        }
        catch
        {
            return sourceOszPath;
        }
    }

    private Task<ImportResult> ExecuteInstantImportAsync(long beatmapsetId, string oszFilePath)
    {
        var osuExe = _lastOsuState.OsuExecutablePath ?? _library.GetOsuExecutablePath();
        if (string.IsNullOrWhiteSpace(osuExe) || !File.Exists(osuExe))
        {
            // Fallback to Songs/ folder if osu!.exe path couldn't be resolved
            var dest = CopyIntoSongsFolder(oszFilePath);
            _library.MarkOwned(beatmapsetId);
            return Task.FromResult(new ImportResult(DownloadStatuses.Completed, dest, "Copied into Songs/ folder"));
        }

        _launcher.LaunchOszWithOsu(osuExe, oszFilePath);
        _library.MarkOwned(beatmapsetId);
        return Task.FromResult(new ImportResult(DownloadStatuses.Completed, oszFilePath, "Sent to osu!"));
    }

    private string CopyIntoSongsFolder(string sourceOszPath)
    {
        var songsDir = _library.ResolvedSongsDirectory;
        if (string.IsNullOrWhiteSpace(songsDir))
        {
            // Keep in downloads cache if osu! directory hasn't been configured yet
            return sourceOszPath;
        }

        Directory.CreateDirectory(songsDir);
        var fileName = Path.GetFileName(sourceOszPath);
        var destPath = Path.Combine(songsDir, fileName);

        if (File.Exists(destPath))
        {
            var baseName = Path.GetFileNameWithoutExtension(fileName);
            var ext = Path.GetExtension(fileName);
            destPath = Path.Combine(songsDir, $"{baseName}_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}{ext}");
        }

        File.Move(sourceOszPath, destPath, overwrite: true);
        return destPath;
    }
}
