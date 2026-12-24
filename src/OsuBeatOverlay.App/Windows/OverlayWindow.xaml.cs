using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Core;
using OsuBeatOverlay.App.Native;
using OsuBeatOverlay.Core.Native;

namespace OsuBeatOverlay.App.Windows;

public partial class OverlayWindow : Window
{
    private const string VirtualHostName = "app.local";

    private bool _webViewInitialized;
    private bool _isInitializing;
    private bool _isWebViewSuspended;
    private CancellationTokenSource? _suspendCts;
    private bool _standaloneMode;
    private bool _allowClose;
    private bool _isDialogOpen;
    private bool _isShowing;
    private bool _osuMinimizedOnFullscreenSwitch;
    private DateTimeOffset _openedAtUtc = DateTimeOffset.MinValue;
    private readonly List<string> _queuedOutboundMessages = [];

    public event Action<string>? WebMessageReceived;
    public event Action? OverlayHidden;

    public bool IsStandaloneMode => _standaloneMode;
    public bool IsOverlayVisible => Visibility == Visibility.Visible && IsVisible;
    public bool WasExclusiveFullscreenSwitch => _osuMinimizedOnFullscreenSwitch;
    public IntPtr Handle => new WindowInteropHelper(this).Handle;

    public OverlayWindow()
    {
        Environment.SetEnvironmentVariable("WEBVIEW2_DEFAULT_BACKGROUND_COLOR", "0");
        InitializeComponent();
        Closing += OnWindowClosing;
        Deactivated += OnWindowDeactivated;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (PresentationSource.FromVisual(this) is HwndSource hwndSource)
        {
            if (hwndSource.CompositionTarget is not null)
                hwndSource.CompositionTarget.BackgroundColor = System.Windows.Media.Colors.Transparent;

            Win32Interop.ExtendDwmTransparency(hwndSource.Handle);
        }
    }

    public void SetDialogOpen(bool open) => _isDialogOpen = open;

    public void AllowFinalClose() => _allowClose = true;

    public void MarkExclusiveFullscreenSwitch()
    {
        if (!_standaloneMode && IsOverlayVisible)
        {
            _osuMinimizedOnFullscreenSwitch = true;
            // Re-assert foreground on our overlay in case osu!'s fullscreen minimize shifted focus to desktop
            Dispatcher.BeginInvoke(() =>
            {
                if (IsOverlayVisible)
                {
                    Win32Interop.ForceForegroundWindow(Handle);
                    Activate();
                    WebView.Focus();
                }
            }, System.Windows.Threading.DispatcherPriority.Input);
        }
    }

    public async Task EnsureInitializedAsync()
    {
        if (_webViewInitialized || _isInitializing)
            return;

        _isInitializing = true;
        try
        {
            Environment.SetEnvironmentVariable("WEBVIEW2_DEFAULT_BACKGROUND_COLOR", "0");

#if OSU_LAZER
            const string appLocalFolder = "OsuBeatOverlay-Lazer";
#else
            const string appLocalFolder = "OsuBeatOverlay";
#endif
            var userDataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                appLocalFolder,
                "WebView2");
            Directory.CreateDirectory(userDataDir);

            var env = await CoreWebView2Environment.CreateAsync(null, userDataDir);
            await WebView.EnsureCoreWebView2Async(env);

            WebView.DefaultBackgroundColor = Color.Transparent;

            var core = WebView.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OSU_OVERLAY_DEV_URL"));
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.IsBuiltInErrorPageEnabled = true;

            core.WebMessageReceived += (_, e) =>
            {
                var json = e.WebMessageAsJson;
                if (!string.IsNullOrWhiteSpace(json))
                    WebMessageReceived?.Invoke(json);
            };

            var devUrl = Environment.GetEnvironmentVariable("OSU_OVERLAY_DEV_URL");
            if (!string.IsNullOrWhiteSpace(devUrl))
            {
                core.Navigate(devUrl);
            }
            else
            {
                var wwwroot = ResolveWwwRootPath();
                if (wwwroot is not null)
                {
                    core.SetVirtualHostNameToFolderMapping(
                        VirtualHostName,
                        wwwroot,
                        CoreWebView2HostResourceAccessKind.Allow);
                    core.Navigate($"https://{VirtualHostName}/index.html");
                }
                else
                {
                    ShowFallback(
                        "Chưa tìm thấy giao diện web (wwwroot)",
                        "Hãy chạy lệnh build frontend (npm run build trong src/frontend) hoặc chạy scripts/publish.ps1 để tạo giao diện.");
                }
            }

            _webViewInitialized = true;
            FallbackPanel.Visibility = Visibility.Collapsed;

            foreach (var msg in _queuedOutboundMessages)
            {
                core.PostWebMessageAsJson(msg);
            }
            _queuedOutboundMessages.Clear();
        }
        catch (Exception ex)
        {
            ShowFallback(
                "Không thể khởi tạo WebView2 Runtime",
                $"Hãy đảm bảo máy Windows đã cài Microsoft Edge WebView2 Runtime.\nChi tiết: {ex.Message}");
        }
        finally
        {
            _isInitializing = false;
        }
    }

    public void PostJsonMessage(string json, bool skipIfHidden = false)
    {
        if (skipIfHidden && !IsVisible)
            return;

        Dispatcher.InvokeAsync(() =>
        {
            if (skipIfHidden && (!IsVisible || _isWebViewSuspended))
                return;

            if (_webViewInitialized && WebView.CoreWebView2 is not null)
            {
                WebView.CoreWebView2.PostWebMessageAsJson(json);
            }
            else if (!skipIfHidden)
            {
                if (_queuedOutboundMessages.Count < 30)
                    _queuedOutboundMessages.Add(json);
            }
        });
    }

    private void ResumeWebViewIfSuspended()
    {
        _suspendCts?.Cancel();
        _suspendCts?.Dispose();
        _suspendCts = null;

        if (WebView.Visibility != Visibility.Visible)
            WebView.Visibility = Visibility.Visible;

        if (_isWebViewSuspended && _webViewInitialized && WebView.CoreWebView2 is not null)
        {
            try
            {
                WebView.CoreWebView2.Resume();
            }
            catch
            {
                // Ignore if already resumed
            }
            _isWebViewSuspended = false;
        }
    }

    private void ScheduleWebViewSuspend()
    {
        _suspendCts?.Cancel();
        _suspendCts?.Dispose();
        var cts = new CancellationTokenSource();
        _suspendCts = cts;

        _ = Task.Delay(2000, cts.Token).ContinueWith(_ =>
        {
            if (cts.IsCancellationRequested)
                return;

            Dispatcher.BeginInvoke(async () =>
            {
                if (cts.IsCancellationRequested || IsVisible || !_webViewInitialized || WebView.CoreWebView2 is null || _isWebViewSuspended)
                    return;

                try
                {
                    // WebView2 requires Hidden/Collapsed visibility for TrySuspendAsync to freeze Chromium CPU/GPU to 0%
                    WebView.Visibility = Visibility.Hidden;
                    var ok = await WebView.CoreWebView2.TrySuspendAsync();
                    if (!IsVisible && !cts.IsCancellationRequested)
                    {
                        _isWebViewSuspended = ok;
                    }
                    else
                    {
                        WebView.Visibility = Visibility.Visible;
                        if (ok) WebView.CoreWebView2.Resume();
                    }
                }
                catch
                {
                    WebView.Visibility = Visibility.Visible;
                }
            });
        }, TaskScheduler.Default);
    }

    public async Task ShowAttachedToOsuAsync(OsuWindowState osuState)
    {
        _standaloneMode = false;
        _osuMinimizedOnFullscreenSwitch = false;
        _openedAtUtc = DateTimeOffset.UtcNow;

        ResumeWebViewIfSuspended();
        ShowInTaskbar = false;
        Topmost = true;

        if (!IsVisible)
        {
            if (_isShowing) return;
            _isShowing = true;
            try
            {
                Show();
            }
            finally
            {
                _isShowing = false;
            }
        }

        var hwnd = Handle;
        Win32Interop.ApplyExtendedStyle(hwnd, Win32Interop.WS_EX_TOOLWINDOW);
        Win32Interop.ExtendDwmTransparency(hwnd);

        // Position over osu! window (using last known bounds or primary screen if osu! was already minimized)
        if (osuState.Width >= 200 && osuState.Height >= 200)
        {
            Win32Interop.SetWindowPos(
                hwnd,
                Win32Interop.HWND_TOPMOST,
                osuState.Left,
                osuState.Top,
                osuState.Width,
                osuState.Height,
                Win32Interop.SWP_SHOWWINDOW);
        }
        else
        {
            var screen = System.Windows.Forms.Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
            Win32Interop.SetWindowPos(
                hwnd,
                Win32Interop.HWND_TOPMOST,
                screen.Left,
                screen.Top,
                screen.Width,
                screen.Height,
                Win32Interop.SWP_SHOWWINDOW);
        }

        await EnsureInitializedAsync();

        // Reliably transfer Win32 foreground focus from osu! so Raw Input / mouse capture releases cleanly
        Win32Interop.ForceForegroundWindow(hwnd);
        Activate();
        WebView.Focus();
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (IsOverlayVisible)
            {
                Win32Interop.ForceForegroundWindow(hwnd);
                Activate();
                WebView.Focus();
            }
        }, System.Windows.Threading.DispatcherPriority.Input);

        // Extra settle pass after Windows completes Exclusive Fullscreen display-mode switch
        _ = Task.Delay(220).ContinueWith(_ =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (IsOverlayVisible && _osuMinimizedOnFullscreenSwitch)
                {
                    Win32Interop.ForceForegroundWindow(hwnd);
                    Activate();
                    WebView.Focus();
                }
            }, System.Windows.Threading.DispatcherPriority.Input);
        });
    }

    public async Task ShowStandaloneAsync()
    {
        _standaloneMode = true;
        _osuMinimizedOnFullscreenSwitch = false;
        _openedAtUtc = DateTimeOffset.UtcNow;

        ResumeWebViewIfSuspended();
        ShowInTaskbar = true;
        Topmost = false;

        var workArea = SystemParameters.WorkArea;
        var targetW = Math.Min(1260, Math.Max(920, workArea.Width - 64));
        var targetH = Math.Min(820, Math.Max(620, workArea.Height - 64));
        Width = targetW;
        Height = targetH;
        Left = workArea.Left + (workArea.Width - targetW) / 2;
        Top = workArea.Top + (workArea.Height - targetH) / 2;

        if (!IsVisible)
        {
            if (_isShowing) return;
            _isShowing = true;
            try
            {
                Show();
            }
            finally
            {
                _isShowing = false;
            }
        }

        var hwnd = Handle;
        Win32Interop.ApplyExtendedStyle(hwnd, 0, Win32Interop.WS_EX_TOOLWINDOW);
        Win32Interop.ExtendDwmTransparency(hwnd);
        Win32Interop.SetWindowPos(
            hwnd,
            Win32Interop.HWND_NOTOPMOST,
            0, 0, 0, 0,
            Win32Interop.SWP_SHOWWINDOW | Win32Interop.SWP_NOMOVE | Win32Interop.SWP_NOSIZE);

        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;

        await EnsureInitializedAsync();
        Win32Interop.ForceForegroundWindow(hwnd);
        Activate();
        WebView.Focus();
    }

    public void SyncBoundsToOsu(OsuWindowState osuState)
    {
        if (_standaloneMode || !IsVisible || !osuState.IsRunning || osuState.IsMinimized)
            return;

        if (osuState.Width < 200 || osuState.Height < 200)
            return;

        var hwnd = Handle;
        if (hwnd == IntPtr.Zero)
            return;

        Win32Interop.SetWindowPos(
            hwnd,
            Win32Interop.HWND_TOPMOST,
            osuState.Left,
            osuState.Top,
            osuState.Width,
            osuState.Height,
            Win32Interop.SWP_NOACTIVATE | Win32Interop.SWP_SHOWWINDOW);
    }

    public void HideOverlay()
    {
        if (IsVisible)
        {
            _osuMinimizedOnFullscreenSwitch = false;
            Hide();
            OverlayHidden?.Invoke();
            ScheduleWebViewSuspend();
        }
    }

    public void StartStandaloneDrag()
    {
        if (!_standaloneMode)
            return;

        try
        {
            DragMove();
        }
        catch
        {
            // Mouse button may already be released
        }
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (_standaloneMode || _isDialogOpen || !IsVisible)
            return;

        // Grace window right after opening (especially during Exclusive Fullscreen transition)
        if ((DateTimeOffset.UtcNow - _openedAtUtc).TotalMilliseconds < 700)
            return;

        Dispatcher.BeginInvoke(() =>
        {
            if (_standaloneMode || _isDialogOpen || !IsVisible)
                return;

            if ((DateTimeOffset.UtcNow - _openedAtUtc).TotalMilliseconds < 700)
                return;

            var fg = Win32Interop.GetForegroundWindow();
            if (fg == IntPtr.Zero || Win32Interop.IsSameAppOrWebViewWindow(fg, Handle))
                return;

            // Keep overlay open if osu! minimized due to Exclusive Fullscreen switch and focus fell to desktop/tray
            if (_osuMinimizedOnFullscreenSwitch)
            {
                var fgTitle = Win32Interop.GetWindowTitle(fg);
                if (string.IsNullOrWhiteSpace(fgTitle) || fgTitle == "Program Manager")
                    return;
            }

            HideOverlay();
        }, System.Windows.Threading.DispatcherPriority.Background);
    }

    private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            HideOverlay();
            return;
        }

        // Explicitly tear down WebView2 child processes (msedgewebview2.exe) on final shutdown
        try
        {
            _suspendCts?.Cancel();
            WebView?.Dispose();
        }
        catch
        {
            // Ignore teardown errors during shutdown
        }
    }

    private void ShowFallback(string title, string message)
    {
        FallbackTitle.Text = title;
        FallbackMessage.Text = message;
        FallbackPanel.Visibility = Visibility.Visible;
    }

    private static string? ResolveWwwRootPath()
    {
        var baseDir = AppContext.BaseDirectory;
        var candidates = new[]
        {
            Path.Combine(baseDir, "wwwroot"),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "wwwroot")),
        };

        foreach (var dir in candidates)
        {
            if (File.Exists(Path.Combine(dir, "index.html")))
                return dir;
        }

        return null;
    }
}
