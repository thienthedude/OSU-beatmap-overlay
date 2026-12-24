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
    private readonly ILocalLibraryService _library;
    private readonly DownloadManagerService _downloads;
    private readonly OsuImportService _importService;
    private readonly OsuProfileService _profileService;
    private readonly LocalRecentPlaysService _recentPlays;
    private readonly LiveTelemetryService _telemetry;
    private readonly TosuProcessManager _tosuManager;
    private readonly TosuUpdaterService _tosuUpdater;
    private readonly OsuLaunchAutomationService _launchAutomation;
    private readonly SessionTrackerService _sessionTracker;
    private readonly MapRecommenderService _recommender;
    private readonly CountryRankingService _countryRanking;

    private readonly Func<OsuWindowState> _getOsuState;
    private readonly Func<bool> _getStandaloneMode;
    private readonly Func<bool> _getAutoExitActiveForSession;
    private readonly Func<string> _getHotkeyError;
    private readonly Func<string> _getHudHotkeyError;
    private readonly Func<bool> _getHudQuickHidden;
    private readonly Func<bool> _getHudDragUnlocked;
    private readonly Action _closeOverlayAction;
    private readonly Action _dragWindowAction;
    private readonly Action<bool> _setDialogOpenAction;
    private readonly Action<bool> _setHudDragUnlockAction;
    private readonly Action _toggleHudQuickVisibilityAction;
    private readonly Action<AppSettings> _applyHostSettingsAction;
    private readonly Action<string, bool> _postJsonToWebView;

    private CancellationTokenSource? _activeSearchCts;
    private CancellationTokenSource? _activeProfileCts;
    private CancellationTokenSource? _activeRecommendCts;
    private CancellationTokenSource? _activeCountryRankCts;

    public BridgeController(
        SettingsService settings,
        MirrorApiService mirrorApi,
        ILocalLibraryService library,
        DownloadManagerService downloads,
        OsuImportService importService,
        OsuProfileService profileService,
        LocalRecentPlaysService recentPlays,
        LiveTelemetryService telemetry,
        TosuProcessManager tosuManager,
        TosuUpdaterService tosuUpdater,
        OsuLaunchAutomationService launchAutomation,
        SessionTrackerService sessionTracker,
        MapRecommenderService recommender,
        CountryRankingService countryRanking,
        Func<OsuWindowState> getOsuState,
        Func<bool> getStandaloneMode,
        Func<bool> getAutoExitActiveForSession,
        Func<string> getHotkeyError,
        Func<string> getHudHotkeyError,
        Func<bool> getHudQuickHidden,
        Func<bool> getHudDragUnlocked,
        Action closeOverlayAction,
        Action dragWindowAction,
        Action<bool> setDialogOpenAction,
        Action<bool> setHudDragUnlockAction,
        Action toggleHudQuickVisibilityAction,
        Action<AppSettings> applyHostSettingsAction,
        Action<string, bool> postJsonToWebView)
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
        _tosuUpdater = tosuUpdater;
        _launchAutomation = launchAutomation;
        _sessionTracker = sessionTracker;
        _recommender = recommender;
        _countryRanking = countryRanking;
        _getOsuState = getOsuState;
        _getStandaloneMode = getStandaloneMode;
        _getAutoExitActiveForSession = getAutoExitActiveForSession;
        _getHotkeyError = getHotkeyError;
        _getHudHotkeyError = getHudHotkeyError;
        _getHudQuickHidden = getHudQuickHidden;
        _getHudDragUnlocked = getHudDragUnlocked;
        _closeOverlayAction = closeOverlayAction;
        _dragWindowAction = dragWindowAction;
        _setDialogOpenAction = setDialogOpenAction;
        _setHudDragUnlockAction = setHudDragUnlockAction;
        _toggleHudQuickVisibilityAction = toggleHudQuickVisibilityAction;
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
                "beatmaps.getCountryRanking" => await HandleGetCountryRankingAsync(req.Params),
                "recommendations.get" => await HandleGetRecommendationsAsync(req.Params),
                "profile.get" => await HandleGetProfileAsync(req.Params),
                "profile.getLocalRecent" => await HandleGetLocalRecentAsync(),
                "session.getSummary" => _sessionTracker.GetSnapshot(),
                "session.reset" => _sessionTracker.ResetSession(),
                "session.setGoal" => HandleSetDailyGoal(req.Params),
                "downloads.enqueue" => HandleEnqueueDownload(req.Params),
                "downloads.enqueueBatch" => HandleEnqueueBatch(req.Params),
                "downloads.cancel" => HandleCancelDownload(req.Params),
                "downloads.retry" => HandleRetryDownload(req.Params),
                "downloads.clearFinished" => HandleClearFinished(),
                "settings.update" => HandleUpdateSettings(req.Params),
                "library.rescan" => HandleRescanLibrary(),
                "library.browseOsuFolder" => HandleBrowseOsuFolder(),
                "library.browseLazerExecutable" => HandleBrowseLazerExecutable(),
                "library.openSongsFolder" => HandleOpenSongsFolder(),
                "tosu.browseExecutable" => HandleBrowseTosuExecutable(),
                "tosu.restart" => HandleRestartTosu(),
                "tosu.checkUpdate" => await HandleCheckTosuUpdateAsync(),
                "tosu.installUpdate" => await HandleInstallTosuUpdateAsync(),
                "launch.getStatus" => HandleGetLaunchStatus(),
                "launch.createShortcut" => HandleCreateLaunchShortcut(req.Params),
                "launch.removeShortcut" => HandleRemoveLaunchShortcut(),
                "launch.setTaskTrigger" => await HandleSetLaunchTaskTriggerAsync(req.Params),
                "hud.setDragUnlock" => HandleSetHudDragUnlock(req.Params),
                "hud.toggleQuickVisibility" => HandleToggleHudQuickVisibility(),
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

    public void BroadcastEvent(string eventName, object? payload, bool forceWhileHidden = false)
    {
        var msg = new HostEventMessage
        {
            Event = eventName,
            Payload = payload,
        };
        _postJsonToWebView(JsonSerializer.Serialize(msg, JsonOptions), !forceWhileHidden);
    }

    public HostStatusPayload BuildStatusPayload()
    {
        var osu = _getOsuState();
        var resolvedOsuExe = _library.GetOsuExecutablePath() ?? string.Empty;
        var launchStatus = _launchAutomation.GetStatus(resolvedOsuExe);
        var tosuRunning = _tosuManager.IsAnyTosuRunning();
        var s = _settings.Current;
        var tosuWaitingForOsu = s.LiveHudEnabled &&
            s.AutoManageTosu &&
            s.OnlyRunTosuWithOsu &&
            !osu.IsRunning &&
            !tosuRunning &&
            !string.IsNullOrWhiteSpace(_tosuManager.ResolvedTosuPath);

        return new HostStatusPayload
        {
            Edition = _library.IsLazerEdition ? "lazer" : "stable",
            ResolvedLazerExecutablePath = _library.IsLazerEdition ? resolvedOsuExe : string.Empty,
            ResolvedOsuExecutablePath = launchStatus.ResolvedOsuExecutablePath,
            LaunchShortcutExists = launchStatus.LaunchShortcutExists,
            LaunchShortcutPath = launchStatus.LaunchShortcutPath,
            TaskTriggerInstalled = launchStatus.TaskTriggerInstalled,
            TaskTriggerName = launchStatus.TaskTriggerName,
            AutoExitActiveForSession = _getAutoExitActiveForSession(),
            TosuWaitingForOsu = tosuWaitingForOsu,
            TosuVersion = _tosuManager.DetectedTosuVersion,
            OsuRunning = osu.IsRunning,
            OsuPlayingMap = osu.IsPlayingMap,
            CurrentPlayingTitle = osu.CurrentPlayingTitle,
            StandaloneMode = _getStandaloneMode(),
            ResolvedOsuDirectory = _library.ResolvedOsuDirectory,
            OwnedBeatmapsetCount = _library.OwnedCount,
            PendingImportCount = _importService.PendingImportCount,
            HotkeyError = _getHotkeyError(),
            HudHotkeyError = _getHudHotkeyError(),
            LiveHudQuickHidden = _getHudQuickHidden(),
            LiveHudDragUnlocked = _getHudDragUnlocked(),
            TelemetryConnected = _telemetry.IsConnected,
            TelemetrySource = _telemetry.ActiveSource,
            TosuManagedByApp = _tosuManager.IsManagedRunning,
            TosuRunning = tosuRunning,
            ResolvedTosuPath = _tosuManager.ResolvedTosuPath,
            TosuError = _tosuManager.LastError,
            OsuExclusiveFullscreen = _telemetry.IsConnected
                ? _telemetry.Latest.OsuFullscreen
                : _library.DetectOsuFullscreenFromCfg(),
            MonitorCount = Screen.AllScreens.Length,
            TosuIngameOverlayActive = _tosuManager.IsIngameOverlayActive,
            TosuIngameOverlayUrl = _tosuManager.GetIngameHudUrl(_settings.Current.TelemetryEndpoint),
            CurrentBeatmapId = _telemetry.Latest.BeatmapId,
            CurrentBeatmapsetId = _telemetry.Latest.BeatmapsetId,
            CurrentBeatmapChecksum = _telemetry.Latest.BeatmapChecksum,
            CurrentBeatmapTitle = _telemetry.Latest.BeatmapTitle,
            CurrentBeatmapArtist = _telemetry.Latest.BeatmapArtist,
            CurrentBeatmapVersion = _telemetry.Latest.BeatmapVersion,
            CurrentBeatmapModeInt = _telemetry.Latest.ModeInt,
            DetectedCountryCode = _telemetry.Latest.ProfileCountryCode,
            InGameLeaderboardType = _telemetry.Latest.LeaderboardType,
            InGameRank = _telemetry.Latest.InGameRank,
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
        sessionSummary = _sessionTracker.GetSnapshot(),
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
            () => _library.ReadRecentLocalScores(30),
            ct);

        var onlineTask = !string.IsNullOrWhiteSpace(effectiveUser)
            ? _profileService.FetchProfileAsync(effectiveUser, effectiveMode, _library.IsOwned, ct)
            : Task.FromResult<(OsuUserProfile?, List<OsuScoreItem>, List<OsuScoreItem>, string?)>((null, [], [], null));

        await Task.WhenAll(localScoresTask, onlineTask);
        var (profile, recent, best, error) = await onlineTask;

        if (profile is not null)
        {
            _sessionTracker.OnProfileFetched(profile);
        }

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
            () => _library.ReadRecentLocalScores(30));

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

    private async Task<BeatmapCountryRankingResult> HandleGetCountryRankingAsync(JsonElement? payload)
    {
        _activeCountryRankCts?.Cancel();
        _activeCountryRankCts?.Dispose();
        _activeCountryRankCts = new CancellationTokenSource();
        var ct = _activeCountryRankCts.Token;

        var req = payload.HasValue
            ? JsonSerializer.Deserialize<BeatmapCountryRankingRequest>(payload.Value.GetRawText(), JsonOptions) ?? new BeatmapCountryRankingRequest()
            : new BeatmapCountryRankingRequest();

        var latest = _telemetry.Latest;
        if (req.BeatmapId <= 0 && latest.Connected && latest.BeatmapId > 0)
        {
            req.BeatmapId = latest.BeatmapId;
            req.BeatmapsetId = latest.BeatmapsetId;
            req.BeatmapChecksum = latest.BeatmapChecksum;
            req.Mode = latest.ModeInt switch
            {
                1 => "taiko",
                2 => "fruits",
                3 => "mania",
                _ => "osu",
            };
        }

        if (string.IsNullOrWhiteSpace(req.CountryCode))
        {
            req.CountryCode = !string.IsNullOrWhiteSpace(latest.ProfileCountryCode)
                ? latest.ProfileCountryCode
                : "VN";
        }

        if (string.IsNullOrWhiteSpace(req.Username))
        {
            var settings = _settings.Current;
            req.Username = !string.IsNullOrWhiteSpace(settings.OsuUsername)
                ? settings.OsuUsername
                : (!string.IsNullOrWhiteSpace(latest.ProfileName) ? latest.ProfileName : _library.DetectOsuUsername());
        }

        return await _countryRanking.GetBeatmapCountryRankingAsync(
            req,
            _library.ResolvedOsuDirectory,
            latest,
            ct,
            _library);
    }

    private async Task<RecommendationResult> HandleGetRecommendationsAsync(JsonElement? payload)
    {
        _activeRecommendCts?.Cancel();
        _activeRecommendCts?.Dispose();
        _activeRecommendCts = new CancellationTokenSource();
        var ct = _activeRecommendCts.Token;

        var req = payload.HasValue
            ? JsonSerializer.Deserialize<RecommendationRequest>(payload.Value.GetRawText(), JsonOptions) ?? new RecommendationRequest()
            : new RecommendationRequest();

        var settings = _settings.Current;
        if (string.IsNullOrWhiteSpace(req.Username))
        {
            req.Username = !string.IsNullOrWhiteSpace(settings.OsuUsername)
                ? settings.OsuUsername
                : _library.DetectOsuUsername();
        }
        if (string.IsNullOrWhiteSpace(req.Mode) || string.Equals(req.Mode, "auto", StringComparison.OrdinalIgnoreCase))
        {
            req.Mode = settings.ProfileMode;
        }

        return await _recommender.GetRecommendationsAsync(req, settings.PreferredMirror, _library.IsOwned, ct);
    }

    private object HandleSetDailyGoal(JsonElement? payload)
    {
        double goal = 25.0;
        if (payload.HasValue && payload.Value.ValueKind == JsonValueKind.Object &&
            payload.Value.TryGetProperty("goal", out var g) && g.ValueKind == JsonValueKind.Number)
        {
            goal = g.GetDouble();
        }

        var updated = _settings.Current;
        updated.DailyPpGoal = Math.Clamp(goal, 0, 5000);
        var saved = _settings.Update(updated, applyStartupRegistry: false);
        _sessionTracker.UpdateDailyGoal(saved.DailyPpGoal);
        _applyHostSettingsAction(saved);
        return new { settings = saved, sessionSummary = _sessionTracker.GetSnapshot() };
    }

    private List<DownloadTaskItem> HandleEnqueueBatch(JsonElement? payload)
    {
        var results = new List<DownloadTaskItem>();
        if (!payload.HasValue || payload.Value.ValueKind != JsonValueKind.Array)
            return results;

        var requests = JsonSerializer.Deserialize<List<DownloadRequest>>(payload.Value.GetRawText(), JsonOptions);
        if (requests is null)
            return results;

        foreach (var req in requests)
        {
            if (req.BeatmapsetId <= 0 || _library.IsOwned(req.BeatmapsetId))
                continue;
            results.Add(_downloads.Enqueue(req));
        }

        return results;
    }

    private object HandleSetHudDragUnlock(JsonElement? payload)
    {
        var unlocked = true;
        if (payload.HasValue && payload.Value.ValueKind == JsonValueKind.Object &&
            payload.Value.TryGetProperty("unlocked", out var u))
        {
            unlocked = u.ValueKind == JsonValueKind.True;
        }

        _setHudDragUnlockAction(unlocked);
        return new { unlocked, status = BuildStatusPayload() };
    }

    private object HandleToggleHudQuickVisibility()
    {
        _toggleHudQuickVisibilityAction();
        return new { status = BuildStatusPayload() };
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
                Description = _library.IsLazerEdition
                    ? "Chọn thư mục dữ liệu osu!lazer (chứa client.realm, mặc định %APPDATA%\\osu)"
                    : "Chọn thư mục cài đặt osu! (chứa osu!.exe hoặc Songs/)",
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

    private object HandleBrowseLazerExecutable()
    {
        _setDialogOpenAction(true);
        try
        {
            using var dialog = new OpenFileDialog
            {
                Title = "Chọn file osu!.exe của osu!lazer",
                Filter = "osu!.exe|osu!.exe|Executable (*.exe)|*.exe",
                CheckFileExists = true,
            };

            var existingExe = _library.GetOsuExecutablePath();
            if (!string.IsNullOrWhiteSpace(existingExe))
            {
                var dir = Path.GetDirectoryName(existingExe);
                if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                    dialog.InitialDirectory = dir;
            }

            if (dialog.ShowDialog() == DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.FileName))
            {
                var updated = _settings.Current;
                updated.LazerExecutablePath = dialog.FileName;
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

    private async Task<TosuReleaseInfo> HandleCheckTosuUpdateAsync()
    {
        return await _tosuUpdater.CheckLatestReleaseAsync(_tosuManager.DetectedTosuVersion);
    }

    private async Task<object> HandleInstallTosuUpdateAsync()
    {
        var stagingDir = _tosuManager.ManagedTosuStagingDirectory;
        var installResult = await _tosuUpdater.DownloadAndInstallLatestAsync(
            stagingDir,
            _tosuManager.DetectedTosuVersion,
            () => _tosuManager.StopManaged());

        if (installResult.Success && !string.IsNullOrWhiteSpace(installResult.InstalledExePath))
        {
            var updated = _settings.Current;
            updated.TosuExecutablePath = installResult.InstalledExePath;
            var saved = _settings.Update(updated, applyStartupRegistry: false);
            _applyHostSettingsAction(saved);
            _tosuManager.Restart(saved.TosuExecutablePath, saved.TelemetryEndpoint, saved.TosuIngameOverlayEnabled, saved);
            _telemetry.ForceReconnect();
            return new
            {
                result = installResult,
                settings = saved,
                status = BuildStatusPayload(),
            };
        }

        return new
        {
            result = installResult,
            status = BuildStatusPayload(),
        };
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

    private object HandleGetLaunchStatus()
    {
        var launchStatus = _launchAutomation.GetStatus(_library.GetOsuExecutablePath(), forceRefreshTaskQuery: true);
        return new
        {
            launchStatus,
            status = BuildStatusPayload(),
        };
    }

    private object HandleCreateLaunchShortcut(JsonElement? payload)
    {
        var disableStartup = true;
        if (payload.HasValue && payload.Value.ValueKind == JsonValueKind.Object &&
            payload.Value.TryGetProperty("disableStartup", out var ds) &&
            (ds.ValueKind == JsonValueKind.True || ds.ValueKind == JsonValueKind.False))
        {
            disableStartup = ds.GetBoolean();
        }

        var result = _launchAutomation.CreateDesktopShortcut(_library.GetOsuExecutablePath());
        AppSettings? saved = null;
        if (result.Success)
        {
            var updated = _settings.Current;
            if (disableStartup)
                updated.StartWithWindows = false;
            updated.AutoExitWithOsu = true;
            saved = _settings.Update(updated, applyStartupRegistry: disableStartup);
            _applyHostSettingsAction(saved);
        }

        return new
        {
            success = result.Success,
            message = result.Message,
            launchStatus = result.Status,
            settings = saved ?? _settings.Current,
            status = BuildStatusPayload(),
        };
    }

    private object HandleRemoveLaunchShortcut()
    {
        var result = _launchAutomation.RemoveDesktopShortcut(_library.GetOsuExecutablePath());
        return new
        {
            success = result.Success,
            message = result.Message,
            launchStatus = result.Status,
            status = BuildStatusPayload(),
        };
    }

    private async Task<object> HandleSetLaunchTaskTriggerAsync(JsonElement? payload)
    {
        var enabled = false;
        var disableStartup = true;
        if (payload.HasValue && payload.Value.ValueKind == JsonValueKind.Object)
        {
            if (payload.Value.TryGetProperty("enabled", out var en) &&
                (en.ValueKind == JsonValueKind.True || en.ValueKind == JsonValueKind.False))
            {
                enabled = en.GetBoolean();
            }
            if (payload.Value.TryGetProperty("disableStartup", out var ds) &&
                (ds.ValueKind == JsonValueKind.True || ds.ValueKind == JsonValueKind.False))
            {
                disableStartup = ds.GetBoolean();
            }
        }

        // Prevent Windows UAC elevation prompt from deactivating & auto-hiding our overlay window
        _setDialogOpenAction(true);
        LaunchAutomationActionResult result;
        try
        {
            var osuExe = _library.GetOsuExecutablePath();
            result = enabled
                ? await _launchAutomation.EnableTaskTriggerAsync(osuExe)
                : await _launchAutomation.DisableTaskTriggerAsync(osuExe);
        }
        finally
        {
            _setDialogOpenAction(false);
        }

        AppSettings? saved = null;
        if (result.Success && enabled)
        {
            var updated = _settings.Current;
            if (disableStartup)
                updated.StartWithWindows = false;
            updated.AutoExitWithOsu = true;
            saved = _settings.Update(updated, applyStartupRegistry: disableStartup);
            _applyHostSettingsAction(saved);
        }

        return new
        {
            success = result.Success,
            message = result.Message,
            launchStatus = result.Status,
            settings = saved ?? _settings.Current,
            status = BuildStatusPayload(),
        };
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
        _postJsonToWebView(JsonSerializer.Serialize(resp, JsonOptions), false);
    }
}
