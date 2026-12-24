namespace OsuBeatOverlay.Core.Models;

public sealed class AppSettings
{
    public string Language { get; set; } = "vi";
    public int AccentHue { get; set; } = 333; // Iconic osu! pink
    public string Hotkey { get; set; } = "Alt+D";
    public bool ShowFloatingHandle { get; set; } = true;
    public string FloatingHandleSide { get; set; } = "right"; // "right" | "left"
    public string ImportMode { get; set; } = "InstantSmart"; // "InstantSmart" | "SilentSongs"
    public bool DefaultNoVideo { get; set; } = true;
    public string PreferredMirror { get; set; } = "auto"; // "auto" | "osudirect" | "sayobot" | "beatconnect" | "nerinyan" | "catboy"
    public int MaxConcurrentDownloads { get; set; } = 3;
    public string ClipboardMode { get; set; } = "Toast"; // "Toast" | "AutoDownload" | "Off"
    public string OsuDirectory { get; set; } = string.Empty;
    public string LazerExecutablePath { get; set; } = string.Empty;
    public bool StartWithWindows { get; set; } = false;
    public bool AutoExitWithOsu { get; set; } = false;
    public bool OnlyRunTosuWithOsu { get; set; } = true;
    public double AudioVolume { get; set; } = 0.45;
    public bool ShowNsfwByDefault { get; set; } = false;
    public string OsuUsername { get; set; } = string.Empty;
    public string ProfileMode { get; set; } = "auto"; // "auto" | "osu" | "taiko" | "fruits" | "mania"

    // Live in-game PP & Hit Counter HUD (via tosu / gosumemory WebSocket)
    public bool LiveHudEnabled { get; set; } = true;
    public string LiveHudToggleHotkey { get; set; } = "Alt+H";
    public bool LiveHudShowPp { get; set; } = true;
    public bool LiveHudShowHits { get; set; } = true;
    public bool LiveHudShowTitle { get; set; } = true;
    public bool LiveHudShowStrainGraph { get; set; } = true;
    public bool LiveHudShowHitError { get; set; } = true;
    public bool LiveHudShowInMenu { get; set; } = false;
    public string LiveHudPosition { get; set; } = "BottomRight"; // TopLeft | TopRight | BottomLeft | BottomRight | Custom
    public double LiveHudCustomXRatio { get; set; } = 0.78;
    public double LiveHudCustomYRatio { get; set; } = 0.82;
    public string LiveHudMonitor { get; set; } = "OsuMonitor"; // OsuMonitor | SecondaryMonitor
    public double LiveHudOpacity { get; set; } = 0.90;
    public string TelemetryEndpoint { get; set; } = "http://127.0.0.1:24050";
    public bool AutoManageTosu { get; set; } = true;
    public string TosuExecutablePath { get; set; } = string.Empty;
    // Advanced opt-in: enables tosu's own In-Game Overlay (ENABLE_INGAME_OVERLAY=true) for Exclusive Fullscreen.
    // Default false to keep 100% zero DLL injection into osu!.exe.
    public bool TosuIngameOverlayEnabled { get; set; } = false;

    // Multiplayer missing beatmap auto-helper & Daily Session goal
    public string MultiplayerMode { get; set; } = "Toast"; // "Toast" | "AutoDownload" | "Off"
    public double DailyPpGoal { get; set; } = 25.0;

    public AppSettings Clone() => new()
    {
        Language = Language,
        AccentHue = Math.Clamp(AccentHue, 0, 360),
        Hotkey = string.IsNullOrWhiteSpace(Hotkey) ? "Alt+D" : Hotkey.Trim(),
        ShowFloatingHandle = ShowFloatingHandle,
        FloatingHandleSide = FloatingHandleSide == "left" ? "left" : "right",
        ImportMode = ImportMode == "SilentSongs" ? "SilentSongs" : "InstantSmart",
        DefaultNoVideo = DefaultNoVideo,
        PreferredMirror = PreferredMirror,
        MaxConcurrentDownloads = Math.Clamp(MaxConcurrentDownloads, 1, 5),
        ClipboardMode = ClipboardMode is "AutoDownload" or "Off" ? ClipboardMode : "Toast",
        OsuDirectory = OsuDirectory?.Trim() ?? string.Empty,
        LazerExecutablePath = LazerExecutablePath?.Trim() ?? string.Empty,
        StartWithWindows = StartWithWindows,
        AutoExitWithOsu = AutoExitWithOsu,
        OnlyRunTosuWithOsu = OnlyRunTosuWithOsu,
        AudioVolume = Math.Clamp(AudioVolume, 0.0, 1.0),
        ShowNsfwByDefault = ShowNsfwByDefault,
        OsuUsername = OsuUsername?.Trim() ?? string.Empty,
        ProfileMode = ProfileMode is "osu" or "taiko" or "fruits" or "mania" ? ProfileMode : "auto",
        LiveHudEnabled = LiveHudEnabled,
        LiveHudToggleHotkey = string.IsNullOrWhiteSpace(LiveHudToggleHotkey) ? "Alt+H" : LiveHudToggleHotkey.Trim(),
        LiveHudShowPp = LiveHudShowPp,
        LiveHudShowHits = LiveHudShowHits,
        LiveHudShowTitle = LiveHudShowTitle,
        LiveHudShowStrainGraph = LiveHudShowStrainGraph,
        LiveHudShowHitError = LiveHudShowHitError,
        LiveHudShowInMenu = LiveHudShowInMenu,
        LiveHudPosition = LiveHudPosition is "TopLeft" or "TopRight" or "BottomLeft" or "BottomRight" or "Custom" ? LiveHudPosition : "BottomRight",
        LiveHudCustomXRatio = Math.Clamp(LiveHudCustomXRatio, 0.0, 1.0),
        LiveHudCustomYRatio = Math.Clamp(LiveHudCustomYRatio, 0.0, 1.0),
        LiveHudMonitor = LiveHudMonitor == "SecondaryMonitor" ? "SecondaryMonitor" : "OsuMonitor",
        LiveHudOpacity = Math.Clamp(LiveHudOpacity, 0.35, 1.0),
        TelemetryEndpoint = string.IsNullOrWhiteSpace(TelemetryEndpoint) ? "http://127.0.0.1:24050" : TelemetryEndpoint.Trim().TrimEnd('/'),
        AutoManageTosu = AutoManageTosu,
        TosuExecutablePath = TosuExecutablePath?.Trim() ?? string.Empty,
        TosuIngameOverlayEnabled = TosuIngameOverlayEnabled,
        MultiplayerMode = MultiplayerMode is "AutoDownload" or "Off" ? MultiplayerMode : "Toast",
        DailyPpGoal = Math.Clamp(DailyPpGoal, 0.0, 5000.0),
    };
}
