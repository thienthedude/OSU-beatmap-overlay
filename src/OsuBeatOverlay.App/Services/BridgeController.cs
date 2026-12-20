using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows.Forms;
using OsuBeatOverlay.Core.Models;
using OsuBeatOverlay.Core.Native;
using OsuBeatOverlay.Core.Services;

namespace OsuBeatOverlay.App.Services;

public sealed class BridgeController
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly SettingsService _settings;
    private readonly MirrorApiService _mirrorApi;
    private readonly LocalLibraryService _library;
    private readonly DownloadManagerService _downloads;
    private readonly OsuImportService _importService;
    private readonly OsuProfileService _profileService;
    private readonly LocalRecentPlaysService _recentPlays;
    private readonly LiveTelemetryService _telemetry;
    private readonly TosuProcessManager _tosuManager;

    private readonly Func<OsuWindowState> _getOsuState;
    private readonly Func<bool> _getStandaloneMode;
    private readonly Func<string> _getHotkeyError;
    private readonly Action _closeOverlayAction;
    private readonly Action _dragWindowAction;
    private readonly Action<bool> _setDialogOpenAction;
    private readonly Action<AppSettings> _applyHostSettingsAction;
    private readonly Action<string> _postJsonToWebView;

    private CancellationTokenSource? _activeSearchCts;
    private CancellationTokenSource? _activeProfileCts;

    public BridgeController(
        SettingsService settings,
        MirrorApiService mirrorApi,
        LocalLibraryService library,
        DownloadManagerService downloads,
        OsuImportService importService,
        OsuProfileService profileService,
        LocalRecentPlaysService recentPlays,
        LiveTelemetryService telemetry,
        TosuProcessManager tosuManager,
        Func<OsuWindowState> getOsuState,
        Func<bool> getStandaloneMode,
        Func<string> getHotkeyError,
        Action closeOverlayAction,
        Action dragWindowAction,
        Action<bool> setDialogOpenAction,
        Action<AppSettings> applyHostSettingsAction,
        Action<string> postJsonToWebView)
    {
        _settings = settings;
        _mirrorApi = mirrorApi;
        _library = library;
        _downloads = downloads;
        _importService = importService;
        _profileService = profileService;
        _recentPlays = recentPlays;
        _telemetry = telemetry;
        _tosuManager = tosuManager;
        _getOsuState = getOsuState;
        _getStandaloneMode = getStandaloneMode;
        _getHotkeyError = getHotkeyError;
        _closeOverlayAction = closeOverlayAction;
        _dragWindowAction = dragWindowAction;
        _setDialogOpenAction = setDialogOpenAction;
        _applyHostSettingsAction = applyHostSettingsAction;
        _postJsonToWebView = postJsonToWebView;
    }

    public async Task HandleWebMessageAsync(string rawJson)
    {
        RpcRequest? req;
        try
        {
            req = JsonSerializer.Deserialize<RpcRequest>(rawJson, JsonOptions);
        }
        catch
        {
            return;
        }

        if (req is null || string.IsNullOrWhiteSpace(req.Method))
            return;

        try
        {
            object? result = req.Method switch
            {
                "app.getInitState" => BuildInitState(),
                "beatmaps.search" => await HandleSearchAsync(req.Params),
                "beatmaps.lookup" => await HandleLookupAsync(req.Params),
                "profile.get" => await HandleGetProfileAsync(req.Params),
                "profile.getLocalRecent" => await HandleGetLocalRecentAsync(),
                "downloads.enqueue" => HandleEnqueueDownload(req.Params),
                "downloads.cancel" => HandleCancelDownload(req.Params),
                "downloads.retry" => HandleRetryDownload(req.Params),
                "downloads.clearFinished" => HandleClearFinished(),
                "settings.update" => HandleUpdateSettings(req.Params),
                "library.rescan" => HandleRescanLibrary(),
                "library.browseOsuFolder" => HandleBrowseOsuFolder(),
                "library.openSongsFolder" => HandleOpenSongsFolder(),
                "tosu.browseExecutable" => HandleBrowseTosuExecutable(),
                "tosu.restart" => HandleRestartTosu(),
                "overlay.close" => HandleCloseOverlay(),
                "overlay.dragWindow" => HandleDragWindow(),
                "overlay.openExternalUrl" => HandleOpenExternalUrl(req.Params),
                _ => throw new InvalidOperationException($"Unknown RPC method: {req.Method}"),
            };

            SendResponse(req.Id, ok: true, result: result, error: null);
        }
        catch (OperationCanceledException)
        {
            SendResponse(req.Id, ok: false, result: null, error: "cancelled");
        }
        catch (Exception ex)
        {
            SendResponse(req.Id, ok: false, result: null, error: ex.Message);
        }
    }

    public void BroadcastEvent(string eventName, object? payload)
    {
        var msg = new HostEventMessage
        {
            Event = eventName,
            Payload = payload,
        };
        _postJsonToWebView(JsonSerializer.Serialize(msg, JsonOptions));
    }

    public HostStatusPayload BuildStatusPayload()
    {
        var osu = _getOsuState();
        return new HostStatusPayload
        {
            OsuRunning = osu.IsRunning,
            OsuPlayingMap = osu.IsPlayingMap,
            CurrentPlayingTitle = osu.CurrentPlayingTitle,
            StandaloneMode = _getStandaloneMode(),
            ResolvedOsuDirectory = _library.ResolvedOsuDirectory,
            OwnedBeatmapsetCount = _library.OwnedCount,
            PendingImportCount = _importService.PendingImportCount,
            HotkeyError = _getHotkeyError(),
            TelemetryConnected = _telemetry.IsConnected,
            TelemetrySource = _telemetry.ActiveSource,
            TosuManagedByApp = _tosuManager.IsManagedRunning,
            TosuRunning = _tosuManager.IsAnyTosuRunning(),
            ResolvedTosuPath = _tosuManager.ResolvedTosuPath,
            TosuError = _tosuManager.LastError,
            OsuExclusiveFullscreen = _telemetry.IsConnected
                ? _telemetry.Latest.OsuFullscreen
                : _library.DetectOsuFullscreenFromCfg(),
            MonitorCount = Screen.AllScreens.Length,
            TosuIngameOverlayActive = _tosuManager.IsIngameOverlayActive,
            TosuIngameOverlayUrl = _tosuManager.GetIngameHudUrl(_settings.Current.TelemetryEndpoint),
        };
    }

    private object BuildInitState() => new
    {
        settings = _settings.Current,
        status = BuildStatusPayload(),
        downloads = _downloads.GetSnapshot(),
        ownedIds = _library.GetOwnedIds(),
        detectedUsername = _library.DetectOsuUsername(),
        sessionPlays = _recentPlays.GetSessionPlays(),
    };

    private async Task<ProfileBundle> HandleGetProfileAsync(JsonElement? payload)
    {
        _activeProfileCts?.Cancel();
        _activeProfileCts?.Dispose();
        _activeProfileCts = new CancellationTokenSource();
        var ct = _activeProfileCts.Token;

        string? requestedUser = null;
        string? requestedMode = null;
        if (payload.HasValue && payload.Value.ValueKind == JsonValueKind.Object)
        {
            if (payload.Value.TryGetProperty("username", out var u) && u.ValueKind == JsonValueKind.String)
                requestedUser = u.GetString();
            if (payload.Value.TryGetProperty("mode", out var m) && m.ValueKind == JsonValueKind.String)
                requestedMode = m.GetString();
        }

        var detected = _library.DetectOsuUsername();
        var settings = _settings.Current;
        var effectiveUser = !string.IsNullOrWhiteSpace(requestedUser)
            ? requestedUser.Trim()
            : (!string.IsNullOrWhiteSpace(settings.OsuUsername) ? settings.OsuUsername.Trim() : detected);

        var effectiveMode = !string.IsNullOrWhiteSpace(requestedMode)
            ? requestedMode
            : (settings.ProfileMode == "auto" ? null : settings.ProfileMode);

        var localScoresTask = Task.Run(
            () => LocalRecentPlaysService.ReadRecentLocalScores(_library.ResolvedOsuDirectory, 30),
            ct);

        var onlineTask = !string.IsNullOrWhiteSpace(effectiveUser)
            ? _profileService.FetchProfileAsync(effectiveUser, effectiveMode, _library.IsOwned, ct)
            : Task.FromResult<(OsuUserProfile?, List<OsuScoreItem>, List<OsuScoreItem>, string?)>((null, [], [], null));

        await Task.WhenAll(localScoresTask, onlineTask);
        var (profile, recent, best, error) = await onlineTask;

        return new ProfileBundle
        {
            Profile = profile,
            RecentScores = recent,
            BestScores = best,
            LocalRecentPlays = await localScoresTask,
            SessionPlays = _recentPlays.GetSessionPlays(),
            DetectedUsername = detected,
            Error = error,
        };
    }

    private async Task<object> HandleGetLocalRecentAsync()
    {
        var localScores = await Task.Run(
            () => LocalRecentPlaysService.ReadRecentLocalScores(_library.ResolvedOsuDirectory, 30));

        return new
        {
            localRecentPlays = localScores,
            sessionPlays = _recentPlays.GetSessionPlays(),
            detectedUsername = _library.DetectOsuUsername(),
        };
    }

    private async Task<BeatmapSearchResult> HandleSearchAsync(JsonElement? payload)
    {
        _activeSearchCts?.Cancel();
        _activeSearchCts?.Dispose();
        _activeSearchCts = new CancellationTokenSource();
        var ct = _activeSearchCts.Token;

        var query = payload.HasValue
            ? JsonSerializer.Deserialize<BeatmapSearchQuery>(payload.Value.GetRawText(), JsonOptions) ?? new BeatmapSearchQuery()
            : new BeatmapSearchQuery();

        return await _mirrorApi.SearchAsync(
            query,
            _settings.Current.PreferredMirror,
            _library.IsOwned,
            ct);
    }

    private async Task<BeatmapsetItem?> HandleLookupAsync(JsonElement? payload)
    {
        if (!payload.HasValue)
            return null;

        long? setId = payload.Value.TryGetProperty("beatmapsetId", out var s) && s.ValueKind == JsonValueKind.Number
            ? s.GetInt64()
            : null;
        long? bmId = payload.Value.TryGetProperty("beatmapId", out var b) && b.ValueKind == JsonValueKind.Number
            ? b.GetInt64()
            : null;

        if (!setId.HasValue && !bmId.HasValue)
            return null;

        var reference = new ParsedBeatmapReference(setId, bmId, $"{setId ?? bmId}");
        return await _mirrorApi.ResolveReferenceAsync(reference, _settings.Current.PreferredMirror, _library.IsOwned);
    }

    private DownloadTaskItem HandleEnqueueDownload(JsonElement? payload)
    {
        if (!payload.HasValue)
            throw new ArgumentException("Missing download payload");

        var request = JsonSerializer.Deserialize<DownloadRequest>(payload.Value.GetRawText(), JsonOptions)
            ?? throw new ArgumentException("Invalid download payload");

        return _downloads.Enqueue(request);
    }

    private bool HandleCancelDownload(JsonElement? payload)
    {
        var taskId = payload?.GetProperty("taskId").GetString();
        if (!string.IsNullOrWhiteSpace(taskId))
            _downloads.Cancel(taskId);
        return true;
    }

    private DownloadTaskItem? HandleRetryDownload(JsonElement? payload)
    {
        var taskId = payload?.GetProperty("taskId").GetString();
        return string.IsNullOrWhiteSpace(taskId) ? null : _downloads.Retry(taskId);
    }

    private bool HandleClearFinished()
    {
        _downloads.ClearFinished();
        return true;
    }

    private object HandleUpdateSettings(JsonElement? payload)
    {
        if (!payload.HasValue)
            throw new ArgumentException("Missing settings payload");

        var incoming = JsonSerializer.Deserialize<AppSettings>(payload.Value.GetRawText(), JsonOptions)
            ?? throw new ArgumentException("Invalid settings payload");

        var saved = _settings.Update(incoming);
        _applyHostSettingsAction(saved);

        return new
        {
            settings = saved,
            status = BuildStatusPayload(),
        };
    }

    private object HandleRescanLibrary()
    {
        _library.RefreshPathsAndScan();
        return new
        {
            ownedIds = _library.GetOwnedIds(),
            status = BuildStatusPayload(),
        };
    }

    private object HandleBrowseOsuFolder()
    {
        _setDialogOpenAction(true);
        try
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = "Chọn thư mục cài đặt osu! (chứa osu!.exe hoặc Songs/)",
                UseDescriptionForTitle = true,
                SelectedPath = Directory.Exists(_library.ResolvedOsuDirectory) ? _library.ResolvedOsuDirectory : string.Empty,
            };

            if (dialog.ShowDialog() == DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.SelectedPath))
            {
                var updated = _settings.Current;
                updated.OsuDirectory = dialog.SelectedPath;
                var saved = _settings.Update(updated, applyStartupRegistry: false);
                _applyHostSettingsAction(saved);
                return new
                {
                    selected = dialog.SelectedPath,
                    settings = saved,
                    status = BuildStatusPayload(),
                    ownedIds = _library.GetOwnedIds(),
                };
            }

            return new { selected = (string?)null };
        }
        finally
        {
            _setDialogOpenAction(false);
        }
    }

    private object HandleBrowseTosuExecutable()
    {
        _setDialogOpenAction(true);
        try
        {
            using var dialog = new OpenFileDialog
            {
                Title = "Chọn file tosu.exe",
                Filter = "tosu.exe|tosu.exe|Executable (*.exe)|*.exe",
                CheckFileExists = true,
            };

            if (!string.IsNullOrWhiteSpace(_tosuManager.ResolvedTosuPath))
            {
                var dir = Path.GetDirectoryName(_tosuManager.ResolvedTosuPath);
                if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                    dialog.InitialDirectory = dir;
            }

            if (dialog.ShowDialog() == DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.FileName))
            {
                var updated = _settings.Current;
                updated.TosuExecutablePath = dialog.FileName;
                var saved = _settings.Update(updated, applyStartupRegistry: false);
                _applyHostSettingsAction(saved);
                return new
                {
                    selected = dialog.FileName,
                    settings = saved,
                    status = BuildStatusPayload(),
                };
            }

            return new { selected = (string?)null };
        }
        finally
        {
            _setDialogOpenAction(false);
        }
    }

    private object HandleRestartTosu()
    {
        var s = _settings.Current;
        _tosuManager.Restart(s.TosuExecutablePath, s.TelemetryEndpoint, s.TosuIngameOverlayEnabled, s);
        _telemetry.ForceReconnect();
        return new { status = BuildStatusPayload() };
    }

    private bool HandleOpenSongsFolder()
    {
        var dir = _library.ResolvedSongsDirectory;
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            dir = _library.ResolvedOsuDirectory;

        if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
        {
            Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
            return true;
        }

        return false;
    }

    private bool HandleCloseOverlay()
    {
        _closeOverlayAction();
        return true;
    }

    private bool HandleDragWindow()
    {
        _dragWindowAction();
        return true;
    }

    private static bool HandleOpenExternalUrl(JsonElement? payload)
    {
        var url = payload?.GetProperty("url").GetString();
        if (string.IsNullOrWhiteSpace(url))
            return false;

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            return false;
        }

        Process.Start(new ProcessStartInfo { FileName = uri.ToString(), UseShellExecute = true });
        return true;
    }

    private void SendResponse(string id, bool ok, object? result, string? error)
    {
        if (string.IsNullOrWhiteSpace(id))
            return;

        var resp = new RpcResponse
        {
            Id = id,
            Ok = ok,
            Result = result,
            Error = error,
        };
        _postJsonToWebView(JsonSerializer.Serialize(resp, JsonOptions));
    }
}
