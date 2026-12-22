using System.Diagnostics;
using System.Windows.Threading;
using OsuBeatOverlay.Core.Native;

namespace OsuBeatOverlay.App.Native;

public sealed class OsuWindowTracker : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _pollTimer;
    private readonly Win32Interop.WinEventDelegate _eventCallback;
    private readonly List<IntPtr> _hooks = [];
    private readonly bool _targetLazer;

    private IntPtr _osuHwnd = IntPtr.Zero;
    private Win32Interop.RECT _lastValidBounds;
    private OsuWindowState _currentState = OsuWindowState.NotRunning;
    private int _refreshQueued;
    private bool _isRefreshing;
    private bool _disposed;

    public event Action<OsuWindowState>? StateChanged;
    public event Action<IntPtr>? ForegroundWindowChanged;

    public OsuWindowState CurrentState => _currentState;
    public IntPtr OsuWindowHandle => _osuHwnd;

    public OsuWindowTracker(Dispatcher dispatcher, bool targetLazer = false)
    {
        _dispatcher = dispatcher;
        _targetLazer = targetLazer;
        _eventCallback = OnWinEvent;

        _pollTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(500),
        };
        _pollTimer.Tick += (_, _) => RefreshState();
    }

    public void Start()
    {
        InstallGlobalHooks();
        RefreshState();
        _pollTimer.Start();
    }

    public void RestoreFocusToOsu()
    {
        if (_osuHwnd == IntPtr.Zero || !Win32Interop.IsWindow(_osuHwnd))
        {
            LocateOsuWindow();
        }

        if (_osuHwnd != IntPtr.Zero && Win32Interop.IsWindow(_osuHwnd))
        {
            Win32Interop.ForceForegroundWindow(_osuHwnd);
        }
    }

    public void ForceRefreshNow() => RefreshState();

    private void InstallGlobalHooks()
    {
        // Track foreground changes, minimize/restore, title changes (playing map detection), and window movement
        AddHook(Win32Interop.EVENT_SYSTEM_FOREGROUND, Win32Interop.EVENT_SYSTEM_FOREGROUND);
        AddHook(Win32Interop.EVENT_SYSTEM_MINIMIZESTART, Win32Interop.EVENT_SYSTEM_MINIMIZEEND);
        AddHook(Win32Interop.EVENT_OBJECT_LOCATIONCHANGE, Win32Interop.EVENT_OBJECT_NAMECHANGE);
    }

    private void AddHook(uint minEvent, uint maxEvent)
    {
        var hook = Win32Interop.SetWinEventHook(
            minEvent,
            maxEvent,
            IntPtr.Zero,
            _eventCallback,
            0,
            0,
            Win32Interop.WINEVENT_OUTOFCONTEXT | Win32Interop.WINEVENT_SKIPOWNPROCESS);

        if (hook != IntPtr.Zero)
            _hooks.Add(hook);
    }

    private void OnWinEvent(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        if (_disposed)
            return;

        if (eventType == Win32Interop.EVENT_SYSTEM_FOREGROUND)
        {
            // Never run state/UI callbacks synchronously inside WinEvent hook — doing so can re-enter
            // WPF Window.Show() mid-CreateSourceWindow and throw "root Visual of a VisualTarget cannot have a parent".
            var fgHwnd = hwnd;
            _dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                if (!_disposed)
                    ForegroundWindowChanged?.Invoke(fgHwnd);
            });
            QueueAsyncRefresh();
            return;
        }

        if (_osuHwnd != IntPtr.Zero && hwnd == _osuHwnd && idObject == 0)
        {
            QueueAsyncRefresh();
        }
    }

    private void QueueAsyncRefresh()
    {
        if (_disposed)
            return;

        if (Interlocked.Exchange(ref _refreshQueued, 1) == 0)
        {
            _dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                Volatile.Write(ref _refreshQueued, 0);
                if (!_disposed)
                    RefreshState();
            });
        }
    }

    private void RefreshState()
    {
        if (_disposed || _isRefreshing)
            return;

        _isRefreshing = true;
        try
        {
            RefreshStateCore();
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    private void RefreshStateCore()
    {
        if (_osuHwnd == IntPtr.Zero || !Win32Interop.IsWindow(_osuHwnd))
        {
            LocateOsuWindow();
        }

        if (_osuHwnd == IntPtr.Zero || !Win32Interop.IsWindow(_osuHwnd))
        {
            PublishIfChanged(OsuWindowState.NotRunning);
            return;
        }

        var visible = Win32Interop.IsWindowVisible(_osuHwnd);
        var minimized = Win32Interop.IsIconic(_osuHwnd);
        if (!visible && !minimized)
        {
            // Window may have been recreated during osu! startup/update
            LocateOsuWindow();
            if (_osuHwnd == IntPtr.Zero)
            {
                PublishIfChanged(OsuWindowState.NotRunning);
                return;
            }
        }

        var foregroundHwnd = Win32Interop.GetForegroundWindow();
        var isForeground = foregroundHwnd == _osuHwnd;
        var title = Win32Interop.GetWindowTitle(_osuHwnd);
        var isPlaying = OsuTitleParser.TryParsePlayingMap(title, out var playingTitle);

        var left = _lastValidBounds.Left;
        var top = _lastValidBounds.Top;
        var width = _lastValidBounds.Width;
        var height = _lastValidBounds.Height;
        if (!minimized && Win32Interop.TryGetAccurateWindowBounds(_osuHwnd, out var rect))
        {
            _lastValidBounds = rect;
            left = rect.Left;
            top = rect.Top;
            width = rect.Width;
            height = rect.Height;
        }

        var next = new OsuWindowState(
            IsRunning: true,
            IsForeground: isForeground,
            IsMinimized: minimized,
            IsPlayingMap: isPlaying,
            CurrentPlayingTitle: playingTitle,
            OsuExecutablePath: null,
            Left: left,
            Top: top,
            Width: width,
            Height: height);

        PublishIfChanged(next);
    }

    private void LocateOsuWindow()
    {
        _osuHwnd = IntPtr.Zero;

        try
        {
            // Zero OpenProcess handles opened to osu!.exe — only reads public window handle & title
            var procs = Process.GetProcessesByName("osu!");
            foreach (var proc in procs)
            {
                try
                {
                    var handle = proc.MainWindowHandle;
                    if (handle == IntPtr.Zero || !Win32Interop.IsWindow(handle))
                        continue;

                    // Pure public USER32 title & class check (zero OpenProcess):
                    // osu!lazer uses SDL2/osu-framework ("SDL_app") or title containing "lazer",
                    // whereas osu! stable uses WinForms ("WindowsForms10.*").
                    var title = Win32Interop.GetWindowTitle(handle);
                    var className = Win32Interop.GetWindowClassName(handle);
                    if (!IsMatchingOsuWindow(title, className, _targetLazer))
                        continue;

                    _osuHwnd = handle;
                    break;
                }
                finally
                {
                    proc.Dispose();
                }
            }
        }
        catch
        {
            // Process enumeration may throw transiently
        }
    }

    public static bool IsMatchingOsuWindow(string title, string className, bool targetLazer)
    {
        var isLazerWindow =
            title.Contains("lazer", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(className, "SDL_app", StringComparison.OrdinalIgnoreCase);

        return targetLazer ? isLazerWindow : !isLazerWindow;
    }

    private void PublishIfChanged(OsuWindowState next)
    {
        if (next == _currentState)
            return;

        _currentState = next;
        StateChanged?.Invoke(next);
    }

    public void Dispose()
    {
        _disposed = true;
        _pollTimer.Stop();
        foreach (var hook in _hooks)
        {
            Win32Interop.UnhookWinEvent(hook);
        }
        _hooks.Clear();
    }
}
