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
    private const double HitErrorCanvasWidth = 168.0;
    private const double HitErrorMaxRangeMs = 65.0;
    private const int HitErrorPoolSize = 32;
    private const double StrainCanvasWidth = 248.0;
    private const double StrainCanvasHeight = 24.0;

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

    // Pre-frozen star spectrum brushes (zero allocation per gameplay frame)
    private static readonly SolidColorBrush[] StarTierBrushes =
    [
        Freeze(System.Windows.Media.Color.FromRgb(0x4F, 0xC0, 0xFF)), // < 2.0
        Freeze(System.Windows.Media.Color.FromRgb(0x4F, 0xFF, 0xD5)), // < 2.7
        Freeze(System.Windows.Media.Color.FromRgb(0x7C, 0xFF, 0x4F)), // < 4.0
        Freeze(System.Windows.Media.Color.FromRgb(0xF6, 0xF0, 0x5C)), // < 5.0
        Freeze(System.Windows.Media.Color.FromRgb(0xFF, 0x66, 0xAA)), // < 6.0
        Freeze(System.Windows.Media.Color.FromRgb(0x7E, 0x57, 0xEB)), // < 7.0
        Freeze(System.Windows.Media.Color.FromRgb(0x2B, 0x22, 0x7A)), // < 8.0
        Freeze(System.Windows.Media.Color.FromRgb(0x16, 0x16, 0x20)), // >= 8.0
    ];

    private int _cachedAccentHue = -1;
    private int _cachedStarTier = -1;
    private SolidColorBrush _accentBrush = Freeze(System.Windows.Media.Color.FromRgb(0xFF, 0x66, 0xAB));
    private SolidColorBrush _accentSoftBrush = Freeze(System.Windows.Media.Color.FromArgb(0xB8, 0xFF, 0x66, 0xAB));
    private SolidColorBrush _accentBorderBrush = Freeze(System.Windows.Media.Color.FromArgb(0x88, 0xFF, 0x66, 0xAB));
    private SolidColorBrush _dragBannerBg = Freeze(System.Windows.Media.Color.FromArgb(0x38, 0xFF, 0x66, 0xAB));

    // Pooled Hit Error visuals (allocated once in constructor -> 0 allocations during gameplay)
    private readonly System.Windows.Shapes.Rectangle[] _hitErrorTicks = new System.Windows.Shapes.Rectangle[HitErrorPoolSize];
    private readonly Ellipse _hitErrorMeanDot;
    private double[]? _lastHitErrorRef;
    private double _lastHitErrorMean = double.NaN;
    private int _lastHitErrorLen = -1;

    // Pooled Strain Graph visuals (Polygon rebuilt ONLY when beatmap changes -> 0 allocations during gameplay)
    private readonly Polygon _strainUpcomingPoly;
    private readonly Polygon _strainPlayedPoly;
    private readonly RectangleGeometry _strainPlayedClip;
    private readonly System.Windows.Shapes.Rectangle _strainPlayheadLine;
    private double[]? _cachedStrainRef;
    private double _lastStrainPlayheadX = -1;

    private int _lastPosX = int.MinValue;
    private int _lastPosY = int.MinValue;
    private int _lastPosW = -1;
    private int _lastPosH = -1;
    private double _lastPpBarWidth = -1;
    private long _lastZOrderCheckTick;
    private OsuWindowState _lastOsuState = OsuWindowState.NotRunning;
    private string _lastPosition = "BottomRight";
    private double _lastCustomXRatio = 0.78;
    private double _lastCustomYRatio = 0.82;
    private string _lastMonitorMode = "OsuMonitor";
    private IntPtr _lastOsuHwnd = IntPtr.Zero;
    private bool _dragUnlocked;
    private bool _isShowing;

    public bool IsDragUnlocked => _dragUnlocked;
    public event Action<double, double>? CustomPositionSaved;
    public event Action? DragLockChanged;

    public LiveHudWindow()
    {
        InitializeComponent();

        // Pre-build static pooled visual trees for Hit Error Bar & Strain Graph
        var centerX = HitErrorCanvasWidth / 2.0;

        var track = new System.Windows.Shapes.Rectangle
        {
            Width = HitErrorCanvasWidth,
            Height = 3,
            Fill = BrushErrorTrack,
            RadiusX = 1.5,
            RadiusY = 1.5,
        };
        Canvas.SetTop(track, 4.5);
        HitErrorCanvas.Children.Add(track);

        var goodW = Math.Min(HitErrorCanvasWidth, (40.0 / HitErrorMaxRangeMs) * HitErrorCanvasWidth);
        var goodBand = new System.Windows.Shapes.Rectangle
        {
            Width = goodW,
            Height = 3,
            Fill = BrushErrorBandGood,
            RadiusX = 1.5,
            RadiusY = 1.5,
        };
        Canvas.SetLeft(goodBand, centerX - goodW / 2.0);
        Canvas.SetTop(goodBand, 4.5);
        HitErrorCanvas.Children.Add(goodBand);

        var perfW = Math.Min(HitErrorCanvasWidth, (16.5 / HitErrorMaxRangeMs) * HitErrorCanvasWidth);
        var perfBand = new System.Windows.Shapes.Rectangle
        {
            Width = perfW,
            Height = 3,
            Fill = BrushErrorBandPerfect,
            RadiusX = 1.5,
            RadiusY = 1.5,
        };
        Canvas.SetLeft(perfBand, centerX - perfW / 2.0);
        Canvas.SetTop(perfBand, 4.5);
        HitErrorCanvas.Children.Add(perfBand);

        var centerTick = new System.Windows.Shapes.Rectangle { Width = 1.4, Height = 10, Fill = BrushErrorCenter };
        Canvas.SetLeft(centerTick, centerX - 0.7);
        Canvas.SetTop(centerTick, 1);
        HitErrorCanvas.Children.Add(centerTick);

        for (var i = 0; i < HitErrorPoolSize; i++)
        {
            var tick = new System.Windows.Shapes.Rectangle
            {
                Width = 1.6,
                Height = 7,
                Visibility = Visibility.Collapsed,
            };
            Canvas.SetTop(tick, 2.5);
            _hitErrorTicks[i] = tick;
            HitErrorCanvas.Children.Add(tick);
        }

        _hitErrorMeanDot = new Ellipse { Width = 5, Height = 5, Fill = BrushWhiteText };
        Canvas.SetLeft(_hitErrorMeanDot, centerX - 2.5);
        Canvas.SetTop(_hitErrorMeanDot, 3.5);
        HitErrorCanvas.Children.Add(_hitErrorMeanDot);

        _strainUpcomingPoly = new Polygon
        {
            Fill = BrushStrainUpcoming,
            SnapsToDevicePixels = false,
        };
        _strainPlayedClip = new RectangleGeometry(new Rect(0, 0, 0, StrainCanvasHeight));
        _strainPlayedPoly = new Polygon
        {
            Fill = _accentSoftBrush,
            Clip = _strainPlayedClip,
            SnapsToDevicePixels = false,
        };
        _strainPlayheadLine = new System.Windows.Shapes.Rectangle
        {
            Width = 1.5,
            Height = StrainCanvasHeight,
            Fill = BrushPlayhead,
            Visibility = Visibility.Collapsed,
        };
        StrainCanvas.Children.Add(_strainUpcomingPoly);
        StrainCanvas.Children.Add(_strainPlayedPoly);
        StrainCanvas.Children.Add(_strainPlayheadLine);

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
        SetTextIfChanged(DragHintText, isEn ? "✋ Drag HUD anywhere" : "✋ Kéo thả HUD tới vị trí bất kỳ");
        LockPositionBtn.Content = isEn ? "🔒 Lock" : "🔒 Khóa";
        SetVisIfChanged(DragBanner, unlocked ? Visibility.Visible : Visibility.Collapsed);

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
                if (_isShowing) return;
                _isShowing = true;
                try
                {
                    _lastPosX = int.MinValue;
                    Show();
                    UpdateLayout();
                }
                finally
                {
                    _isShowing = false;
                }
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
        var targetOpacity = Math.Clamp(settings.LiveHudOpacity, 0.35, 1.0);
        if (Math.Abs(Opacity - targetOpacity) > 0.005)
            Opacity = targetOpacity;

        SetVisIfChanged(DragBanner, Visibility.Collapsed);

        // Top meta row: Star Rating + Key Count + Mods + Acc/UR
        var stars = telemetry.IsPlayingOrResults
            ? (telemetry.LiveStars > 0 ? telemetry.LiveStars : telemetry.TotalStars)
            : telemetry.TotalStars;

        if (stars > 0)
        {
            SetVisIfChanged(StarBadge, Visibility.Visible);
            SetTextIfChanged(StarBadgeText, $"★ {stars:0.00}");
            var tier = GetStarTier(stars);
            if (tier != _cachedStarTier)
            {
                _cachedStarTier = tier;
                var isGoldLabel = tier >= 6;
                StarBadge.Background = StarTierBrushes[tier];
                StarBadgeText.Foreground = isGoldLabel ? BrushGoldText : (tier >= 5 ? BrushWhiteText : BrushDarkText);
                StarBadge.BorderBrush = isGoldLabel ? BrushStarGoldBorder : BrushStarSubtleBorder;
            }
        }
        else
        {
            SetVisIfChanged(StarBadge, Visibility.Collapsed);
        }

        if (telemetry.ModeInt == 3 && telemetry.KeyCount is >= 1 and <= 18)
        {
            SetVisIfChanged(KeyCountBadge, Visibility.Visible);
            SetTextIfChanged(KeyCountText, $"{telemetry.KeyCount}K");
        }
        else
        {
            SetVisIfChanged(KeyCountBadge, Visibility.Collapsed);
        }

        if (!string.IsNullOrWhiteSpace(telemetry.ActiveMods))
        {
            SetVisIfChanged(ModsBadge, Visibility.Visible);
            SetTextIfChanged(ModsText, $"+{telemetry.ActiveMods}");
        }
        else
        {
            SetVisIfChanged(ModsBadge, Visibility.Collapsed);
        }

        var accUrString = (telemetry.IsPlayingOrResults && telemetry.Accuracy > 0)
            ? (telemetry.UnstableRate > 0
                ? $"{telemetry.Accuracy:0.00}% · {Math.Round(telemetry.UnstableRate)} UR"
                : $"{telemetry.Accuracy:0.00}%")
            : string.Empty;
        SetTextIfChanged(AccUrText, accUrString);

        var metaVis =
            (StarBadge.Visibility == Visibility.Visible ||
             KeyCountBadge.Visibility == Visibility.Visible ||
             ModsBadge.Visibility == Visibility.Visible ||
             accUrString.Length > 0)
                ? Visibility.Visible
                : Visibility.Collapsed;
        SetVisIfChanged(MetaTopRow, metaVis);

        // Toggle PP vs Hits panels
        SetVisIfChanged(PpPanel, settings.LiveHudShowPp ? Visibility.Visible : Visibility.Collapsed);
        SetVisIfChanged(HitsPanel, settings.LiveHudShowHits ? Visibility.Visible : Visibility.Collapsed);
        SetVisIfChanged(DividerBar, (settings.LiveHudShowPp && settings.LiveHudShowHits) ? Visibility.Visible : Visibility.Collapsed);
        var desiredMargin = settings.LiveHudShowHits ? new Thickness(0, 0, 14, 0) : new Thickness(0);
        if (PpPanel.Margin != desiredMargin)
            PpPanel.Margin = desiredMargin;

        // Populate PP + Total SS PP + 3px progress bar
        if (settings.LiveHudShowPp)
        {
            var displayPp = telemetry.IsPlayingOrResults ? telemetry.CurrentPp : telemetry.SsPp;
            SetTextIfChanged(PpValueText, Math.Round(displayPp).ToString("0"));

            if (telemetry.SsPp > 0)
            {
                SetVisIfChanged(SsTotalText, Visibility.Visible);
                SetTextIfChanged(SsTotalText, $" / {Math.Round(telemetry.SsPp)}");
                var targetBarW = Math.Round(Math.Clamp(displayPp / telemetry.SsPp, 0.0, 1.0) * 106.0, 1);
                if (Math.Abs(targetBarW - _lastPpBarWidth) >= 0.3)
                {
                    _lastPpBarWidth = targetBarW;
                    PpProgressFill.Width = targetBarW;
                }
            }
            else
            {
                SetVisIfChanged(SsTotalText, Visibility.Collapsed);
                if (_lastPpBarWidth != 0)
                {
                    _lastPpBarWidth = 0;
                    PpProgressFill.Width = 0;
                }
            }

            var showFc = telemetry.IsPlayingOrResults &&
                         telemetry.FcPp > 0 &&
                         (telemetry.CountMiss > 0 || telemetry.SliderBreaks > 0 || telemetry.FcPp - telemetry.CurrentPp >= 2);

            if (showFc)
            {
                SetVisIfChanged(FcBadge, Visibility.Visible);
                SetTextIfChanged(FcText, $"FC {Math.Round(telemetry.FcPp)}pp");
                SetVisIfChanged(PpSubText, Visibility.Collapsed);
            }
            else
            {
                SetVisIfChanged(FcBadge, Visibility.Collapsed);
                SetVisIfChanged(PpSubText, Visibility.Visible);
                SetTextIfChanged(PpSubText, telemetry.SsPp > 0
                    ? $"SS {Math.Round(telemetry.SsPp)} pp"
                    : $"{telemetry.Accuracy:0.00}%");
            }
        }

        // Populate mode-aware Hit Counters
        if (settings.LiveHudShowHits)
        {
            var isMania = telemetry.ModeInt == 3;
            var isTaiko = telemetry.ModeInt == 1;

            SetVisIfChanged(GekiColumn, isMania ? Visibility.Visible : Visibility.Collapsed);
            SetVisIfChanged(KatuColumn, isMania ? Visibility.Visible : Visibility.Collapsed);
            SetVisIfChanged(MehColumn, isTaiko ? Visibility.Collapsed : Visibility.Visible);
            SetVisIfChanged(SbColumn, (!isMania && !isTaiko && telemetry.SliderBreaks > 0) ? Visibility.Visible : Visibility.Collapsed);
            SetTextIfChanged(SbCountText, telemetry.SliderBreaks.ToString());

            if (isMania)
            {
                SetTextIfChanged(GreatLabel, "300");
                if (!ReferenceEquals(GreatLabel.Foreground, BrushGold)) GreatLabel.Foreground = BrushGold;
                SetTextIfChanged(OkLabel, "100");
                if (!ReferenceEquals(OkLabel.Foreground, BrushEmerald)) OkLabel.Foreground = BrushEmerald;
                if (!ReferenceEquals(MehLabel.Foreground, BrushZinc)) MehLabel.Foreground = BrushZinc;

                SetTextIfChanged(GekiCountText, telemetry.CountGeki.ToString());
                SetTextIfChanged(GreatCountText, telemetry.Count300.ToString());
                SetTextIfChanged(KatuCountText, telemetry.CountKatu.ToString());
                SetTextIfChanged(OkCountText, telemetry.Count100.ToString());
                SetTextIfChanged(MehCountText, telemetry.Count50.ToString());
                SetTextIfChanged(MissCountText, telemetry.CountMiss.ToString());

                if (telemetry.Count300 > 0)
                {
                    var ratio = (double)telemetry.CountGeki / telemetry.Count300;
                    SetTextIfChanged(ManiaRatioText, $"Ratio {ratio:0.00}:1");
                    SetVisIfChanged(ManiaRatioText, Visibility.Visible);
                }
                else if (telemetry.CountGeki > 0)
                {
                    SetTextIfChanged(ManiaRatioText, "Ratio ∞:1");
                    SetVisIfChanged(ManiaRatioText, Visibility.Visible);
                }
                else
                {
                    SetVisIfChanged(ManiaRatioText, Visibility.Collapsed);
                }
            }
            else if (isTaiko)
            {
                SetTextIfChanged(GreatLabel, "GREAT");
                if (!ReferenceEquals(GreatLabel.Foreground, BrushCyan)) GreatLabel.Foreground = BrushCyan;
                SetTextIfChanged(OkLabel, "OK");
                if (!ReferenceEquals(OkLabel.Foreground, BrushEmerald)) OkLabel.Foreground = BrushEmerald;

                SetTextIfChanged(GreatCountText, telemetry.Count300.ToString());
                SetTextIfChanged(OkCountText, telemetry.Count100.ToString());
                SetTextIfChanged(MissCountText, telemetry.CountMiss.ToString());
                SetVisIfChanged(ManiaRatioText, Visibility.Collapsed);
            }
            else
            {
                SetTextIfChanged(GreatLabel, telemetry.ModeInt == 2 ? "FRUIT" : "300");
                if (!ReferenceEquals(GreatLabel.Foreground, BrushCyan)) GreatLabel.Foreground = BrushCyan;
                SetTextIfChanged(OkLabel, telemetry.ModeInt == 2 ? "DROP" : "100");
                if (!ReferenceEquals(OkLabel.Foreground, BrushEmerald)) OkLabel.Foreground = BrushEmerald;
                if (!ReferenceEquals(MehLabel.Foreground, BrushAmber)) MehLabel.Foreground = BrushAmber;

                SetTextIfChanged(GreatCountText, telemetry.Count300.ToString());
                SetTextIfChanged(OkCountText, telemetry.Count100.ToString());
                SetTextIfChanged(MehCountText, telemetry.Count50.ToString());
                SetTextIfChanged(MissCountText, telemetry.CountMiss.ToString());
                SetVisIfChanged(ManiaRatioText, Visibility.Collapsed);
            }
        }

        // Live HUD Pro: Zero-Allocation Pooled Early / Late Hit Error Bar
        if (settings.LiveHudShowHitError && telemetry.IsPlayingOrResults && telemetry.HitErrors.Length > 0)
        {
            SetVisIfChanged(HitErrorSection, Visibility.Visible);
            UpdateHitErrorBarPooled(telemetry.HitErrors, telemetry.MeanHitErrorMs);
        }
        else
        {
            SetVisIfChanged(HitErrorSection, Visibility.Collapsed);
        }

        // Live HUD Pro: Cached Geometry Difficulty Strain Graph
        if (settings.LiveHudShowStrainGraph && telemetry.StrainPoints.Length >= 4)
        {
            SetVisIfChanged(StrainSection, Visibility.Visible);
            var progress = telemetry.IsPlayingOrResults ? telemetry.MapProgressRatio : 0.0;
            UpdateStrainGraphCached(telemetry.StrainPoints, progress);
        }
        else
        {
            SetVisIfChanged(StrainSection, Visibility.Collapsed);
        }

        _lastOsuState = osuState;
        _lastPosition = settings.LiveHudPosition;
        _lastCustomXRatio = settings.LiveHudCustomXRatio;
        _lastCustomYRatio = settings.LiveHudCustomYRatio;
        _lastMonitorMode = useSecondaryMonitor ? "SecondaryMonitor" : "OsuMonitor";
        _lastOsuHwnd = osuHwnd;

        if (!IsVisible)
        {
            if (_isShowing) return;
            _isShowing = true;
            try
            {
                _lastPosX = int.MinValue;
                _lastPosY = int.MinValue;
                _lastPosW = -1;
                _lastPosH = -1;
                Show();
                UpdateLayout();
            }
            finally
            {
                _isShowing = false;
            }
        }

        PositionOverOsuIfChanged(osuState, settings.LiveHudPosition, settings.LiveHudCustomXRatio, settings.LiveHudCustomYRatio, _lastMonitorMode, osuHwnd);
    }

    private void UpdateHitErrorBarPooled(double[] hitErrors, double meanMs)
    {
        var n = Math.Min(hitErrors.Length, HitErrorPoolSize);
        if (ReferenceEquals(hitErrors, _lastHitErrorRef) &&
            n == _lastHitErrorLen &&
            Math.Abs(meanMs - _lastHitErrorMean) < 0.05)
        {
            return;
        }

        _lastHitErrorRef = hitErrors;
        _lastHitErrorLen = n;
        _lastHitErrorMean = meanMs;

        const double centerX = HitErrorCanvasWidth / 2.0;
        const double halfUsable = centerX - 2.0;

        for (var i = 0; i < HitErrorPoolSize; i++)
        {
            var tick = _hitErrorTicks[i];
            if (i < n)
            {
                var err = Math.Clamp(hitErrors[i], -HitErrorMaxRangeMs, HitErrorMaxRangeMs);
                var px = centerX + (err / HitErrorMaxRangeMs) * halfUsable;
                var brush = Math.Abs(err) <= 16.5 ? BrushCyan : (err < 0 ? BrushEmerald : BrushRose);

                Canvas.SetLeft(tick, px - 0.8);
                if (!ReferenceEquals(tick.Fill, brush)) tick.Fill = brush;
                tick.Opacity = 0.30 + 0.65 * ((double)(i + 1) / n);
                SetVisIfChanged(tick, Visibility.Visible);
            }
            else
            {
                SetVisIfChanged(tick, Visibility.Collapsed);
            }
        }

        var meanClamped = Math.Clamp(meanMs, -HitErrorMaxRangeMs, HitErrorMaxRangeMs);
        var meanX = centerX + (meanClamped / HitErrorMaxRangeMs) * (centerX - 3.0);
        Canvas.SetLeft(_hitErrorMeanDot, meanX - 2.5);
        var dotBrush = Math.Abs(meanMs) <= 3.0 ? BrushWhiteText : (meanMs < 0 ? BrushCyan : BrushRose);
        if (!ReferenceEquals(_hitErrorMeanDot.Fill, dotBrush)) _hitErrorMeanDot.Fill = dotBrush;

        if (Math.Abs(meanMs) < 1.5)
        {
            SetTextIfChanged(HitErrorSummaryText, $"{meanMs:+0.0;-0.0;0.0}ms");
            if (!ReferenceEquals(HitErrorSummaryText.Foreground, BrushWhiteText)) HitErrorSummaryText.Foreground = BrushWhiteText;
        }
        else if (meanMs < 0)
        {
            SetTextIfChanged(HitErrorSummaryText, $"{meanMs:0.0}ms E");
            if (!ReferenceEquals(HitErrorSummaryText.Foreground, BrushCyan)) HitErrorSummaryText.Foreground = BrushCyan;
        }
        else
        {
            SetTextIfChanged(HitErrorSummaryText, $"+{meanMs:0.0}ms L");
            if (!ReferenceEquals(HitErrorSummaryText.Foreground, BrushRose)) HitErrorSummaryText.Foreground = BrushRose;
        }
    }

    private void UpdateStrainGraphCached(double[] points, double progressRatio)
    {
        var count = points.Length;
        if (count < 2) return;

        // Rebuild Polygon points ONLY when beatmap strain array reference changes (once per song!)
        if (!ReferenceEquals(points, _cachedStrainRef))
        {
            _cachedStrainRef = points;
            _lastStrainPlayheadX = -1;

            var stepX = StrainCanvasWidth / (count - 1);
            var polyPts = new PointCollection(count + 2) { new System.Windows.Point(0, StrainCanvasHeight) };
            for (var i = 0; i < count; i++)
            {
                var y = StrainCanvasHeight - Math.Max(1.5, points[i] * (StrainCanvasHeight - 2.0));
                polyPts.Add(new System.Windows.Point(i * stepX, y));
            }
            polyPts.Add(new System.Windows.Point(StrainCanvasWidth, StrainCanvasHeight));
            polyPts.Freeze();

            _strainUpcomingPoly.Points = polyPts;
            _strainPlayedPoly.Points = polyPts;
        }

        var playheadX = Math.Clamp(progressRatio, 0.0, 1.0) * StrainCanvasWidth;
        if (Math.Abs(playheadX - _lastStrainPlayheadX) < 0.4)
            return;

        _lastStrainPlayheadX = playheadX;
        if (playheadX >= 1.0)
        {
            _strainPlayedClip.Rect = new Rect(0, 0, playheadX, StrainCanvasHeight);
            SetVisIfChanged(_strainPlayedPoly, Visibility.Visible);
            SetVisIfChanged(_strainPlayheadLine, Visibility.Visible);
            Canvas.SetLeft(_strainPlayheadLine, Math.Clamp(playheadX - 0.75, 0, StrainCanvasWidth - 1.5));
        }
        else
        {
            SetVisIfChanged(_strainPlayedPoly, Visibility.Collapsed);
            SetVisIfChanged(_strainPlayheadLine, Visibility.Collapsed);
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
        SetVisIfChanged(DragBanner, Visibility.Collapsed);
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
        _strainPlayedPoly.Fill = _accentSoftBrush;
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

        // Rate-limit Z-order walk to at most every 500ms during steady gameplay
        var behindOsu = false;
        if (!isSecondary && osuHwnd != IntPtr.Zero)
        {
            var nowTick = Environment.TickCount64;
            if (nowTick - _lastZOrderCheckTick >= 500 || x != _lastPosX || y != _lastPosY)
            {
                _lastZOrderCheckTick = nowTick;
                behindOsu = Win32Interop.IsWindowBehind(hwnd, osuHwnd);
            }
        }

        if (!behindOsu && x == _lastPosX && y == _lastPosY && pxW == _lastPosW && pxH == _lastPosH)
            return;

        _lastPosX = x;
        _lastPosY = y;
        _lastPosW = pxW;
        _lastPosH = pxH;

        Win32Interop.SetWindowPos(
            hwnd,
            Win32Interop.HWND_TOPMOST,
            x,
            y,
            0,
            0,
            Win32Interop.SWP_NOSIZE | Win32Interop.SWP_NOACTIVATE | Win32Interop.SWP_SHOWWINDOW);
    }

    private static void SetTextIfChanged(TextBlock tb, string next)
    {
        if (!string.Equals(tb.Text, next, StringComparison.Ordinal))
            tb.Text = next;
    }

    private static void SetVisIfChanged(UIElement el, Visibility next)
    {
        if (el.Visibility != next)
            el.Visibility = next;
    }

    private static int GetStarTier(double sr)
    {
        if (sr < 2.0) return 0;
        if (sr < 2.7) return 1;
        if (sr < 4.0) return 2;
        if (sr < 5.0) return 3;
        if (sr < 6.0) return 4;
        if (sr < 7.0) return 5;
        if (sr < 8.0) return 6;
        return 7;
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
