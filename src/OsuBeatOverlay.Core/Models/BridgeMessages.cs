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
}
