using System.Diagnostics;
using System.IO;
using System.Windows;
using OsuBeatOverlay.App.Native;
using OsuBeatOverlay.App.Services;
using OsuBeatOverlay.App.Windows;
using OsuBeatOverlay.Core.Models;
using OsuBeatOverlay.Core.Native;
using OsuBeatOverlay.Core.Services;
#if OSU_LAZER
using OsuBeatOverlay.Lazer.Core.Services;
#endif

namespace OsuBeatOverlay.App;

public partial class App : System.Windows.Application
{
#if OSU_LAZER
    private const bool IsLazerEdition = true;
    private const string AppDataFolderName = "OsuBeatOverlay-Lazer";
    private const string StartupValueName = "OsuBeatOverlay-Lazer";
    private const string SingleInstanceMutexName = @"Global\OsuBeatOverlay_Lazer_SingleInstance_v1";
    private const string ActivateEventName = @"Global\OsuBeatOverlay_Lazer_Activate_v1";
#else
    private const bool IsLazerEdition = false;
    private const string AppDataFolderName = "OsuBeatOverlay";
    private const string StartupValueName = "OsuBeatOverlay";
    private const string SingleInstanceMutexName = @"Global\OsuBeatOverlay_SingleInstance_v1";
    private const string ActivateEventName = @"Global\OsuBeatOverlay_Activate_v1";
#endif

    private Mutex? _singleInstanceMutex;
    private EventWaitHandle? _activateEvent;
    private volatile bool _isShuttingDown;

    private SettingsService _settings = null!;
    private ILocalLibraryService _library = null!;
    private MirrorApiService _mirrorApi = null!;
    private OsuImportService _importService = null!;
    private DownloadManagerService _downloads = null!;
    private OsuProfileService _profileService = null!;
    private LocalRecentPlaysService _recentPlays = null!;
    private LiveTelemetryService _telemetry = null!;
    private TosuProcessManager _tosuManager = null!;
    private TosuUpdaterService _tosuUpdater = null!;
    private OsuLaunchAutomationService _launchAutomation = null!;
    private SessionTrackerService _sessionTracker = null!;
    private MultiplayerWatcherService _multiplayerWatcher = null!;
    private MapRecommenderService _recommender = null!;
    private CountryRankingService _countryRanking = null!;

    private OsuWindowTracker _osuTracker = null!;
    private GlobalHotkeyManager _hotkeyManager = null!;
    private ClipboardWatcher _clipboardWatcher = null!;
    private TrayIconManager _trayManager = null!;

    private OverlayWindow _overlayWindow = null!;
    private FloatingHandleWindow _floatingHandle = null!;
    private ClipboardToastWindow _clipboardToast = null!;
    private LiveHudWindow _liveHudWindow = null!;
    private BridgeController _bridge = null!;
    private bool? _lastReportedOsuFullscreen;
    private long _lastReportedBeatmapId;
    private string _lastReportedCountryCode = string.Empty;
    private volatile bool _wasOsuRunning;
    private volatile bool _everSawOsuRunning;
    private volatile bool _autoExitSessionRequested;
    private volatile bool _isStandaloneWindowVisible;
    private long _appStartedTicks = DateTimeOffset.UtcNow.UtcTicks;
    private long _osuLastSeenAliveTicks;
    private int _watchdogBusy;
    private int _watchdogExitScheduled;
    private System.Threading.Timer? _autoExitWatchdogTimer;
    private System.Windows.Threading.DispatcherTimer? _tosuIdleStopTimer;
    private bool _wasOsuForegroundVisible;
    private bool _liveHudQuickHidden;
    private int _hudRefreshQueued;
    private DateTimeOffset _lastTosuAutoRetryUtc = DateTimeOffset.MinValue;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, exArgs) =>
        {
            if (exArgs.ExceptionObject is Exception ex)
                LogDiagnosticError("UnhandledException", ex);
        };

        var launchOsuArg = e.Args.Any(a => a.Equals("--launch-osu", StringComparison.OrdinalIgnoreCase));
        var autoExitArg = e.Args.Any(a => a.Equals("--auto-exit", StringComparison.OrdinalIgnoreCase));
        var startMinimized = launchOsuArg || autoExitArg ||
            e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));

        _singleInstanceMutex = new Mutex(true, SingleInstanceMutexName, out var isNewInstance);
        if (!isNewInstance)
        {
            if (launchOsuArg)
            {
                // Overlay is already running in tray — just launch osu! cleanly without popping up an empty overlay window.
                LaunchOsuForSecondaryShortcutInvocation();
            }
            else if (!startMinimized)
            {
                // Signal the already-running tray instance to pop open the overlay instead of exiting silently!
                try
                {
                    using var wakeEvt = EventWaitHandle.OpenExisting(ActivateEventName);
                    wakeEvt.Set();
                }
                catch
                {
                    // Existing instance may still be initializing
                }
            }

            Shutdown();
            return;
        }

        _autoExitSessionRequested = launchOsuArg || autoExitArg;
        Interlocked.Exchange(ref _appStartedTicks, DateTimeOffset.UtcNow.UtcTicks);
        ResetLifecycleLog($"OnStartup pid={Environment.ProcessId} args=[{string.Join(' ', e.Args)}] autoExitArg={autoExitArg} launchOsuArg={launchOsuArg}");
        StartSingleInstanceActivationListener();

        // Core services (edition-isolated AppData folder & library backend)
        _settings = new SettingsService(appDataFolderName: AppDataFolderName, startupValueName: StartupValueName);
#if OSU_LAZER
        _library = new LazerRealmLibraryService();
#else
        _library = new LocalLibraryService();
#endif
        _mirrorApi = new MirrorApiService();
        _importService = new OsuImportService(_settings, _library, appDataFolderName: AppDataFolderName);
        _downloads = new DownloadManagerService(_settings, _importService);
        _profileService = new OsuProfileService();
        _recentPlays = new LocalRecentPlaysService(appDataFolderName: AppDataFolderName);
        _telemetry = new LiveTelemetryService();
        _tosuManager = new TosuProcessManager(appDataFolderName: AppDataFolderName);
        _tosuUpdater = new TosuUpdaterService();
        _launchAutomation = new OsuLaunchAutomationService(IsLazerEdition, AppDataFolderName);
        _sessionTracker = new SessionTrackerService(initialDailyPpGoal: _settings.Current.DailyPpGoal, appDataFolderName: AppDataFolderName);
        _multiplayerWatcher = new MultiplayerWatcherService();
        _recommender = new MapRecommenderService(_profileService, _mirrorApi);
        _countryRanking = new CountryRankingService();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => _tosuManager.Dispose();

        _library.Configure(_settings.Current.OsuDirectory, _settings.Current.LazerExecutablePath);

        // Windows & native managers
        _overlayWindow = new OverlayWindow();
        _floatingHandle = new FloatingHandleWindow();
        _clipboardToast = new ClipboardToastWindow();
        _liveHudWindow = new LiveHudWindow();
        _osuTracker = new OsuWindowTracker(Dispatcher, targetLazer: IsLazerEdition);
        _hotkeyManager = new GlobalHotkeyManager();
        _clipboardWatcher = new ClipboardWatcher();
        _trayManager = new TrayIconManager();

        _bridge = new BridgeController(
            settings: _settings,
            mirrorApi: _mirrorApi,
            library: _library,
            downloads: _downloads,
            importService: _importService,
            profileService: _profileService,
            recentPlays: _recentPlays,
            telemetry: _telemetry,
            tosuManager: _tosuManager,
            tosuUpdater: _tosuUpdater,
            launchAutomation: _launchAutomation,
            sessionTracker: _sessionTracker,
            recommender: _recommender,
            countryRanking: _countryRanking,
            getOsuState: () => _osuTracker.CurrentState,
            getStandaloneMode: () => _overlayWindow.IsStandaloneMode,
            getAutoExitActiveForSession: () => _autoExitSessionRequested || _settings.Current.AutoExitWithOsu,
            getHotkeyError: () => _hotkeyManager.LastError,
            getHudHotkeyError: () => _hotkeyManager.HudLastError,
            getHudQuickHidden: () => _liveHudQuickHidden,
            getHudDragUnlocked: () => _liveHudWindow.IsDragUnlocked,
            closeOverlayAction: () => Dispatcher.InvokeAsync(CloseOverlayAndRestoreFocus),
            dragWindowAction: () => Dispatcher.InvokeAsync(() => _overlayWindow.StartStandaloneDrag()),
            setDialogOpenAction: open => Dispatcher.Invoke(() => _overlayWindow.SetDialogOpen(open)),
            setHudDragUnlockAction: unlocked => Dispatcher.InvokeAsync(() => SetHudDragUnlockMode(unlocked)),
            toggleHudQuickVisibilityAction: () => Dispatcher.InvokeAsync(ToggleLiveHudQuickVisibility),
            applyHostSettingsAction: s => Dispatcher.InvokeAsync(() => ApplyHostSettings(s)),
            postJsonToWebView: (json, skipIfHidden) => _overlayWindow.PostJsonMessage(json, skipIfHidden));

        WireEvents();
        _osuTracker.Start();
        if (_osuTracker.CurrentState.IsRunning || IsAnyOsuProcessAlive())
        {
            _everSawOsuRunning = true;
            Interlocked.Exchange(ref _osuLastSeenAliveTicks, DateTimeOffset.UtcNow.UtcTicks);
            _wasOsuRunning = _osuTracker.CurrentState.IsRunning;
        }
        ApplyHostSettings(_settings.Current);
        StartAutoExitWatchdog();

        if (launchOsuArg && !_osuTracker.CurrentState.IsRunning)
        {
            OsuLaunchAutomationService.LaunchOsuProcess(_library.GetOsuExecutablePath());
        }

        if (!startMinimized && _settings.Current.StartWithWindows)
        {
            // Keep Windows Startup Run key pointing at the latest executable the user ran manually
            SettingsService.TryApplyStartupRegistration(true, StartupValueName);
        }

        if (startMinimized)
        {
            if (!launchOsuArg && !autoExitArg)
            {
                _trayManager.ShowStartupBalloon(_settings.Current.Language, _settings.Current.Hotkey);
            }
            return;
        }

        // If osu! is running when user opens the app manually, show attached overlay right away (if foreground) or tray balloon.
        // If osu! is not running yet, open Standalone Mode so user sees the browser immediately!
        var initialState = _osuTracker.CurrentState;
        if (initialState.IsRunning && !initialState.IsMinimized)
        {
            if (initialState.IsForeground)
            {
                await OpenOverlayAsync();
            }
            else
            {
                _trayManager.ShowStartupBalloon(_settings.Current.Language, _settings.Current.Hotkey);
            }
        }
        else
        {
            await OpenStandaloneAsync();
        }
    }

    private void WireEvents()
    {
        _overlayWindow.WebMessageReceived += json => _ = _bridge.HandleWebMessageAsync(json);
        _overlayWindow.OverlayHidden += () =>
        {
            _isStandaloneWindowVisible = false;
            _bridge.BroadcastEvent("overlay:closed", null, forceWhileHidden: true);
            RefreshFloatingHandle();
            RefreshLiveHud();
            EvaluateAutoExitWatchdog();
        };

        _floatingHandle.Clicked += () => _ = OpenOverlayAsync();

        _hotkeyManager.HotkeyPressed += () => Dispatcher.InvokeAsync(OnGlobalHotkeyPressed);
        _hotkeyManager.HudToggleHotkeyPressed += () => Dispatcher.InvokeAsync(ToggleLiveHudQuickVisibility);

        _liveHudWindow.CustomPositionSaved += (xRatio, yRatio) =>
        {
            var updated = _settings.Current;
            updated.LiveHudPosition = "Custom";
            updated.LiveHudCustomXRatio = xRatio;
            updated.LiveHudCustomYRatio = yRatio;
            var saved = _settings.Update(updated, applyStartupRegistry: false);
            ApplyHostSettings(saved);
        };
        _liveHudWindow.DragLockChanged += () =>
        {
            _bridge.BroadcastEvent("status:updated", _bridge.BuildStatusPayload());
            RefreshLiveHud();
        };

        _osuTracker.StateChanged += state =>
        {
            _importService.UpdateOsuWindowState(state);
            _recentPlays.OnOsuWindowStateChanged(state);
            _overlayWindow.SyncBoundsToOsu(state);

            if (!_overlayWindow.IsStandaloneMode && _overlayWindow.IsOverlayVisible)
            {
                if (!state.IsRunning)
                {
                    _overlayWindow.HideOverlay();
                }
                else if (state.IsMinimized)
                {
                    // In Exclusive Fullscreen, activating our overlay makes Windows minimize osu!.
                    // Keep the overlay open & interactive, and restore osu! Fullscreen when user closes the overlay.
                    _overlayWindow.MarkExclusiveFullscreenSwitch();
                }
            }

            RefreshFloatingHandle();
            RefreshLiveHud();

            // When osu! starts up (especially after a Windows reboot or Task Scheduler launch),
            // retry any failed boot-time hotkey registration and ensure managed tosu is running!
            if (state.IsRunning)
            {
                _everSawOsuRunning = true;
                Interlocked.Exchange(ref _osuLastSeenAliveTicks, DateTimeOffset.UtcNow.UtcTicks);
                CancelPendingTosuIdleStop();
                if (!_wasOsuRunning)
                {
                    EnsureRuntimeServicesHealthyForOsu();
                }
            }
            else if (_wasOsuRunning)
            {
                HandleOsuClosedTransition();
            }
            _wasOsuRunning = state.IsRunning;

            var isOsuFgVisible = state.IsRunning && state.IsForeground && !state.IsMinimized;
            if (isOsuFgVisible && !_wasOsuForegroundVisible && !_overlayWindow.IsOverlayVisible)
            {
                ScheduleFullscreenZOrderReassert();
            }
            _wasOsuForegroundVisible = isOsuFgVisible;

            _bridge.BroadcastEvent("status:updated", _bridge.BuildStatusPayload());
        };

        _telemetry.TelemetryUpdated += data =>
        {
            _importService.UpdateTelemetryGameplayState(data.GameState == 2);
            _sessionTracker.OnTelemetry(data, _osuTracker.CurrentState.CurrentPlayingTitle);
            _multiplayerWatcher.OnTelemetry(
                data,
                _settings.Current.MultiplayerMode,
                _library.IsOwned,
                _downloads.IsBeatmapsetActiveOrCompleted);

            // Coalesce UI refreshes so at most 1 RefreshLiveHud delegate is ever queued on WPF Dispatcher
            if (Interlocked.Exchange(ref _hudRefreshQueued, 1) == 0)
            {
                Dispatcher.BeginInvoke(() =>
                {
                    Volatile.Write(ref _hudRefreshQueued, 0);
                    RefreshLiveHud();
                    var latestData = _telemetry.Latest;
                    var latestFs = latestData.OsuFullscreen;
                    var mapOrCountryChanged =
                        latestData.BeatmapId != _lastReportedBeatmapId ||
                        !string.Equals(latestData.ProfileCountryCode, _lastReportedCountryCode, StringComparison.Ordinal);

                    if (_lastReportedOsuFullscreen != latestFs || mapOrCountryChanged)
                    {
                        _lastReportedOsuFullscreen = latestFs;
                        _lastReportedBeatmapId = latestData.BeatmapId;
                        _lastReportedCountryCode = latestData.ProfileCountryCode;
                        _bridge.BroadcastEvent("status:updated", _bridge.BuildStatusPayload());
                    }
                });
            }
        };

        _sessionTracker.SummaryChanged += summary =>
            _bridge.BroadcastEvent("session:summaryUpdated", summary);

        _multiplayerWatcher.MissingBeatmapDetected += (setId, bmId) =>
            _ = HandleMultiplayerMissingBeatmapAsync(setId, bmId);
        _telemetry.ConnectionStateChanged += (_, _) =>
            Dispatcher.BeginInvoke(() =>
            {
                RefreshLiveHud();
                _bridge.BroadcastEvent("status:updated", _bridge.BuildStatusPayload());
            });

        _tosuManager.StateChanged += () =>
            Dispatcher.BeginInvoke(() =>
            {
                _bridge.BroadcastEvent("status:updated", _bridge.BuildStatusPayload());
                ScheduleTosuAutoRecoveryIfNeeded();
            });

        _downloads.QueueChanged += list =>
            _bridge.BroadcastEvent("downloads:updated", list);

        _library.LibraryChanged += _ =>
        {
            _bridge.BroadcastEvent("library:updated", new { ownedIds = _library.GetOwnedIds() });
            _bridge.BroadcastEvent("status:updated", _bridge.BuildStatusPayload());
        };

        _importService.PendingCountChanged += _ =>
            _bridge.BroadcastEvent("status:updated", _bridge.BuildStatusPayload());

        _recentPlays.SessionPlaysChanged += plays =>
            _bridge.BroadcastEvent("session:playsUpdated", plays);

        _clipboardWatcher.BeatmapLinkCopied += reference => _ = HandleCopiedBeatmapLinkAsync(reference);

        _clipboardToast.DownloadRequested += item =>
        {
            _downloads.Enqueue(new DownloadRequest
            {
                BeatmapsetId = item.Id,
                Title = item.Title,
                Artist = item.Artist,
                Creator = item.Creator,
                CoverUrl = item.Covers.List,
            });
        };

        _clipboardToast.InspectRequested += item => _ = OpenOverlayWithBeatmapAsync(item);

        _trayManager.OpenOverlayRequested += () => _ = OpenSmartAsync();
        _trayManager.OpenStandaloneRequested += () => _ = OpenStandaloneAsync();
        _trayManager.RescanSongsRequested += () => _library.RefreshPathsAndScan();
        _trayManager.OpenSongsFolderRequested += OpenSongsFolder;
        _trayManager.ExitRequested += ShutdownApp;
    }

    private void ApplyHostSettings(AppSettings s)
    {
        _hotkeyManager.TryRegister(s.Hotkey);
        _hotkeyManager.TryRegisterHudToggle(s.LiveHudToggleHotkey);
        _library.Configure(s.OsuDirectory, s.LazerExecutablePath);
        _clipboardWatcher.Enabled = !string.Equals(s.ClipboardMode, "Off", StringComparison.OrdinalIgnoreCase);
        _sessionTracker.UpdateDailyGoal(s.DailyPpGoal);
        var allowStartTosu = !s.OnlyRunTosuWithOsu || _osuTracker.CurrentState.IsRunning;
        _tosuManager.ApplySettings(
            s.LiveHudEnabled,
            s.AutoManageTosu,
            s.TosuExecutablePath,
            s.TelemetryEndpoint,
            s.TosuIngameOverlayEnabled,
            s,
            allowStartProcess: allowStartTosu);
        _telemetry.Configure(s.LiveHudEnabled, s.TelemetryEndpoint);
        _trayManager.UpdateLanguage(s.Language, s.Hotkey);
        RefreshFloatingHandle();
        RefreshLiveHud();
        _bridge.BroadcastEvent("settings:updated", s);
        _bridge.BroadcastEvent("status:updated", _bridge.BuildStatusPayload());
    }

    private void ToggleLiveHudQuickVisibility()
    {
        if (!_settings.Current.LiveHudEnabled)
            return;

        _liveHudQuickHidden = !_liveHudQuickHidden;
        RefreshLiveHud();
        _bridge.BroadcastEvent("status:updated", _bridge.BuildStatusPayload());
    }

    private void SetHudDragUnlockMode(bool unlocked)
    {
        if (unlocked)
        {
            _liveHudQuickHidden = false;
            if (_overlayWindow.IsOverlayVisible)
            {
                CloseOverlayAndRestoreFocus();
            }
        }

        _liveHudWindow.SetDragUnlockMode(
            unlocked,
            _osuTracker.CurrentState,
            _settings.Current,
            _osuTracker.OsuWindowHandle);
    }

    private void RefreshLiveHud()
    {
        var latest = _telemetry.Latest;
        var countryBadge = latest.BeatmapId > 0 ? _countryRanking.GetCachedHudBadge(latest.BeatmapId) : null;
        _liveHudWindow.UpdateHud(
            _osuTracker.CurrentState,
            latest,
            _settings.Current,
            _overlayWindow.IsOverlayVisible,
            _osuTracker.OsuWindowHandle,
            _liveHudQuickHidden,
            countryBadge);
    }

    private void RefreshFloatingHandle()
    {
        var s = _settings.Current;
        _floatingHandle.UpdateVisuals(
            _osuTracker.CurrentState,
            s.ShowFloatingHandle,
            _overlayWindow.IsOverlayVisible,
            s.FloatingHandleSide,
            s.Hotkey,
            s.AccentHue);
    }

    private async void OnGlobalHotkeyPressed()
    {
        if (_overlayWindow.IsOverlayVisible)
        {
            CloseOverlayAndRestoreFocus();
            return;
        }

        await OpenSmartAsync();
    }

    private async Task OpenSmartAsync()
    {
        var osuState = _osuTracker.CurrentState;
        if (osuState.IsRunning)
        {
            await OpenOverlayAsync();
        }
        else
        {
            await OpenStandaloneAsync();
        }
    }

    private async Task OpenOverlayAsync(BeatmapsetItem? inspectBeatmap = null)
    {
        var osuState = _osuTracker.CurrentState;
        if (!osuState.IsRunning)
        {
            await OpenStandaloneAsync(inspectBeatmap);
            return;
        }

        _floatingHandle.Hide();
        _liveHudWindow.Hide();
        _isStandaloneWindowVisible = false;
        await _overlayWindow.ShowAttachedToOsuAsync(osuState);
        BroadcastFreshStateToWebView(inspectBeatmap);
    }

    private async Task OpenStandaloneAsync(BeatmapsetItem? inspectBeatmap = null)
    {
        _isStandaloneWindowVisible = true;
        await _overlayWindow.ShowStandaloneAsync();
        BroadcastFreshStateToWebView(inspectBeatmap);
    }

    private void BroadcastFreshStateToWebView(BeatmapsetItem? inspectBeatmap)
    {
        // Sync any updates skipped while WebView2 was suspended during gameplay
        _bridge.BroadcastEvent("status:updated", _bridge.BuildStatusPayload(), forceWhileHidden: true);
        _bridge.BroadcastEvent("downloads:updated", _downloads.GetSnapshot(), forceWhileHidden: true);
        _bridge.BroadcastEvent("library:updated", new { ownedIds = _library.GetOwnedIds() }, forceWhileHidden: true);
        _bridge.BroadcastEvent("session:summaryUpdated", _sessionTracker.GetSnapshot(), forceWhileHidden: true);
        _bridge.BroadcastEvent("overlay:opened", new { inspectBeatmap }, forceWhileHidden: true);
    }

    private async Task OpenOverlayWithBeatmapAsync(BeatmapsetItem item)
    {
        var osuState = _osuTracker.CurrentState;
        if (osuState.IsRunning && !osuState.IsMinimized)
            await OpenOverlayAsync(item);
        else
            await OpenStandaloneAsync(item);
    }

    private void CloseOverlayAndRestoreFocus()
    {
        var wasAttached = !_overlayWindow.IsStandaloneMode;
        if (wasAttached)
        {
            // Restore & activate osu! BEFORE hiding our active overlay window so Windows
            // still grants our process the foreground lock (critical when restoring Fullscreen osu!).
            _osuTracker.RestoreFocusToOsu();
        }

        _overlayWindow.HideOverlay();

        if (wasAttached)
        {
            _osuTracker.ForceRefreshNow();
        }

        RefreshFloatingHandle();
        RefreshLiveHud();

        if (wasAttached)
        {
            ScheduleFullscreenZOrderReassert();
        }
    }

    private void ScheduleFullscreenZOrderReassert()
    {
        // When osu! returns to Fullscreen (Windows 11 FSO / DXGI Flip), it promotes its HWND above
        // existing topmost overlays ~100-400ms after gaining foreground. Re-check and lift cleanly.
        foreach (var delayMs in new[] { 120, 350, 800 })
        {
            _ = Task.Delay(delayMs).ContinueWith(_ =>
            {
                Dispatcher.BeginInvoke(() =>
                {
                    if (_overlayWindow.IsOverlayVisible)
                        return;

                    _osuTracker.ForceRefreshNow();
                    RefreshFloatingHandle();
                    RefreshLiveHud();

                    var state = _osuTracker.CurrentState;
                    if (state.IsRunning && state.IsForeground && !state.IsMinimized)
                    {
                        var osuHwnd = _osuTracker.OsuWindowHandle;
                        _floatingHandle.EnsureAboveOsu(osuHwnd);
                        _liveHudWindow.EnsureAboveOsu(osuHwnd);
                    }
                });
            });
        }
    }

    private async Task HandleMultiplayerMissingBeatmapAsync(long beatmapsetId, long beatmapId)
    {
        var mode = _settings.Current.MultiplayerMode;
        if (string.Equals(mode, "Off", StringComparison.OrdinalIgnoreCase))
            return;

        if (_library.IsOwned(beatmapsetId) || _downloads.IsBeatmapsetActiveOrCompleted(beatmapsetId))
            return;

        var reference = new ParsedBeatmapReference(beatmapsetId, beatmapId > 0 ? beatmapId : null, $"multi/{beatmapsetId}");
        var item = await _mirrorApi.ResolveReferenceAsync(reference, _settings.Current.PreferredMirror, _library.IsOwned);
        if (item is null || item.Owned)
            return;

        if (string.Equals(mode, "AutoDownload", StringComparison.OrdinalIgnoreCase))
        {
            _downloads.Enqueue(new DownloadRequest
            {
                BeatmapsetId = item.Id,
                Title = item.Title,
                Artist = item.Artist,
                Creator = item.Creator,
                CoverUrl = item.Covers.List,
            });
            return;
        }

        await Dispatcher.InvokeAsync(() =>
        {
            _clipboardToast.ShowBeatmap(
                item,
                _osuTracker.CurrentState,
                _settings.Current.Language,
                _settings.Current.AccentHue,
                isMultiplayerMissing: true);
        });
    }

    private async Task HandleCopiedBeatmapLinkAsync(ParsedBeatmapReference reference)
    {
        var mode = _settings.Current.ClipboardMode;
        if (string.Equals(mode, "Off", StringComparison.OrdinalIgnoreCase))
            return;

        var item = await _mirrorApi.ResolveReferenceAsync(reference, _settings.Current.PreferredMirror, _library.IsOwned);
        if (item is null)
            return;

        if (string.Equals(mode, "AutoDownload", StringComparison.OrdinalIgnoreCase))
        {
            _downloads.Enqueue(new DownloadRequest
            {
                BeatmapsetId = item.Id,
                Title = item.Title,
                Artist = item.Artist,
                Creator = item.Creator,
                CoverUrl = item.Covers.List,
            });
            return;
        }

        // Default: show 1-click non-activating toast
        await Dispatcher.InvokeAsync(() =>
        {
            _clipboardToast.ShowBeatmap(item, _osuTracker.CurrentState, _settings.Current.Language, _settings.Current.AccentHue);
        });
    }

    private void OpenSongsFolder()
    {
        var dir = _library.ResolvedSongsDirectory;
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            dir = _library.ResolvedOsuDirectory;

        if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
        {
            Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
        }
    }

    private void StartSingleInstanceActivationListener()
    {
        try
        {
            _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
            var listenerThread = new Thread(() =>
            {
                while (!_isShuttingDown)
                {
                    try
                    {
                        if (_activateEvent.WaitOne(1000) && !_isShuttingDown)
                        {
                            Dispatcher.InvokeAsync(async () =>
                            {
                                EnsureRuntimeServicesHealthyForOsu();
                                await OpenSmartAsync();
                            });
                        }
                    }
                    catch
                    {
                        break;
                    }
                }
            })
            {
                IsBackground = true,
                Name = "OsuBeatOverlay_ActivateListener",
            };
            listenerThread.Start();
        }
        catch
        {
            // Non-fatal if OS rejects event handle
        }
    }

    private void EnsureRuntimeServicesHealthyForOsu()
    {
        var s = _settings.Current;

        if (!string.IsNullOrEmpty(_hotkeyManager.LastError))
            _hotkeyManager.TryRegister(s.Hotkey);
        if (!string.IsNullOrEmpty(_hotkeyManager.HudLastError))
            _hotkeyManager.TryRegisterHudToggle(s.LiveHudToggleHotkey);

        if (s.LiveHudEnabled && s.AutoManageTosu && !_tosuManager.IsAnyTosuRunning())
        {
            _tosuManager.ApplySettings(
                s.LiveHudEnabled,
                s.AutoManageTosu,
                s.TosuExecutablePath,
                s.TelemetryEndpoint,
                s.TosuIngameOverlayEnabled,
                s);
            _telemetry.ForceReconnect();
        }
    }

    private void ScheduleTosuAutoRecoveryIfNeeded()
    {
        if (_isShuttingDown) return;
        var s = _settings.Current;
        if (!s.LiveHudEnabled || !s.AutoManageTosu || !_osuTracker.CurrentState.IsRunning)
            return;

        if (_tosuManager.IsAnyTosuRunning())
            return;

        // Rate-limit automatic recovery attempts to at most once every 15 seconds
        if ((DateTimeOffset.UtcNow - _lastTosuAutoRetryUtc).TotalSeconds < 15)
            return;

        _lastTosuAutoRetryUtc = DateTimeOffset.UtcNow;
        _ = Task.Delay(3000).ContinueWith(_ =>
        {
            if (_isShuttingDown) return;
            Dispatcher.BeginInvoke(() =>
            {
                if (_isShuttingDown) return;
                var latest = _settings.Current;
                if (latest.LiveHudEnabled && latest.AutoManageTosu &&
                    _osuTracker.CurrentState.IsRunning && !_tosuManager.IsAnyTosuRunning())
                {
                    _tosuManager.ApplySettings(
                        latest.LiveHudEnabled,
                        latest.AutoManageTosu,
                        latest.TosuExecutablePath,
                        latest.TelemetryEndpoint,
                        latest.TosuIngameOverlayEnabled,
                        latest);
                    _telemetry.ForceReconnect();
                }
            });
        }, TaskScheduler.Default);
    }

    private void OnDispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
    {
        LogDiagnosticError("DispatcherUnhandledException", e.Exception);
        // Prevent transient WPF/Win32 timing errors from killing the tray overlay
        e.Handled = true;
    }

    private static void LogDiagnosticError(string category, Exception ex)
    {
        try
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                AppDataFolderName);
            Directory.CreateDirectory(dir);
            var logPath = Path.Combine(dir, "error.log");
            var entry = $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}] {category}: {ex}{Environment.NewLine}{Environment.NewLine}";
            File.AppendAllText(logPath, entry);
        }
        catch
        {
            // Ignore logging failures
        }
    }

    private void CancelPendingTosuIdleStop()
    {
        if (_tosuIdleStopTimer is not null)
        {
            _tosuIdleStopTimer.Stop();
            _tosuIdleStopTimer = null;
        }
    }

    private void StartAutoExitWatchdog()
    {
        _autoExitWatchdogTimer?.Dispose();
        // Run on a dedicated ThreadPool Timer (independent of WPF DispatcherPriority.Background / WebView2 suspend / EcoQoS)
        _autoExitWatchdogTimer = new System.Threading.Timer(
            _ => EvaluateAutoExitWatchdog(),
            null,
            TimeSpan.FromSeconds(2),
            TimeSpan.FromSeconds(2));
    }

    private void EvaluateAutoExitWatchdog()
    {
        if (_isShuttingDown || Interlocked.Exchange(ref _watchdogBusy, 1) != 0)
            return;

        try
        {
            EvaluateAutoExitWatchdogCore();
        }
        catch (Exception ex)
        {
            LogLifecycle($"Watchdog EXCEPTION: {ex}");
        }
        finally
        {
            Volatile.Write(ref _watchdogBusy, 0);
        }
    }

    private void EvaluateAutoExitWatchdogCore()
    {
        if (_isShuttingDown)
            return;

        // Trust OS process list directly (zero OpenProcess) — never let a stale window handle keep the process alive.
        var osuAlive = IsAnyOsuProcessAlive();
        var now = DateTimeOffset.UtcNow;
        if (osuAlive)
        {
            _everSawOsuRunning = true;
            Interlocked.Exchange(ref _osuLastSeenAliveTicks, now.UtcTicks);
            return;
        }

        var lastSeenTicks = Interlocked.Read(ref _osuLastSeenAliveTicks);
        var sinceLastSeen = lastSeenTicks > 0
            ? (now - new DateTimeOffset(lastSeenTicks, TimeSpan.Zero))
            : TimeSpan.Zero;
        var sinceStart = now - new DateTimeOffset(Interlocked.Read(ref _appStartedTicks), TimeSpan.Zero);

        // Also ensure managed tosu stops if osu! process vanished without a clean window transition
        if (_everSawOsuRunning &&
            _settings.Current.OnlyRunTosuWithOsu &&
            _tosuManager.IsManagedRunning &&
            lastSeenTicks > 0 &&
            sinceLastSeen.TotalSeconds >= 5.0)
        {
            LogLifecycle("Watchdog stopping managed tosu.exe");
            _tosuManager.StopManaged();
            _ = Dispatcher.BeginInvoke(() => _bridge.BroadcastEvent("status:updated", _bridge.BuildStatusPayload()));
        }

        var autoExitEnabled = _autoExitSessionRequested || _settings.Current.AutoExitWithOsu;
        var standaloneVisible = _isStandaloneWindowVisible;

        var shouldExit = OsuLaunchAutomationService.ShouldAutoExitNow(
            autoExitEnabled: autoExitEnabled,
            launchedForOsuSession: _autoExitSessionRequested,
            osuCurrentlyAlive: false,
            everSawOsuAlive: _everSawOsuRunning,
            standaloneWindowVisible: standaloneVisible,
            timeSinceOsuLastSeen: sinceLastSeen,
            timeSinceAppStart: sinceStart);

        LogLifecycleThrottled(
            $"Watchdog: osuProcAlive=False everSaw={_everSawOsuRunning} " +
            $"autoExit={autoExitEnabled} standaloneVis={standaloneVisible} " +
            $"sinceLastSeen={sinceLastSeen.TotalSeconds:0.0}s sinceStart={sinceStart.TotalSeconds:0.0}s shouldExit={shouldExit}");

        if (shouldExit && Interlocked.Exchange(ref _watchdogExitScheduled, 1) == 0)
        {
            LogLifecycle("Watchdog triggering ShutdownApp()");
            // Arm an unconditional background failsafe BEFORE invoking UI thread, in case UI thread is stalled
            _ = Task.Delay(3500).ContinueWith(_ =>
            {
                LogLifecycle("Watchdog hard failsafe Environment.Exit(0)");
                SafeCleanup(() => _tosuManager.Dispose());
                SafeCleanup(() => _trayManager.Dispose());
                Environment.Exit(0);
            }, TaskScheduler.Default);

            try
            {
                Dispatcher.BeginInvoke(ShutdownApp);
            }
            catch
            {
                SafeCleanup(() => _tosuManager.Dispose());
                Environment.Exit(0);
            }
        }
    }

    private static bool IsAnyOsuProcessAlive()
    {
        try
        {
            // Zero OpenProcess calls — only reads OS process list by name
            var procs = Process.GetProcessesByName("osu!");
            var any = procs.Length > 0;
            foreach (var p in procs)
                p.Dispose();
            return any;
        }
        catch
        {
            return false;
        }
    }

    private void HandleOsuClosedTransition()
    {
        if (_isShuttingDown)
            return;

        // Grace period (5s) before stopping tosu so osu! updater/renderer restarts don't flicker tosu
        if (_settings.Current.OnlyRunTosuWithOsu && _tosuManager.IsManagedRunning)
        {
            _tosuIdleStopTimer?.Stop();
            _tosuIdleStopTimer = new System.Windows.Threading.DispatcherTimer(
                TimeSpan.FromSeconds(5),
                System.Windows.Threading.DispatcherPriority.Background,
                (_, _) =>
                {
                    _tosuIdleStopTimer?.Stop();
                    _tosuIdleStopTimer = null;
                    if (!_isShuttingDown && !_osuTracker.CurrentState.IsRunning && !IsAnyOsuProcessAlive() && _settings.Current.OnlyRunTosuWithOsu)
                    {
                        _tosuManager.StopManaged();
                        _bridge.BroadcastEvent("status:updated", _bridge.BuildStatusPayload());
                    }
                },
                Dispatcher);
            _tosuIdleStopTimer.Start();
        }
    }

    private static void LaunchOsuForSecondaryShortcutInvocation()
    {
        try
        {
            var settings = new SettingsService(appDataFolderName: AppDataFolderName, startupValueName: StartupValueName);
#if OSU_LAZER
            using ILocalLibraryService lib = new LazerRealmLibraryService();
#else
            using ILocalLibraryService lib = new LocalLibraryService();
#endif
            lib.Configure(settings.Current.OsuDirectory, settings.Current.LazerExecutablePath);
            OsuLaunchAutomationService.LaunchOsuProcess(lib.GetOsuExecutablePath());
        }
        catch
        {
            // Ignore secondary launch errors
        }
    }

    private void ShutdownApp()
    {
        if (_isShuttingDown)
            return;
        _isShuttingDown = true;
        LogLifecycle("ShutdownApp() entered");

        CancelPendingTosuIdleStop();
        if (_autoExitWatchdogTimer is not null)
        {
            _autoExitWatchdogTimer.Dispose();
            _autoExitWatchdogTimer = null;
        }

        SafeCleanup(() => _activateEvent?.Set());
        SafeCleanup(() => _activateEvent?.Dispose());

        SafeCleanup(() =>
        {
            _overlayWindow.AllowFinalClose();
            _overlayWindow.Close();
        });
        SafeCleanup(() => _floatingHandle.Close());
        SafeCleanup(() => _clipboardToast.Close());
        SafeCleanup(() => _liveHudWindow.Close());

        SafeCleanup(() => _trayManager.Dispose());
        SafeCleanup(() => _clipboardWatcher.Dispose());
        SafeCleanup(() => _hotkeyManager.Dispose());
        SafeCleanup(() => _osuTracker.Dispose());
        SafeCleanup(() => _downloads.Dispose());
        SafeCleanup(() => _library.Dispose());
        SafeCleanup(() => _mirrorApi.Dispose());
        SafeCleanup(() => _profileService.Dispose());
        SafeCleanup(() => _countryRanking.Dispose());
        SafeCleanup(() => _telemetry.Dispose());
        SafeCleanup(() => _tosuManager.Dispose());
        SafeCleanup(() => _tosuUpdater.Dispose());
        SafeCleanup(() => _singleInstanceMutex?.ReleaseMutex());
        SafeCleanup(() => _singleInstanceMutex?.Dispose());

        LogLifecycle("ShutdownApp() calling Shutdown(0)");
        Shutdown(0);

        // Failsafe: ensure suspended WebView2 COM / WinForms message hooks can never hold the process alive after Shutdown(0)
        _ = Task.Delay(1500).ContinueWith(_ =>
        {
            LogLifecycle("ShutdownApp() failsafe Environment.Exit(0)");
            Environment.Exit(0);
        }, TaskScheduler.Default);
    }

    private DateTimeOffset _lastLifecycleLogUtc = DateTimeOffset.MinValue;
    private string _lastLifecycleSummary = string.Empty;

    private static string LifecycleLogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        AppDataFolderName,
        "lifecycle.log");

    private static void ResetLifecycleLog(string firstLine)
    {
        try
        {
            var path = LifecycleLogPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, $"[{DateTimeOffset.Now:HH:mm:ss.fff}] {firstLine}{Environment.NewLine}");
        }
        catch { }
    }

    private static void LogLifecycle(string line)
    {
        try
        {
            File.AppendAllText(LifecycleLogPath, $"[{DateTimeOffset.Now:HH:mm:ss.fff}] {line}{Environment.NewLine}");
        }
        catch { }
    }

    private void LogLifecycleThrottled(string summary)
    {
        var now = DateTimeOffset.UtcNow;
        if (!string.Equals(summary, _lastLifecycleSummary, StringComparison.Ordinal) ||
            (now - _lastLifecycleLogUtc).TotalSeconds >= 10)
        {
            _lastLifecycleSummary = summary;
            _lastLifecycleLogUtc = now;
            LogLifecycle(summary);
        }
    }

    private static void SafeCleanup(Action action)
    {
        try
        {
            action();
        }
        catch
        {
            // Never let one component disposal error block clean process exit
        }
    }
}
