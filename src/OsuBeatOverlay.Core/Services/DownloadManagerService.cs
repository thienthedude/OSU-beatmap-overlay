using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text.RegularExpressions;
using OsuBeatOverlay.Core.Models;

namespace OsuBeatOverlay.Core.Services;

public sealed partial class DownloadManagerService : IDisposable
{
    private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) OsuBeatOverlay/1.0";

    [GeneratedRegex(@"[<>:""/\\|?*\x00-\x1F]")]
    private static partial Regex InvalidFileCharsRegex();

    private readonly SettingsService _settings;
    private readonly OsuImportService _importService;
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly string _cacheDirectory;

    private readonly ConcurrentDictionary<string, DownloadTaskItem> _tasks = new();
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _cancellations = new();
    private readonly object _orderLock = new();
    private readonly List<string> _taskOrder = [];
    private SemaphoreSlim _concurrencyGate;

    public event Action<IReadOnlyList<DownloadTaskItem>>? QueueChanged;

    public DownloadManagerService(
        SettingsService settings,
        OsuImportService importService,
        HttpClient? httpClient = null,
        string? customCacheDirectory = null)
    {
        _settings = settings;
        _importService = importService;

        if (httpClient is not null)
        {
            _http = httpClient;
            _ownsHttp = false;
        }
        else
        {
            var handler = new HttpClientHandler
            {
                AllowAutoRedirect = true,
                AutomaticDecompression = DecompressionMethods.None,
            };
            _http = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromMinutes(10),
            };
            _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", UserAgent);
            _ownsHttp = true;
        }

        _cacheDirectory = !string.IsNullOrWhiteSpace(customCacheDirectory)
            ? customCacheDirectory
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "OsuBeatOverlay",
                "Downloads");

        Directory.CreateDirectory(_cacheDirectory);
        _concurrencyGate = new SemaphoreSlim(Math.Clamp(_settings.Current.MaxConcurrentDownloads, 1, 5));
    }

    public IReadOnlyList<DownloadTaskItem> GetSnapshot()
    {
        lock (_orderLock)
        {
            return _taskOrder
                .Select(id => _tasks.TryGetValue(id, out var t) ? t.Clone() : null)
                .Where(t => t is not null)
                .Cast<DownloadTaskItem>()
                .ToList();
        }
    }

    public bool IsBeatmapsetActiveOrCompleted(long beatmapsetId)
    {
        if (beatmapsetId <= 0) return false;
        return _tasks.Values.Any(t =>
            t.BeatmapsetId == beatmapsetId &&
            t.Status is DownloadStatuses.Queued or DownloadStatuses.Downloading or DownloadStatuses.WaitingForGameplayEnd or DownloadStatuses.Importing or DownloadStatuses.Completed);
    }

    public DownloadTaskItem Enqueue(DownloadRequest request)
    {
        // Deduplicate if same beatmapset is already queued / downloading / waiting
        var existing = GetSnapshot().FirstOrDefault(t =>
            t.BeatmapsetId == request.BeatmapsetId &&
            t.Status is DownloadStatuses.Queued or DownloadStatuses.Downloading or DownloadStatuses.WaitingForGameplayEnd or DownloadStatuses.Importing);

        if (existing is not null)
            return existing;

        var currentSettings = _settings.Current;
        var task = new DownloadTaskItem
        {
            BeatmapsetId = request.BeatmapsetId,
            Title = string.IsNullOrWhiteSpace(request.Title) ? $"Beatmapset #{request.BeatmapsetId}" : request.Title,
            Artist = request.Artist,
            Creator = request.Creator,
            CoverUrl = string.IsNullOrWhiteSpace(request.CoverUrl)
                ? $"https://assets.ppy.sh/beatmaps/{request.BeatmapsetId}/covers/list.jpg"
                : request.CoverUrl,
            NoVideo = request.NoVideo ?? currentSettings.DefaultNoVideo,
            Status = DownloadStatuses.Queued,
            Progress = 0,
        };

        _tasks[task.Id] = task;
        lock (_orderLock)
        {
            _taskOrder.Insert(0, task.Id);
            // Keep history tidy (max 80 entries)
            while (_taskOrder.Count > 80)
            {
                var tailId = _taskOrder[^1];
                if (_tasks.TryGetValue(tailId, out var tail) &&
                    tail.Status is DownloadStatuses.Completed or DownloadStatuses.Failed or DownloadStatuses.Cancelled)
                {
                    _taskOrder.RemoveAt(_taskOrder.Count - 1);
                    _tasks.TryRemove(tailId, out _);
                }
                else
                {
                    break;
                }
            }
        }

        BroadcastQueue();
        _ = RunDownloadAsync(task.Id);
        return task.Clone();
    }

    public void Cancel(string taskId)
    {
        if (_cancellations.TryGetValue(taskId, out var cts))
        {
            cts.Cancel();
        }

        if (_tasks.TryGetValue(taskId, out var task) &&
            task.Status is DownloadStatuses.Queued or DownloadStatuses.Downloading)
        {
            task.Status = DownloadStatuses.Cancelled;
            task.SpeedBytesPerSec = 0;
            BroadcastQueue();
        }
    }

    public DownloadTaskItem? Retry(string taskId)
    {
        if (!_tasks.TryGetValue(taskId, out var existing))
            return null;

        existing.Status = DownloadStatuses.Queued;
        existing.Progress = 0;
        existing.BytesReceived = 0;
        existing.TotalBytes = null;
        existing.SpeedBytesPerSec = 0;
        existing.ErrorMessage = null;
        BroadcastQueue();
        _ = RunDownloadAsync(taskId);
        return existing.Clone();
    }

    public void ClearFinished()
    {
        lock (_orderLock)
        {
            for (var i = _taskOrder.Count - 1; i >= 0; i--)
            {
                var id = _taskOrder[i];
                if (_tasks.TryGetValue(id, out var t) &&
                    t.Status is DownloadStatuses.Completed or DownloadStatuses.Failed or DownloadStatuses.Cancelled)
                {
                    _taskOrder.RemoveAt(i);
                    _tasks.TryRemove(id, out _);
                }
            }
        }

        BroadcastQueue();
    }

    private async Task RunDownloadAsync(string taskId)
    {
        if (!_tasks.TryGetValue(taskId, out var task))
            return;

        using var cts = new CancellationTokenSource();
        _cancellations[taskId] = cts;
        var ct = cts.Token;

        try
        {
            await _concurrencyGate.WaitAsync(ct);
            try
            {
                if (task.Status == DownloadStatuses.Cancelled)
                    return;

                var settings = _settings.Current;
                var candidates = MirrorApiService.GetDownloadCandidates(
                    task.BeatmapsetId,
                    task.NoVideo,
                    settings.PreferredMirror);

                var safeName = BuildSafeOszFileName(task.BeatmapsetId, task.Artist, task.Title);
                var finalPath = Path.Combine(_cacheDirectory, safeName);
                var partPath = finalPath + ".part";

                var mirrorErrors = new List<string>();
                var downloaded = false;

                foreach (var candidate in candidates)
                {
                    ct.ThrowIfCancellationRequested();

                    task.Status = DownloadStatuses.Downloading;
                    task.ActiveMirror = candidate.DisplayName;
                    task.Progress = 0;
                    task.BytesReceived = 0;
                    task.TotalBytes = null;
                    task.SpeedBytesPerSec = 0;
                    task.ErrorMessage = null;
                    BroadcastQueue();

                    try
                    {
                        await DownloadFromCandidateAsync(task, candidate, partPath, ct);
                        if (File.Exists(finalPath))
                            File.Delete(finalPath);
                        File.Move(partPath, finalPath);
                        downloaded = true;
                        break;
                    }
                    catch (OperationCanceledException)
                    {
                        TryDeleteFile(partPath);
                        throw;
                    }
                    catch (Exception ex)
                    {
                        TryDeleteFile(partPath);
                        mirrorErrors.Add($"{candidate.DisplayName}: {ex.Message}");
                    }
                }

                if (!downloaded)
                {
                    task.Status = DownloadStatuses.Failed;
                    task.SpeedBytesPerSec = 0;
                    task.ErrorMessage = string.Join(" | ", mirrorErrors);
                    BroadcastQueue();
                    return;
                }

                task.Status = DownloadStatuses.Importing;
                task.Progress = 100;
                task.SpeedBytesPerSec = 0;
                task.SavedFilePath = finalPath;
                BroadcastQueue();

                var importResult = await _importService.ImportDownloadedOszAsync(
                    task.Id,
                    task.BeatmapsetId,
                    finalPath,
                    OnDeferredImportStatusChanged);

                task.Status = importResult.FinalStatus;
                task.SavedFilePath = importResult.FinalFilePath ?? finalPath;
                if (importResult.FinalStatus == DownloadStatuses.Failed)
                    task.ErrorMessage = importResult.Message;

                BroadcastQueue();
            }
            finally
            {
                _concurrencyGate.Release();
            }
        }
        catch (OperationCanceledException)
        {
            task.Status = DownloadStatuses.Cancelled;
            task.SpeedBytesPerSec = 0;
            BroadcastQueue();
        }
        catch (Exception ex)
        {
            task.Status = DownloadStatuses.Failed;
            task.SpeedBytesPerSec = 0;
            task.ErrorMessage = ex.Message;
            BroadcastQueue();
        }
        finally
        {
            _cancellations.TryRemove(taskId, out _);
        }
    }

    private void OnDeferredImportStatusChanged(string taskId, string status, string? message)
    {
        if (!_tasks.TryGetValue(taskId, out var task))
            return;

        task.Status = status;
        if (status == DownloadStatuses.Failed && !string.IsNullOrWhiteSpace(message))
            task.ErrorMessage = message;

        BroadcastQueue();
    }

    private async Task DownloadFromCandidateAsync(
        DownloadTaskItem task,
        MirrorDownloadCandidate candidate,
        string partPath,
        CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, candidate.Url);
        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);

        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"HTTP {(int)resp.StatusCode}");

        var totalBytes = resp.Content.Headers.ContentLength;
        task.TotalBytes = totalBytes;

        await using var netStream = await resp.Content.ReadAsStreamAsync(ct);
        await using var fileStream = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

        var buffer = new byte[81920];
        var headerChecked = false;
        var headerBuf = new byte[4];
        var headerRead = 0;
        long bytesReceived = 0;

        var sw = Stopwatch.StartNew();
        long lastBroadcastMs = 0;
        long lastBytesAtTick = 0;

        while (true)
        {
            var read = await netStream.ReadAsync(buffer, ct);
            if (read == 0)
                break;

            if (!headerChecked)
            {
                var toCopy = Math.Min(4 - headerRead, read);
                Array.Copy(buffer, 0, headerBuf, headerRead, toCopy);
                headerRead += toCopy;

                if (headerRead == 4)
                {
                    headerChecked = true;
                    // Every valid .osz file is a ZIP archive starting with PK\x03\x04
                    if (headerBuf[0] != 0x50 || headerBuf[1] != 0x4B || headerBuf[2] != 0x03 || headerBuf[3] != 0x04)
                    {
                        throw new InvalidDataException("Mirror returned non-OSZ/HTML response");
                    }
                }
            }

            await fileStream.WriteAsync(buffer.AsMemory(0, read), ct);
            bytesReceived += read;

            var elapsedMs = sw.ElapsedMilliseconds;
            if (elapsedMs - lastBroadcastMs >= 120)
            {
                var deltaSec = Math.Max(0.05, (elapsedMs - lastBroadcastMs) / 1000.0);
                var speed = (bytesReceived - lastBytesAtTick) / deltaSec;
                lastBroadcastMs = elapsedMs;
                lastBytesAtTick = bytesReceived;

                task.BytesReceived = bytesReceived;
                task.SpeedBytesPerSec = speed;
                task.Progress = totalBytes.HasValue && totalBytes.Value > 0
                    ? Math.Min(99.5, Math.Round(bytesReceived * 100.0 / totalBytes.Value, 1))
                    : 0;
                BroadcastQueue();
            }
        }

        if (!headerChecked || bytesReceived < 256)
            throw new InvalidDataException("Downloaded .osz file was incomplete or invalid");

        task.BytesReceived = bytesReceived;
        task.Progress = 100;
        await fileStream.FlushAsync(ct);
    }

    public static string BuildSafeOszFileName(long beatmapsetId, string artist, string title)
    {
        var raw = string.IsNullOrWhiteSpace(artist)
            ? $"{beatmapsetId} {title}"
            : $"{beatmapsetId} {artist} - {title}";

        var cleaned = InvalidFileCharsRegex().Replace(raw, "_").Trim();
        if (cleaned.Length > 120)
            cleaned = cleaned[..120].Trim();

        return $"{cleaned}.osz";
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Ignore cleanup errors
        }
    }

    private void BroadcastQueue()
    {
        QueueChanged?.Invoke(GetSnapshot());
    }

    public void Dispose()
    {
        foreach (var cts in _cancellations.Values)
            cts.Cancel();

        _concurrencyGate.Dispose();
        if (_ownsHttp)
            _http.Dispose();
    }
}
