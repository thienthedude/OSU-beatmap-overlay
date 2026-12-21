using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using OsuBeatOverlay.App.Native;
using OsuBeatOverlay.Core.Models;
using OsuBeatOverlay.Core.Native;

namespace OsuBeatOverlay.App.Windows;

public partial class ClipboardToastWindow : Window
{
    private readonly DispatcherTimer _autoHideTimer;
    private BeatmapsetItem? _currentItem;
    private bool _isShowing;

    public event Action<BeatmapsetItem>? DownloadRequested;
    public event Action<BeatmapsetItem>? InspectRequested;

    public ClipboardToastWindow()
    {
        InitializeComponent();
        _autoHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        _autoHideTimer.Tick += (_, _) =>
        {
            _autoHideTimer.Stop();
            Hide();
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        Win32Interop.ApplyExtendedStyle(hwnd, Win32Interop.WS_EX_TOOLWINDOW | Win32Interop.WS_EX_NOACTIVATE);
    }

    public void ShowBeatmap(
        BeatmapsetItem item,
        OsuWindowState osuState,
        string language,
        int accentHue = 333,
        bool isMultiplayerMissing = false)
    {
        _currentItem = item;
        var isEn = string.Equals(language, "en", StringComparison.OrdinalIgnoreCase);

        // Apply dynamic Accent Hue (use vibrant cyan-indigo tint for Multiplayer missing map alerts)
        var effectiveHue = isMultiplayerMissing ? 196 : accentHue;
        var accent = LiveHudWindow.HslToColor(effectiveHue, 0.85, 0.64);
        var bg = LiveHudWindow.HslToColor(effectiveHue, 0.16, 0.10);
        ToastCard.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xF5, bg.R, bg.G, bg.B));
        ToastCard.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(0xCC, accent.R, accent.G, accent.B));
        HeaderLabel.Foreground = new SolidColorBrush(accent);
        DownloadButton.Background = new SolidColorBrush(accent);
        CountdownBar.Fill = new SolidColorBrush(accent);

        HeaderLabel.Text = isMultiplayerMissing
            ? (isEn ? "Multiplayer · Missing Beatmap" : "Phòng Multi · Thiếu beatmap")
            : (isEn ? "osu! beatmap link detected" : "Phát hiện link beatmap osu!");
        TitleText.Text = $"{item.Artist} - {item.Title}";
        SubtitleText.Text = isEn
            ? $"by {item.Creator} · {item.Beatmaps.Count} diffs" + (item.Owned ? " · Owned" : "")
            : $"Mapper: {item.Creator} · {item.Beatmaps.Count} diffs" + (item.Owned ? " · Đã có" : "");
        InspectButton.Content = isEn ? "Inspect" : "Chi tiết";
        DownloadButton.Content = isMultiplayerMissing
            ? (isEn ? "Download & Import" : "Tải & nạp ngay")
            : (isEn ? "Download" : "Tải ngay");

        if (item.MaxStars > 0)
        {
            var srPart = item.MinStars > 0 && Math.Abs(item.MaxStars - item.MinStars) >= 0.05
                ? $"★ {item.MinStars:0.0}–{item.MaxStars:0.0}"
                : $"★ {item.MaxStars:0.00}";
            MetaChipText.Text = item.MaxSsPp > 0 ? $"{srPart} · ~{Math.Round(item.MaxSsPp)}pp" : srPart;
        }
        else
        {
            MetaChipText.Text = string.Empty;
        }

        // Load rounded cover thumbnail asynchronously
        try
        {
            var thumbUrl = !string.IsNullOrWhiteSpace(item.Covers.List)
                ? item.Covers.List
                : $"https://assets.ppy.sh/beatmaps/{item.Id}/covers/list.jpg";
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(thumbUrl, UriKind.Absolute);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            CoverImage.Source = bmp;
        }
        catch
        {
            CoverImage.Source = null;
        }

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

        PositionToast(osuState);
        StartCountdown();
    }

    private void StartCountdown()
    {
        _autoHideTimer.Stop();
        _autoHideTimer.Start();
        CountdownScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        CountdownScale.ScaleX = 1.0;
        CountdownScale.BeginAnimation(
            ScaleTransform.ScaleXProperty,
            new DoubleAnimation(1.0, 0.0, TimeSpan.FromSeconds(8)));
    }

    private void PositionToast(OsuWindowState osuState)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
            return;

        var dpi = Win32Interop.GetDpiForWindow(hwnd);
        var scale = dpi > 0 ? dpi / 96.0 : 1.0;
        var pxW = (int)Math.Round(Width * scale);
        var pxH = (int)Math.Round(Height * scale);
        var margin = (int)Math.Round(20 * scale);

        int x, y;
        if (osuState.IsRunning && !osuState.IsMinimized && osuState.Width >= 400 && osuState.Height >= 300)
        {
            x = osuState.Left + osuState.Width - pxW - margin;
            y = osuState.Top + osuState.Height - pxH - margin;
        }
        else
        {
            var wa = SystemParameters.WorkArea;
            x = (int)Math.Round((wa.Right - Width - 20) * scale);
            y = (int)Math.Round((wa.Bottom - Height - 20) * scale);
        }

        Win32Interop.SetWindowPos(
            hwnd,
            Win32Interop.HWND_TOPMOST,
            x,
            y,
            pxW,
            pxH,
            Win32Interop.SWP_NOACTIVATE | Win32Interop.SWP_SHOWWINDOW);
    }

    private void OnDownloadClicked(object sender, RoutedEventArgs e)
    {
        _autoHideTimer.Stop();
        Hide();
        if (_currentItem is not null)
            DownloadRequested?.Invoke(_currentItem);
    }

    private void OnInspectClicked(object sender, RoutedEventArgs e)
    {
        _autoHideTimer.Stop();
        Hide();
        if (_currentItem is not null)
            InspectRequested?.Invoke(_currentItem);
    }

    private void OnDismissClicked(object sender, RoutedEventArgs e)
    {
        _autoHideTimer.Stop();
        Hide();
    }

    private void OnToastMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _autoHideTimer.Stop();
        CountdownScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
    }

    private void OnToastMouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        StartCountdown();
    }
}
