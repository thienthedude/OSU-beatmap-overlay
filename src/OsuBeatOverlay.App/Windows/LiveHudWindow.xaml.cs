using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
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
    private static readonly SolidColorBrush BrushRose = Freeze(System.Windows.Media.Color.FromRgb(0xFB, 0x71, 0x85));
    private static readonly SolidColorBrush BrushZinc = Freeze(System.Windows.Media.Color.FromRgb(0xA1, 0xA1, 0xAA));
    private static readonly SolidColorBrush BrushDarkText = Freeze(System.Windows.Media.Color.FromRgb(0x16, 0x0E, 0x14));
    private static readonly SolidColorBrush BrushWhiteText = Freeze(Colors.White);
    private static readonly SolidColorBrush BrushGoldText = Freeze(System.Windows.Media.Color.FromRgb(0xFF, 0xD9, 0x66));
    private static readonly SolidColorBrush BrushStarGoldBorder = Freeze(System.Windows.Media.Color.FromArgb(0x99, 0xFF, 0xD9, 0x66));
    private static readonly SolidColorBrush BrushStarSubtleBorder = Freeze(System.Windows.Media.Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush BrushErrorTrack = Freeze(System.Windows.Media.Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush BrushErrorBandPerfect = Freeze(System.Windows.Media.Color.FromArgb(0x55, 0x60, 0xD5, 0xFF));
    private static readonly SolidColorBrush BrushErrorBandGood = Freeze(System.Windows.Media.Color.FromArgb(0x3A, 0x4A, 0xDE, 0x80));
    private static readonly SolidColorBrush BrushErrorCenter = Freeze(System.Windows.Media.Color.FromArgb(0xDD, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush BrushStrainUpcoming = Freeze(System.Windows.Media.Color.FromArgb(0x36, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush BrushPlayhead = Freeze(System.Windows.Media.Color.FromArgb(0xEE, 0xFF, 0xFF, 0xFF));

    private int _cachedAccentHue = -1;
    private SolidColorBrush _accentBrush = Freeze(System.Windows.Media.Color.FromRgb(0xFF, 0x66, 0xAB));
    private SolidColorBrush _accentSoftBrush = Freeze(System.Windows.Media.Color.FromArgb(0xAA, 0xFF, 0x66, 0xAB));
    private SolidColorBrush _accentBorderBrush = Freeze(System.Windows.Media.Color.FromArgb(0x88, 0xFF, 0x66, 0xAB));
    private SolidColorBrush _dragBannerBg = Freeze(System.Windows.Media.Color.FromArgb(0x40, 0xFF, 0x66, 0xAB));

    private int _lastPosX = int.MinValue;
    private int _lastPosY = int.MinValue;
    private int _lastPosW = -1;
    private int _lastPosH = -1;
    private OsuWindowState _lastOsuState = OsuWindowState.NotRunning;
    private string _lastPosition = "BottomRight";
    private double _lastCustomXRatio = 0.78;
    private double _lastCustomYRatio = 0.82;
    private string _lastMonitorMode = "OsuMonitor";
    private IntPtr _lastOsuHwnd = IntPtr.Zero;
    private bool _dragUnlocked;

    public bool IsDragUnlocked => _dragUnlocked;
    public event Action<double, double>? CustomPositionSaved;
    public event Action? DragLockChanged;

    public LiveHudWindow()
    {
        InitializeComponent();
        SizeChanged += (_, _) =>
        {
            if (IsVisible && !_dragUnlocked && _lastOsuState.IsRunning)
            {
                PositionOverOsuIfChanged(_lastOsuState, _lastPosition, _lastCustomXRatio, _lastCustomYRatio, _lastMonitorMode, _lastOsuHwnd);
            }
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyClickThroughStyle(!_dragUnlocked);
    }

    private void ApplyClickThroughStyle(bool clickThrough)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        IsHitTestVisible = !clickThrough;
        if (clickThrough)
        {
            Win32Interop.ApplyExtendedStyle(
                hwnd,
                Win32Interop.WS_EX_TOOLWINDOW | Win32Interop.WS_EX_NOACTIVATE | Win32Interop.WS_EX_TRANSPARENT);
        }
        else
        {
            Win32Interop.ApplyExtendedStyle(
                hwnd,
                Win32Interop.WS_EX_TOOLWINDOW,
                Win32Interop.WS_EX_TRANSPARENT | Win32Interop.WS_EX_NOACTIVATE);
        }
    }

    public void SetDragUnlockMode(
        bool unlocked,
        OsuWindowState osuState,
        AppSettings settings,
        IntPtr osuHwnd = default)
    {
        _dragUnlocked = unlocked;
        var isEn = string.Equals(settings.Language, "en", StringComparison.OrdinalIgnoreCase);

        EnsureAccentBrushes(settings.AccentHue);
        DragHintText.Text = isEn ? "✋ Drag HUD anywhere" : "✋ Kéo thả HUD tới vị trí bất kỳ";
        LockPositionBtn.Content = isEn ? "🔒 Lock" : "🔒 Khóa";
        DragBanner.Visibility = unlocked ? Visibility.Visible : Visibility.Collapsed;

        _lastOsuState = osuState;
        _lastPosition = settings.LiveHudPosition;
        _lastCustomXRatio = settings.LiveHudCustomXRatio;
        _lastCustomYRatio = settings.LiveHudCustomYRatio;
        _lastMonitorMode = settings.LiveHudMonitor;
        _lastOsuHwnd = osuHwnd;

        if (unlocked)
        {
            Opacity = 0.98;
            if (!IsVisible)
            {
                _lastPosX = int.MinValue;
                Show();
                UpdateLayout();
            }

            ApplyClickThroughStyle(clickThrough: false);
            PositionOverOsuIfChanged(osuState, settings.LiveHudPosition, settings.LiveHudCustomXRatio, settings.LiveHudCustomYRatio, settings.LiveHudMonitor, osuHwnd);
            Activate();
        }
        else
        {
            ApplyClickThroughStyle(clickThrough: true);
        }

        DragLockChanged?.Invoke();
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

    public void UpdateHud(
        OsuWindowState osuState,
        LiveGameplayTelemetry telemetry,
        AppSettings settings,
        bool overlayOpen,
        IntPtr osuHwnd = default,
        bool quickHidden = false)
    {
        // Keep HUD visible and stationary while user is dragging to position it
        if (_dragUnlocked)
        {
            EnsureAccentBrushes(settings.AccentHue);
            _lastOsuState = osuState;
            _lastOsuHwnd = osuHwnd;
            return;
        }

        var anySectionVisible = settings.LiveHudShowPp || settings.LiveHudShowHits || settings.LiveHudShowStrainGraph || settings.LiveHudShowHitError;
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
            !quickHidden &&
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
        DragBanner.Visibility = Visibility.Collapsed;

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

        // Populate PP + Total SS PP + 3px progress bar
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

        // Live HUD Pro: Early / Late Hit Error Bar
        if (settings.LiveHudShowHitError && telemetry.IsPlayingOrResults && telemetry.HitErrors.Length > 0)
        {
            HitErrorSection.Visibility = Visibility.Visible;
            RenderHitErrorBar(telemetry.HitErrors, telemetry.MeanHitErrorMs);
        }
        else
        {
            HitErrorSection.Visibility = Visibility.Collapsed;
        }

        // Live HUD Pro: Difficulty Strain Graph
        if (settings.LiveHudShowStrainGraph && telemetry.StrainPoints.Length >= 4)
        {
            StrainSection.Visibility = Visibility.Visible;
            var progress = telemetry.IsPlayingOrResults ? telemetry.MapProgressRatio : 0.0;
            RenderStrainGraph(telemetry.StrainPoints, progress);
        }
        else
        {
            StrainSection.Visibility = Visibility.Collapsed;
        }

        _lastOsuState = osuState;
        _lastPosition = settings.LiveHudPosition;
        _lastCustomXRatio = settings.LiveHudCustomXRatio;
        _lastCustomYRatio = settings.LiveHudCustomYRatio;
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

        PositionOverOsuIfChanged(osuState, settings.LiveHudPosition, settings.LiveHudCustomXRatio, settings.LiveHudCustomYRatio, _lastMonitorMode, osuHwnd);
    }

    private void RenderHitErrorBar(double[] hitErrors, double meanMs)
    {
        const double width = 168.0;
        const double maxRangeMs = 65.0;
        const double centerX = width / 2.0;

        HitErrorCanvas.Children.Clear();

        // Track background + timing window zones (perfect ±16ms cyan, good ±40ms green)
        var track = new System.Windows.Shapes.Rectangle { Width = width, Height = 3, Fill = BrushErrorTrack, RadiusX = 1.5, RadiusY = 1.5 };
        Canvas.SetTop(track, 4.5);
        HitErrorCanvas.Children.Add(track);

        var goodW = Math.Min(width, (40.0 / maxRangeMs) * width);
        var goodBand = new System.Windows.Shapes.Rectangle { Width = goodW, Height = 3, Fill = BrushErrorBandGood, RadiusX = 1.5, RadiusY = 1.5 };
        Canvas.SetLeft(goodBand, centerX - goodW / 2.0);
        Canvas.SetTop(goodBand, 4.5);
        HitErrorCanvas.Children.Add(goodBand);

        var perfW = Math.Min(width, (16.5 / maxRangeMs) * width);
        var perfBand = new System.Windows.Shapes.Rectangle { Width = perfW, Height = 3, Fill = BrushErrorBandPerfect, RadiusX = 1.5, RadiusY = 1.5 };
        Canvas.SetLeft(perfBand, centerX - perfW / 2.0);
        Canvas.SetTop(perfBand, 4.5);
        HitErrorCanvas.Children.Add(perfBand);

        // Center 0ms white line
        var centerTick = new System.Windows.Shapes.Rectangle { Width = 1.4, Height = 10, Fill = BrushErrorCenter };
        Canvas.SetLeft(centerTick, centerX - 0.7);
        Canvas.SetTop(centerTick, 1);
        HitErrorCanvas.Children.Add(centerTick);

        // Recent hit ticks (older ticks slightly more transparent)
        var n = hitErrors.Length;
        for (var i = 0; i < n; i++)
        {
            var err = Math.Clamp(hitErrors[i], -maxRangeMs, maxRangeMs);
            var px = centerX + (err / maxRangeMs) * (width / 2.0 - 2.0);
            var brush = Math.Abs(err) <= 16.5 ? BrushCyan : (err < 0 ? BrushEmerald : BrushRose);
            var tick = new System.Windows.Shapes.Rectangle
            {
                Width = 1.6,
                Height = 7,
                Fill = brush,
                Opacity = 0.30 + 0.65 * ((double)(i + 1) / n),
            };
            Canvas.SetLeft(tick, px - 0.8);
            Canvas.SetTop(tick, 2.5);
            HitErrorCanvas.Children.Add(tick);
        }

        // Mean offset chevron/dot
        var meanClamped = Math.Clamp(meanMs, -maxRangeMs, maxRangeMs);
        var meanX = centerX + (meanClamped / maxRangeMs) * (width / 2.0 - 3.0);
        var meanMarker = new Ellipse
        {
            Width = 5,
            Height = 5,
            Fill = Math.Abs(meanMs) <= 3.0 ? BrushWhiteText : (meanMs < 0 ? BrushCyan : BrushRose),
        };
        Canvas.SetLeft(meanMarker, meanX - 2.5);
        Canvas.SetTop(meanMarker, 3.5);
        HitErrorCanvas.Children.Add(meanMarker);

        // Compact Early / Late text
        if (Math.Abs(meanMs) < 1.5)
        {
            HitErrorSummaryText.Text = $"{meanMs:+0.0;-0.0;0.0}ms";
            HitErrorSummaryText.Foreground = BrushWhiteText;
        }
        else if (meanMs < 0)
        {
            HitErrorSummaryText.Text = $"{meanMs:0.0}ms E";
            HitErrorSummaryText.Foreground = BrushCyan;
        }
        else
        {
            HitErrorSummaryText.Text = $"+{meanMs:0.0}ms L";
            HitErrorSummaryText.Foreground = BrushRose;
        }
    }

    private void RenderStrainGraph(double[] points, double progressRatio)
    {
        const double width = 248.0;
        const double height = 24.0;
        var count = points.Length;
        if (count < 2) return;

        StrainCanvas.Children.Clear();

        var stepX = width / (count - 1);
        var fullPoly = new PointCollection(count + 2) { new System.Windows.Point(0, height) };
        for (var i = 0; i < count; i++)
        {
            var y = height - Math.Max(1.5, points[i] * (height - 2.0));
            fullPoly.Add(new System.Windows.Point(i * stepX, y));
        }
        fullPoly.Add(new System.Windows.Point(width, height));

        // Upcoming full graph (muted)
        StrainCanvas.Children.Add(new Polygon
        {
            Points = fullPoly,
            Fill = BrushStrainUpcoming,
            SnapsToDevicePixels = false,
        });

        // Played region (bright accent fill clipped to current song progress)
        var playheadX = Math.Clamp(progressRatio, 0.0, 1.0) * width;
        if (playheadX >= 1.0)
        {
            var played = new Polygon
            {
                Points = fullPoly,
                Fill = _accentSoftBrush,
                Clip = new RectangleGeometry(new Rect(0, 0, playheadX, height)),
                SnapsToDevicePixels = false,
            };
            StrainCanvas.Children.Add(played);

            var line = new System.Windows.Shapes.Rectangle
            {
                Width = 1.5,
                Height = height,
                Fill = BrushPlayhead,
            };
            Canvas.SetLeft(line, Math.Clamp(playheadX - 0.75, 0, width - 1.5));
            StrainCanvas.Children.Add(line);
        }
    }

    private void OnHudMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_dragUnlocked) return;
        try
        {
            DragMove();
        }
        catch
        {
            // Ignore if mouse already released
        }
    }

    private void OnLockPositionClicked(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (!_dragUnlocked) return;

        var hwnd = new WindowInteropHelper(this).Handle;
        var (targetLeft, targetTop, targetWidth, targetHeight, _) = ResolveTargetBounds(_lastOsuState, _lastMonitorMode);

        double xRatio = _lastCustomXRatio;
        double yRatio = _lastCustomYRatio;

        if (hwnd != IntPtr.Zero && Win32Interop.GetWindowRect(hwnd, out var rect))
        {
            var availW = Math.Max(1, targetWidth - rect.Width);
            var availH = Math.Max(1, targetHeight - rect.Height);
            xRatio = Math.Clamp((double)(rect.Left - targetLeft) / availW, 0.0, 1.0);
            yRatio = Math.Clamp((double)(rect.Top - targetTop) / availH, 0.0, 1.0);
        }

        _dragUnlocked = false;
        DragBanner.Visibility = Visibility.Collapsed;
        ApplyClickThroughStyle(clickThrough: true);
        _lastPosition = "Custom";
        _lastCustomXRatio = xRatio;
        _lastCustomYRatio = yRatio;
        _lastPosX = int.MinValue;

        DragLockChanged?.Invoke();
        CustomPositionSaved?.Invoke(Math.Round(xRatio, 4), Math.Round(yRatio, 4));
    }

    private void EnsureAccentBrushes(int accentHue)
    {
        if (_cachedAccentHue == accentHue)
            return;

        _cachedAccentHue = accentHue;
        var accent = HslToColor(accentHue, 0.85, 0.64);
        _accentBrush = Freeze(accent);
        _accentSoftBrush = Freeze(System.Windows.Media.Color.FromArgb(0xB8, accent.R, accent.G, accent.B));
        _accentBorderBrush = Freeze(System.Windows.Media.Color.FromArgb(0x88, accent.R, accent.G, accent.B));
        _dragBannerBg = Freeze(System.Windows.Media.Color.FromArgb(0x38, accent.R, accent.G, accent.B));

        HudCard.BorderBrush = _accentBorderBrush;
        PpUnitText.Foreground = _accentBrush;
        PpProgressFill.Background = _accentBrush;
        DragBanner.Background = _dragBannerBg;
        DragBanner.BorderBrush = _accentBorderBrush;
        LockPositionBtn.Background = _accentBrush;
    }

    private static (int Left, int Top, int Width, int Height, bool IsSecondary) ResolveTargetBounds(OsuWindowState osuState, string monitorMode)
    {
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

                return (secondary.WorkingArea.Left, secondary.WorkingArea.Top, secondary.WorkingArea.Width, secondary.WorkingArea.Height, true);
            }
        }

        if (osuState.Width >= 400 && osuState.Height >= 300)
            return (osuState.Left, osuState.Top, osuState.Width, osuState.Height, false);

        var primary = System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea ?? new System.Drawing.Rectangle(0, 0, 1920, 1080);
        return (primary.Left, primary.Top, primary.Width, primary.Height, false);
    }

    private void PositionOverOsuIfChanged(
        OsuWindowState osuState,
        string position,
        double customXRatio,
        double customYRatio,
        string monitorMode,
        IntPtr osuHwnd)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
            return;

        var (targetLeft, targetTop, targetWidth, targetHeight, isSecondary) = ResolveTargetBounds(osuState, monitorMode);

        var dpi = Win32Interop.GetDpiForWindow(hwnd);
        var scale = dpi > 0 ? dpi / 96.0 : 1.0;

        var w = ActualWidth > 0 ? ActualWidth : (DesiredSize.Width > 0 ? DesiredSize.Width : 260);
        var h = ActualHeight > 0 ? ActualHeight : (DesiredSize.Height > 0 ? DesiredSize.Height : 84);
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
            case "Custom":
                x = targetLeft + (int)Math.Round(Math.Clamp(customXRatio, 0.0, 1.0) * Math.Max(0, targetWidth - pxW));
                y = targetTop + (int)Math.Round(Math.Clamp(customYRatio, 0.0, 1.0) * Math.Max(0, targetHeight - pxH));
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
