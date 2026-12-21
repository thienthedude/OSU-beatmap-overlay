using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using OsuBeatOverlay.App.Native;
using OsuBeatOverlay.Core.Native;

namespace OsuBeatOverlay.App.Windows;

public partial class FloatingHandleWindow : Window
{
    private bool _isLeft;
    private int _cachedHue = -1;
    private bool _isShowing;

    public event Action? Clicked;

    public FloatingHandleWindow()
    {
        InitializeComponent();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        Win32Interop.ApplyExtendedStyle(hwnd, Win32Interop.WS_EX_TOOLWINDOW | Win32Interop.WS_EX_NOACTIVATE);
    }

    public void UpdateVisuals(OsuWindowState osuState, bool enabled, bool overlayOpen, string side, string hotkey, int accentHue = 333)
    {
        var shouldShow =
            enabled &&
            !overlayOpen &&
            osuState.IsRunning &&
            osuState.IsForeground &&
            !osuState.IsMinimized &&
            !osuState.IsPlayingMap &&
            osuState.Width >= 400 &&
            osuState.Height >= 300;

        if (!shouldShow)
        {
            if (IsVisible)
                Hide();
            return;
        }

        _isLeft = string.Equals(side, "left", StringComparison.OrdinalIgnoreCase);
        HandlePill.CornerRadius = _isLeft ? new CornerRadius(0, 12, 12, 0) : new CornerRadius(12, 0, 0, 12);
        GripBar.HorizontalAlignment = _isLeft ? System.Windows.HorizontalAlignment.Left : System.Windows.HorizontalAlignment.Right;
        GripBar.Margin = _isLeft ? new Thickness(3, 0, 0, 0) : new Thickness(0, 0, 3, 0);
        HandlePill.ToolTip = $"OsuBeatOverlay ({hotkey})";
        HotkeyHintText.Text = CompactHotkeyLabel(hotkey);

        SyncAccentHue(accentHue);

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

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
            return;

        var dpi = Win32Interop.GetDpiForWindow(hwnd);
        var scale = dpi > 0 ? dpi / 96.0 : 1.0;
        var pxW = (int)Math.Round(Width * scale);
        var pxH = (int)Math.Round(Height * scale);

        var x = _isLeft ? osuState.Left : osuState.Left + osuState.Width - pxW;
        var y = osuState.Top + (osuState.Height - pxH) / 2;

        Win32Interop.SetWindowPos(
            hwnd,
            Win32Interop.HWND_TOPMOST,
            x,
            y,
            pxW,
            pxH,
            Win32Interop.SWP_NOACTIVATE | Win32Interop.SWP_SHOWWINDOW);
    }

    public void EnsureAboveOsu(IntPtr osuHwnd = default)
    {
        if (!IsVisible)
            return;

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
            return;

        if (osuHwnd == IntPtr.Zero || Win32Interop.IsWindowBehind(hwnd, osuHwnd))
        {
            Win32Interop.SetWindowPos(
                hwnd,
                Win32Interop.HWND_TOPMOST,
                0,
                0,
                0,
                0,
                Win32Interop.SWP_NOMOVE | Win32Interop.SWP_NOSIZE | Win32Interop.SWP_NOACTIVATE | Win32Interop.SWP_SHOWWINDOW);
        }
    }

    private void SyncAccentHue(int hue)
    {
        if (_cachedHue == hue) return;
        _cachedHue = hue;
        var accent = LiveHudWindow.HslToColor(hue, 0.85, 0.64);
        var bg = LiveHudWindow.HslToColor(hue, 0.16, 0.10);

        HandlePill.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xE8, bg.R, bg.G, bg.B));
        HandlePill.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xB8, accent.R, accent.G, accent.B));
        GripBar.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x98, accent.R, accent.G, accent.B));
        RingEllipse.Stroke = new SolidColorBrush(accent);
        RingEllipse.Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0x32, accent.R, accent.G, accent.B));
    }

    private static string CompactHotkeyLabel(string hotkey)
    {
        if (string.IsNullOrWhiteSpace(hotkey)) return "MAPS";
        var cleaned = hotkey.Trim();
        return cleaned.Length <= 6 ? cleaned : cleaned.Replace("Ctrl+", "C+").Replace("Shift+", "S+").Replace("Alt+", "A+");
    }

    private void OnPillClicked(object sender, MouseButtonEventArgs e)
    {
        Clicked?.Invoke();
    }

    private void OnPillMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        AnimateHover(1.0, _isLeft ? 3.0 : -3.0, 140);
    }

    private void OnPillMouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        AnimateHover(0.48, 0.0, 180);
    }

    private void AnimateHover(double targetOpacity, double targetShiftX, int durationMs)
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        HandlePill.BeginAnimation(OpacityProperty, new DoubleAnimation(targetOpacity, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = ease });
        PillShift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(targetShiftX, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = ease });
    }
}
