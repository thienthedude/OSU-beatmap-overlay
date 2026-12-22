using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OsuBeatOverlay.App.Services;

public sealed class TrayIconManager : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _openOverlayItem;
    private readonly ToolStripMenuItem _standaloneItem;
    private readonly ToolStripMenuItem _openSongsItem;
    private readonly ToolStripMenuItem _rescanSongsItem;
    private readonly ToolStripMenuItem _exitItem;
    private readonly Icon _generatedIcon;

    public event Action? OpenOverlayRequested;
    public event Action? OpenStandaloneRequested;
    public event Action? OpenSongsFolderRequested;
    public event Action? RescanSongsRequested;
    public event Action? ExitRequested;

#if OSU_LAZER
    private const string ProductDisplayName = "OsuBeatOverlay Lazer";
#else
    private const string ProductDisplayName = "OsuBeatOverlay";
#endif

    public TrayIconManager()
    {
        _generatedIcon = CreateOsuOverlayIcon();

        _openOverlayItem = new ToolStripMenuItem($"Mở {ProductDisplayName}") { Font = new Font("Segoe UI", 9F, FontStyle.Bold) };
        _standaloneItem = new ToolStripMenuItem("Mở chế độ cửa sổ độc lập");
#if OSU_LAZER
        _openSongsItem = new ToolStripMenuItem("Mở thư mục dữ liệu osu!lazer");
        _rescanSongsItem = new ToolStripMenuItem("Quét lại thư viện client.realm");
#else
        _openSongsItem = new ToolStripMenuItem("Mở thư mục Songs/");
        _rescanSongsItem = new ToolStripMenuItem("Quét lại thư mục Songs/");
#endif
        _exitItem = new ToolStripMenuItem("Thoát");

        _openOverlayItem.Click += (_, _) => OpenOverlayRequested?.Invoke();
        _standaloneItem.Click += (_, _) => OpenStandaloneRequested?.Invoke();
        _openSongsItem.Click += (_, _) => OpenSongsFolderRequested?.Invoke();
        _rescanSongsItem.Click += (_, _) => RescanSongsRequested?.Invoke();
        _exitItem.Click += (_, _) => ExitRequested?.Invoke();

        var menu = new ContextMenuStrip();
        menu.Items.Add(_openOverlayItem);
        menu.Items.Add(_standaloneItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_openSongsItem);
        menu.Items.Add(_rescanSongsItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = _generatedIcon,
            Text = $"{ProductDisplayName} — Bấm phím tắt trong osu! để tải map",
            Visible = true,
            ContextMenuStrip = menu,
        };
        _notifyIcon.DoubleClick += (_, _) => OpenOverlayRequested?.Invoke();
    }

    public void UpdateLanguage(string language, string hotkey)
    {
        var isEn = string.Equals(language, "en", StringComparison.OrdinalIgnoreCase);
        _openOverlayItem.Text = isEn ? $"Open Overlay ({hotkey})" : $"Mở Overlay ({hotkey})";
        _standaloneItem.Text = isEn ? "Open Standalone Window" : "Mở chế độ cửa sổ độc lập";
#if OSU_LAZER
        _openSongsItem.Text = isEn ? "Open osu!lazer Data Folder" : "Mở thư mục dữ liệu osu!lazer";
        _rescanSongsItem.Text = isEn ? "Rescan client.realm Library" : "Quét lại thư viện client.realm";
#else
        _openSongsItem.Text = isEn ? "Open Songs/ Folder" : "Mở thư mục Songs/";
        _rescanSongsItem.Text = isEn ? "Rescan Songs/ Library" : "Quét lại thư mục Songs/";
#endif
        _exitItem.Text = isEn ? "Exit" : "Thoát";

        var tip = $"{ProductDisplayName} ({hotkey})";
        _notifyIcon.Text = tip.Length > 63 ? tip[..63] : tip;
    }

    public void ShowStartupBalloon(string language, string hotkey)
    {
        var isEn = string.Equals(language, "en", StringComparison.OrdinalIgnoreCase);
        _notifyIcon.ShowBalloonTip(
            3500,
            ProductDisplayName,
            isEn
                ? $"Running in System Tray. Press {hotkey} inside osu! to open the beatmap downloader."
                : $"Đang chạy ngầm dưới System Tray. Bấm {hotkey} trong osu! để mở bảng tải map.",
            ToolTipIcon.Info);
    }

    private static Icon CreateOsuOverlayIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        // Iconic osu! pink circle (Stable) or Lazer magenta-cyan circle (Lazer) with white ring and download arrow
#if OSU_LAZER
        using (var bgBrush = new LinearGradientBrush(new Rectangle(1, 1, 30, 30), Color.FromArgb(244, 114, 182), Color.FromArgb(56, 189, 248), 45f))
#else
        using (var bgBrush = new LinearGradientBrush(new Rectangle(1, 1, 30, 30), Color.FromArgb(255, 102, 171), Color.FromArgb(215, 62, 140), 45f))
#endif
        {
            g.FillEllipse(bgBrush, 2, 2, 28, 28);
        }

        using (var ringPen = new Pen(Color.White, 2.2f))
        {
            g.DrawEllipse(ringPen, 3, 3, 26, 26);
        }

        using (var arrowPen = new Pen(Color.White, 2.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            g.DrawLine(arrowPen, 16, 9, 16, 20);
            g.DrawLines(arrowPen, new[] { new PointF(11.5f, 16.5f), new PointF(16f, 21f), new PointF(20.5f, 16.5f) });
            g.DrawLine(arrowPen, 11, 23.5f, 21, 23.5f);
        }

        var hIcon = bmp.GetHicon();
        return Icon.FromHandle(hIcon);
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _generatedIcon.Dispose();
    }
}
