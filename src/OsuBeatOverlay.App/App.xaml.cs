using System.Diagnostics;
using System.IO;
using System.Windows;
using OsuBeatOverlay.App.Native;
using OsuBeatOverlay.App.Services;
using OsuBeatOverlay.App.Windows;
using OsuBeatOverlay.Core.Models;
using OsuBeatOverlay.Core.Native;
using OsuBeatOverlay.Core.Services;

namespace OsuBeatOverlay.App;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;

    private SettingsService _settings = null!;
    private LocalLibraryService _library = null!;
    private MirrorApiService _mirrorApi = null!;
    private OsuImportService _importService = null!;
    private DownloadManagerService _downloads = null!;
    private OsuProfileService _profileService = null!;
    private LocalRecentPlaysService _recentPlays = null!;
    private LiveTelemetryService _telemetry = null!;
    private TosuProcessManager _tosuManager = null!;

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

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, @"Global\OsuBeatOverlay_SingleInstance_v1", out var isNewInstance);
        if (!isNewInstance)
        {
            Shutdown();
            return;
        }

        // Core services
        _settings = new SettingsService();
        _library = new LocalLibraryService();
        _mirrorApi = new MirrorApiService();
        _importService = new OsuImportService(_settings, _library);
        _downloads = new DownloadManagerService(_settings, _importService);
        _profileService = new OsuProfileService();
        _recentPlays = new LocalRecentPlaysService();
        _telemetry = new LiveTelemetryService();
        _tosuManager = new TosuProcessManager();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => _tosuManager.Dispose();

        _library.Configure(_settings.Current.OsuDirectory);

        // Windows & native managers
        _overlayWindow = new OverlayWindow();
        _floatingHandle = new FloatingHandleWindow();
        _clipboardToast = new ClipboardToastWindow();
        _liveHudWindow = new LiveHudWindow();
        _osuTracker = new OsuWindowTracker(Dispatcher);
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
            getOsuState: () => _osuTracker.CurrentState,
            getStandaloneMode: () => _overlayWindow.IsStandaloneMode,
            getHotkeyError: () => _hotkeyManager.LastError,
            closeOverlayAction: () => Dispatcher.InvokeAsync(CloseOverlayAndRestoreFocus),
            dragWindowAction: () => Dispatcher.InvokeAsync(() => _overlayWindow.StartStandaloneDrag()),
            setDialogOpenAction: open => Dispatcher.Invoke(() => _overlayWindow.SetDialogOpen(open)),
            applyHostSettingsAction: s => Dispatcher.InvokeAsync(() => ApplyHostSettings(s)),
            postJsonToWebView: json => _overlayWindow.PostJsonMessage(json));

        WireEvents();
        ApplyHostSettings(_settings.Current);
        _osuTracker.Start();

        var startMinimized = e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
        if (startMinimized)
        {
            _trayManager.ShowStartupBalloon(_settings.Current.Language, _settings.Current.Hotkey);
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
            _bridge.BroadcastEvent("overlay:closed", null);
            RefreshFloatingHandle();
            RefreshLiveHud();
        };

        _floatingHandle.Clicked += () => _ = OpenOverlayAsync();

        _hotkeyManager.HotkeyPressed += () => Dispatcher.InvokeAsync(OnGlobalHotkeyPressed);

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
            _bridge.BroadcastEvent("status:updated", _bridge.BuildStatusPayload());
        };

        _telemetry.TelemetryUpdated += data => Dispatcher.BeginInvoke(() =>
        {
            RefreshLiveHud();
            if (_lastReportedOsuFullscreen != data.OsuFullscreen)
            {
                _lastReportedOsuFullscreen = data.OsuFullscreen;
                _bridge.BroadcastEvent("status:updated", _bridge.BuildStatusPayload());
            }
        });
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
        _library.Configure(s.OsuDirectory);
        _clipboardWatcher.Enabled = !string.Equals(s.ClipboardMode, "Off", StringComparison.OrdinalIgnoreCase);
        _tosuManager.ApplySettings(
            s.LiveHudEnabled,
            s.AutoManageTosu,
            s.TosuExecutablePath,
            s.TelemetryEndpoint,
            s.TosuIngameOverlayEnabled,
            s);
        _telemetry.Configure(s.LiveHudEnabled, s.TelemetryEndpoint);
        _trayManager.UpdateLanguage(s.Language, s.Hotkey);
        RefreshFloatingHandle();
        RefreshLiveHud();
        _bridge.BroadcastEvent("settings:updated", s);
        _bridge.BroadcastEvent("status:updated", _bridge.BuildStatusPayload());
    }

    private void RefreshLiveHud()
    {
        _liveHudWindow.UpdateHud(
            _osuTracker.CurrentState,
            _telemetry.Latest,
            _settings.Current,
            _overlayWindow.IsOverlayVisible);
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
        await _overlayWindow.ShowAttachedToOsuAsync(osuState);
        _bridge.BroadcastEvent("status:updated", _bridge.BuildStatusPayload());
        _bridge.BroadcastEvent("overlay:opened", new { inspectBeatmap });
    }

    private async Task OpenStandaloneAsync(BeatmapsetItem? inspectBeatmap = null)
    {
        await _overlayWindow.ShowStandaloneAsync();
        _bridge.BroadcastEvent("status:updated", _bridge.BuildStatusPayload());
        _bridge.BroadcastEvent("overlay:opened", new { inspectBeatmap });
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
        _overlayWindow.HideOverlay();
        if (wasAttached)
        {
            _osuTracker.RestoreFocusToOsu();
        }
        RefreshFloatingHandle();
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

    private void ShutdownApp()
    {
        _overlayWindow.AllowFinalClose();
        _overlayWindow.Close();
        _floatingHandle.Close();
        _clipboardToast.Close();
        _liveHudWindow.Close();

        _trayManager.Dispose();
        _clipboardWatcher.Dispose();
        _hotkeyManager.Dispose();
        _osuTracker.Dispose();
        _downloads.Dispose();
        _library.Dispose();
        _mirrorApi.Dispose();
        _profileService.Dispose();
        _telemetry.Dispose();
        _tosuManager.Dispose();
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();

        Shutdown();
    }
}
