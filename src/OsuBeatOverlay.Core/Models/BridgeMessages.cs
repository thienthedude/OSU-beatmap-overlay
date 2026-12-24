using System.Text.Json;

namespace OsuBeatOverlay.Core.Models;

public sealed class RpcRequest
{
    public string Id { get; set; } = string.Empty;
    public string Method { get; set; } = string.Empty;
    public JsonElement? Params { get; set; }
}

public sealed class RpcResponse
{
    public string Type { get; } = "rpc_response";
    public string Id { get; set; } = string.Empty;
    public bool Ok { get; set; }
    public object? Result { get; set; }
    public string? Error { get; set; }
}

public sealed class HostEventMessage
{
    public string Type { get; } = "host_event";
    public string Event { get; set; } = string.Empty;
    public object? Payload { get; set; }
}

public sealed class HostStatusPayload
{
    public string Edition { get; set; } = "stable"; // "stable" | "lazer"
    public string ResolvedLazerExecutablePath { get; set; } = string.Empty;
    public string ResolvedOsuExecutablePath { get; set; } = string.Empty;
    public bool LaunchShortcutExists { get; set; }
    public string LaunchShortcutPath { get; set; } = string.Empty;
    public bool TaskTriggerInstalled { get; set; }
    public string TaskTriggerName { get; set; } = string.Empty;
    public bool AutoExitActiveForSession { get; set; }
    public bool TosuWaitingForOsu { get; set; }
    public string TosuVersion { get; set; } = string.Empty;
    public bool OsuRunning { get; set; }
    public bool OsuPlayingMap { get; set; }
    public string? CurrentPlayingTitle { get; set; }
    public bool StandaloneMode { get; set; }
    public string ResolvedOsuDirectory { get; set; } = string.Empty;
    public int OwnedBeatmapsetCount { get; set; }
    public int PendingImportCount { get; set; }
    public string HotkeyError { get; set; } = string.Empty;
    public string HudHotkeyError { get; set; } = string.Empty;
    public bool LiveHudQuickHidden { get; set; }
    public bool LiveHudDragUnlocked { get; set; }
    public bool TelemetryConnected { get; set; }
    public string TelemetrySource { get; set; } = string.Empty;
    public bool TosuManagedByApp { get; set; }
    public bool TosuRunning { get; set; }
    public string ResolvedTosuPath { get; set; } = string.Empty;
    public string TosuError { get; set; } = string.Empty;
    public bool OsuExclusiveFullscreen { get; set; }
    public int MonitorCount { get; set; } = 1;
    public bool TosuIngameOverlayActive { get; set; }
    public string TosuIngameOverlayUrl { get; set; } = string.Empty;

    // Live beatmap & country context from tosu (for 1-click Beatmap Country Ranking)
    public long CurrentBeatmapId { get; set; }
    public long CurrentBeatmapsetId { get; set; }
    public string CurrentBeatmapChecksum { get; set; } = string.Empty;
    public string CurrentBeatmapTitle { get; set; } = string.Empty;
    public string CurrentBeatmapArtist { get; set; } = string.Empty;
    public string CurrentBeatmapVersion { get; set; } = string.Empty;
    public int CurrentBeatmapModeInt { get; set; }
    public string DetectedCountryCode { get; set; } = string.Empty;
    public string InGameLeaderboardType { get; set; } = string.Empty;
    public int InGameRank { get; set; }
}
