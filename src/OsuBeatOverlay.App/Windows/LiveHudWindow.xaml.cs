using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using OsuBeatOverlay.App.Native;
using OsuBeatOverlay.Core.Models;
using OsuBeatOverlay.Core.Native;

namespace OsuBeatOverlay.App.Windows;

public partial class LiveHudWindow : Window
{
    private static readonly SolidColorBrush BrushGold = Freeze(System.Windows.Media.Color.FromRgb(0xFA, 0xCC, 0x15));
    private static readonly SolidColorBrush BrushCyan = Freeze(System.Windows.Media.Color.FromRgb(0x60, 0xD5, 0xFF));
    private static readonly SolidColorBrush BrushEmerald = Freeze(System.Windows.Media.Color.FromRgb(0x4A, 0xDE, 0x80));
    private static readonly SolidColorBrush BrushAmber = Freeze(System.Windows.Media.Color.FromRgb(0xFB, 0xBF, 0x24));
    private static readonly SolidColorBrush BrushZinc = Freeze(System.Windows.Media.Color.FromRgb(0xA1, 0xA1, 0xAA));
    private static readonly SolidColorBrush BrushDarkText = Freeze(System.Windows.Media.Color.FromRgb(0x16, 0x0E, 0x14));
    private static readonly SolidColorBrush BrushWhiteText = Freeze(Colors.White);
    private static readonly SolidColorBrush BrushGoldText = Freeze(System.Windows.Media.Color.FromRgb(0xFF, 0xD9, 0x66));
    private static readonly SolidColorBrush BrushStarGoldBorder = Freeze(System.Windows.Media.Color.FromArgb(0x99, 0xFF, 0xD9, 0x66));
    private static readonly SolidColorBrush BrushStarSubtleBorder = Freeze(System.Windows.Media.Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));

    private int _cachedAccentHue = -1;
    private SolidColorBrush _accentBrush = Freeze(System.Windows.Media.Color.FromRgb(0xFF, 0x66, 0xAB));
    private SolidColorBrush _accentBorderBrush = Freeze(System.Windows.Media.Color.FromArgb(0x88, 0xFF, 0x66, 0xAB));

    private int _lastPosX = int.MinValue;
    private int _lastPosY = int.MinValue;
    private int _lastPosW = -1;
    private int _lastPosH = -1;
    private OsuWindowState _lastOsuState = OsuWindowState.NotRunning;
    private string _lastPosition = "BottomRight";
    private string _lastMonitorMode = "OsuMonitor";
    private IntPtr _lastOsuHwnd = IntPtr.Zero;

    public LiveHudWindow()
    {
        InitializeComponent();
        SizeChanged += (_, _) =>
        {
            if (IsVisible && _lastOsuState.IsRunning)
                PositionOverOsuIfChanged(_lastOsuState, _lastPosition, _lastMonitorMode, _lastOsuHwnd);
        };
    }

    public void EnsureAboveOsu(IntPtr osuHwnd = default)
    {
        if (!IsVisible)
            return;

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
            return;

        var checkHwnd = osuHwnd != IntPtr.Zero ? osuHwnd : _lastOsuHwnd;
        if (checkHwnd == IntPtr.Zero || Win32Interop.IsWindowBehind(hwnd, checkHwnd))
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

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        // 100% click-through, non-activating, hidden from Alt-Tab
        Win32Interop.ApplyExtendedStyle(
            hwnd,
            Win32Interop.WS_EX_TOOLWINDOW | Win32Interop.WS_EX_NOACTIVATE | Win32Interop.WS_EX_TRANSPARENT);
    }

    public void UpdateHud(
        OsuWindowState osuState,
        LiveGameplayTelemetry telemetry,
        AppSettings settings,
        bool overlayOpen,
        IntPtr osuHwnd = default)
    {
        var anySectionVisible = settings.LiveHudShowPp || settings.LiveHudShowHits;
        var gameplayMatches = telemetry.IsPlayingOrResults || settings.LiveHudShowInMenu;
        var hasSecondaryMonitor = System.Windows.Forms.Screen.AllScreens.Length > 1;
        var useSecondaryMonitor =
            string.Equals(settings.LiveHudMonitor, "SecondaryMonitor", StringComparison.OrdinalIgnoreCase) &&
            hasSecondaryMonitor;

        // When user opted into tosu's own In-Game Overlay for Exclusive Fullscreen on the osu! monitor,
        // hide our external WPF HUD behind fullscreen to avoid redundant DWM compositing.
        var delegatedToIngameFullscreen =
            !useSecondaryMonitor &&
            telemetry.OsuFullscreen &&
            settings.TosuIngameOverlayEnabled;

        var windowContextReady = useSecondaryMonitor
            ? (osuState.IsRunning && !osuState.IsMinimized)
            : (!overlayOpen &&
               osuState.IsRunning &&
               osuState.IsForeground &&
               !osuState.IsMinimized &&
               osuState.Width >= 400 &&
               osuState.Height >= 300);

        var shouldShow =
            settings.LiveHudEnabled &&
            anySectionVisible &&
            !delegatedToIngameFullscreen &&
            telemetry.Connected &&
            gameplayMatches &&
            windowContextReady;

        if (!shouldShow)
        {
            if (IsVisible)
                Hide();
            return;
        }

        EnsureAccentBrushes(settings.AccentHue);
        Opacity = Math.Clamp(settings.LiveHudOpacity, 0.35, 1.0);

        // Top meta row: Star Rating + Key Count + Mods + Acc/UR
        var stars = telemetry.IsPlayingOrResults
            ? (telemetry.LiveStars > 0 ? telemetry.LiveStars : telemetry.TotalStars)
            : telemetry.TotalStars;

        if (stars > 0)
        {
            StarBadge.Visibility = Visibility.Visible;
            StarBadgeText.Text = $"★ {stars:0.00}";
            var (bgColor, isGoldLabel) = GetStarSpectrumColor(stars);
            StarBadge.Background = Freeze(bgColor);
            StarBadgeText.Foreground = isGoldLabel ? BrushGoldText : (stars >= 6.0 ? BrushWhiteText : BrushDarkText);
            StarBadge.BorderBrush = isGoldLabel ? BrushStarGoldBorder : BrushStarSubtleBorder;
        }
        else
        {
            StarBadge.Visibility = Visibility.Collapsed;
        }

        if (telemetry.ModeInt == 3 && telemetry.KeyCount is >= 1 and <= 18)
        {
            KeyCountBadge.Visibility = Visibility.Visible;
            KeyCountText.Text = $"{telemetry.KeyCount}K";
        }
        else
        {
            KeyCountBadge.Visibility = Visibility.Collapsed;
        }

        if (!string.IsNullOrWhiteSpace(telemetry.ActiveMods))
        {
            ModsBadge.Visibility = Visibility.Visible;
            ModsText.Text = $"+{telemetry.ActiveMods}";
        }
        else
        {
            ModsBadge.Visibility = Visibility.Collapsed;
        }

        if (telemetry.IsPlayingOrResults && telemetry.Accuracy > 0)
        {
            AccUrText.Text = telemetry.UnstableRate > 0
                ? $"{telemetry.Accuracy:0.00}% · {Math.Round(telemetry.UnstableRate)} UR"
                : $"{telemetry.Accuracy:0.00}%";
        }
        else
        {
            AccUrText.Text = string.Empty;
        }

        MetaTopRow.Visibility =
            (StarBadge.Visibility == Visibility.Visible ||
             KeyCountBadge.Visibility == Visibility.Visible ||
             ModsBadge.Visibility == Visibility.Visible ||
             !string.IsNullOrEmpty(AccUrText.Text))
                ? Visibility.Visible
                : Visibility.Collapsed;

        // Toggle PP vs Hits panels
        PpPanel.Visibility = settings.LiveHudShowPp ? Visibility.Visible : Visibility.Collapsed;
        HitsPanel.Visibility = settings.LiveHudShowHits ? Visibility.Visible : Visibility.Collapsed;
        DividerBar.Visibility = (settings.LiveHudShowPp && settings.LiveHudShowHits) ? Visibility.Visible : Visibility.Collapsed;
        PpPanel.Margin = settings.LiveHudShowHits ? new Thickness(0, 0, 14, 0) : new Thickness(0);

        // Populate PP + Total SS PP + 2px progress bar
        if (settings.LiveHudShowPp)
        {
            var displayPp = telemetry.IsPlayingOrResults ? telemetry.CurrentPp : telemetry.SsPp;
            PpValueText.Text = Math.Round(displayPp).ToString("0");

            if (telemetry.SsPp > 0)
            {
                SsTotalText.Visibility = Visibility.Visible;
                SsTotalText.Text = $" / {Math.Round(telemetry.SsPp)}";
                var ratio = Math.Clamp(displayPp / telemetry.SsPp, 0.0, 1.0);
                PpProgressFill.Width = Math.Round(ratio * 106.0, 1);
            }
            else
            {
                SsTotalText.Visibility = Visibility.Collapsed;
                PpProgressFill.Width = 0;
            }

            var showFc = telemetry.IsPlayingOrResults &&
                         telemetry.FcPp > 0 &&
                         (telemetry.CountMiss > 0 || telemetry.SliderBreaks > 0 || telemetry.FcPp - telemetry.CurrentPp >= 2);

            if (showFc)
            {
                FcBadge.Visibility = Visibility.Visible;
                FcText.Text = $"FC {Math.Round(telemetry.FcPp)}pp";
                PpSubText.Visibility = Visibility.Collapsed;
            }
            else
            {
                FcBadge.Visibility = Visibility.Collapsed;
                PpSubText.Visibility = Visibility.Visible;
                PpSubText.Text = telemetry.SsPp > 0
                    ? $"SS {Math.Round(telemetry.SsPp)} pp"
                    : $"{telemetry.Accuracy:0.00}%";
            }
        }

        // Populate mode-aware Hit Counters
        if (settings.LiveHudShowHits)
        {
            var isMania = telemetry.ModeInt == 3;
            var isTaiko = telemetry.ModeInt == 1;

            GekiColumn.Visibility = isMania ? Visibility.Visible : Visibility.Collapsed;
            KatuColumn.Visibility = isMania ? Visibility.Visible : Visibility.Collapsed;
            MehColumn.Visibility = isTaiko ? Visibility.Collapsed : Visibility.Visible;
            SbColumn.Visibility = (!isMania && !isTaiko && telemetry.SliderBreaks > 0) ? Visibility.Visible : Visibility.Collapsed;
            SbCountText.Text = telemetry.SliderBreaks.ToString();

            if (isMania)
            {
                // Standard osu!mania color hierarchy: MAX cyan, 300 gold, 200 sky blue, 100 emerald, 50 zinc, MISS rose
                GreatLabel.Text = "300";
                GreatLabel.Foreground = BrushGold;
                OkLabel.Text = "100";
                OkLabel.Foreground = BrushEmerald;
                MehLabel.Foreground = BrushZinc;

                GekiCountText.Text = telemetry.CountGeki.ToString();
                GreatCountText.Text = telemetry.Count300.ToString();
                KatuCountText.Text = telemetry.CountKatu.ToString();
                OkCountText.Text = telemetry.Count100.ToString();
                MehCountText.Text = telemetry.Count50.ToString();
                MissCountText.Text = telemetry.CountMiss.ToString();

                if (telemetry.Count300 > 0)
                {
                    var ratio = (double)telemetry.CountGeki / telemetry.Count300;
                    ManiaRatioText.Text = $"Ratio {ratio:0.00}:1";
                    ManiaRatioText.Visibility = Visibility.Visible;
                }
                else if (telemetry.CountGeki > 0)
                {
                    ManiaRatioText.Text = "Ratio ∞:1";
                    ManiaRatioText.Visibility = Visibility.Visible;
                }
                else
                {
                    ManiaRatioText.Visibility = Visibility.Collapsed;
                }
            }
            else if (isTaiko)
            {
                GreatLabel.Text = "GREAT";
                GreatLabel.Foreground = BrushCyan;
                OkLabel.Text = "OK";
                OkLabel.Foreground = BrushEmerald;

                GreatCountText.Text = telemetry.Count300.ToString();
                OkCountText.Text = telemetry.Count100.ToString();
                MissCountText.Text = telemetry.CountMiss.ToString();
                ManiaRatioText.Visibility = Visibility.Collapsed;
            }
            else
            {
                GreatLabel.Text = telemetry.ModeInt == 2 ? "FRUIT" : "300";
                GreatLabel.Foreground = BrushCyan;
                OkLabel.Text = telemetry.ModeInt == 2 ? "DROP" : "100";
                OkLabel.Foreground = BrushEmerald;
                MehLabel.Foreground = BrushAmber;

                GreatCountText.Text = telemetry.Count300.ToString();
                OkCountText.Text = telemetry.Count100.ToString();
                MehCountText.Text = telemetry.Count50.ToString();
                MissCountText.Text = telemetry.CountMiss.ToString();
                ManiaRatioText.Visibility = Visibility.Collapsed;
            }
        }

        _lastOsuState = osuState;
        _lastPosition = settings.LiveHudPosition;
        _lastMonitorMode = useSecondaryMonitor ? "SecondaryMonitor" : "OsuMonitor";
        _lastOsuHwnd = osuHwnd;

        if (!IsVisible)
        {
            _lastPosX = int.MinValue;
            _lastPosY = int.MinValue;
            _lastPosW = -1;
            _lastPosH = -1;
            Show();
            UpdateLayout();
        }

        PositionOverOsuIfChanged(osuState, settings.LiveHudPosition, _lastMonitorMode, osuHwnd);
    }

    private void EnsureAccentBrushes(int accentHue)
    {
        if (_cachedAccentHue == accentHue)
            return;

        _cachedAccentHue = accentHue;
        var accent = HslToColor(accentHue, 0.85, 0.64);
        _accentBrush = Freeze(accent);
        _accentBorderBrush = Freeze(System.Windows.Media.Color.FromArgb(0x88, accent.R, accent.G, accent.B));

        HudCard.BorderBrush = _accentBorderBrush;
        PpUnitText.Foreground = _accentBrush;
        PpProgressFill.Background = _accentBrush;
    }

    private void PositionOverOsuIfChanged(OsuWindowState osuState, string position, string monitorMode, IntPtr osuHwnd)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
            return;

        var targetLeft = osuState.Left;
        var targetTop = osuState.Top;
        var targetWidth = osuState.Width;
        var targetHeight = osuState.Height;
        var isSecondary = string.Equals(monitorMode, "SecondaryMonitor", StringComparison.OrdinalIgnoreCase);

        if (isSecondary)
        {
            var screens = System.Windows.Forms.Screen.AllScreens;
            if (screens.Length > 1)
            {
                var centerX = osuState.Width > 0 ? osuState.Left + osuState.Width / 2 : 0;
                var centerY = osuState.Height > 0 ? osuState.Top + osuState.Height / 2 : 0;
                var osuScreen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(centerX, centerY));
                var secondary = screens.FirstOrDefault(s =>
                    !string.Equals(s.DeviceName, osuScreen.DeviceName, StringComparison.OrdinalIgnoreCase)) ?? screens[0];

                targetLeft = secondary.WorkingArea.Left;
                targetTop = secondary.WorkingArea.Top;
                targetWidth = secondary.WorkingArea.Width;
                targetHeight = secondary.WorkingArea.Height;
            }
        }

        var dpi = Win32Interop.GetDpiForWindow(hwnd);
        var scale = dpi > 0 ? dpi / 96.0 : 1.0;

        var w = ActualWidth > 0 ? ActualWidth : (DesiredSize.Width > 0 ? DesiredSize.Width : 240);
        var h = ActualHeight > 0 ? ActualHeight : (DesiredSize.Height > 0 ? DesiredSize.Height : 72);
        var pxW = (int)Math.Round(w * scale);
        var pxH = (int)Math.Round(h * scale);
        var marginX = (int)Math.Round(22 * scale);
        var marginY = (int)Math.Round(24 * scale);

        int x, y;
        switch (position)
        {
            case "TopLeft":
                x = targetLeft + marginX;
                y = targetTop + marginY;
                break;
            case "TopRight":
                x = targetLeft + targetWidth - pxW - marginX;
                y = targetTop + marginY;
                break;
            case "BottomLeft":
                x = targetLeft + marginX;
                y = targetTop + targetHeight - pxH - marginY;
                break;
            default:
                x = targetLeft + targetWidth - pxW - marginX;
                y = targetTop + targetHeight - pxH - marginY;
                break;
        }

        var behindOsu = !isSecondary && osuHwnd != IntPtr.Zero && Win32Interop.IsWindowBehind(hwnd, osuHwnd);
        if (!behindOsu && x == _lastPosX && y == _lastPosY && pxW == _lastPosW && pxH == _lastPosH)
            return;

        _lastPosX = x;
        _lastPosY = y;
        _lastPosW = pxW;
        _lastPosH = pxH;

        // Use SWP_NOSIZE so WPF SizeToContent="WidthAndHeight" is preserved and never clips the HUD
        Win32Interop.SetWindowPos(
            hwnd,
            Win32Interop.HWND_TOPMOST,
            x,
            y,
            0,
            0,
            Win32Interop.SWP_NOSIZE | Win32Interop.SWP_NOACTIVATE | Win32Interop.SWP_SHOWWINDOW);
    }

    private static (System.Windows.Media.Color Bg, bool GoldLabel) GetStarSpectrumColor(double sr)
    {
        if (sr < 2.0) return (System.Windows.Media.Color.FromRgb(0x4F, 0xC0, 0xFF), false);
        if (sr < 2.7) return (System.Windows.Media.Color.FromRgb(0x4F, 0xFF, 0xD5), false);
        if (sr < 4.0) return (System.Windows.Media.Color.FromRgb(0x7C, 0xFF, 0x4F), false);
        if (sr < 5.0) return (System.Windows.Media.Color.FromRgb(0xF6, 0xF0, 0x5C), false);
        if (sr < 6.0) return (System.Windows.Media.Color.FromRgb(0xFF, 0x66, 0xAA), false);
        if (sr < 7.0) return (System.Windows.Media.Color.FromRgb(0x7E, 0x57, 0xEB), false);
        if (sr < 8.0) return (System.Windows.Media.Color.FromRgb(0x2B, 0x22, 0x7A), true);
        return (System.Windows.Media.Color.FromRgb(0x16, 0x16, 0x20), true);
    }

    private static SolidColorBrush Freeze(System.Windows.Media.Color color)
    {
        var b = new SolidColorBrush(color);
        b.Freeze();
        return b;
    }

    public static System.Windows.Media.Color HslToColor(int hueDeg, double s, double l)
    {
        var h = ((hueDeg % 360) + 360) % 360;
        var c = (1 - Math.Abs(2 * l - 1)) * s;
        var x = c * (1 - Math.Abs((h / 60.0) % 2 - 1));
        var m = l - c / 2;

        double r1 = 0, g1 = 0, b1 = 0;
        if (h < 60) { r1 = c; g1 = x; }
        else if (h < 120) { r1 = x; g1 = c; }
        else if (h < 180) { g1 = c; b1 = x; }
        else if (h < 240) { g1 = x; b1 = c; }
        else if (h < 300) { r1 = x; b1 = c; }
        else { r1 = c; b1 = x; }

        return System.Windows.Media.Color.FromRgb(
            (byte)Math.Round((r1 + m) * 255),
            (byte)Math.Round((g1 + m) * 255),
            (byte)Math.Round((b1 + m) * 255));
    }
}
