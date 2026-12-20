namespace OsuBeatOverlay.Core.Models;

public static class DownloadStatuses
{
    public const string Queued = "Queued";
    public const string Downloading = "Downloading";
    public const string WaitingForGameplayEnd = "WaitingForGameplayEnd";
    public const string Importing = "Importing";
    public const string Completed = "Completed";
    public const string Failed = "Failed";
    public const string Cancelled = "Cancelled";
}

public sealed class DownloadRequest
{
    public long BeatmapsetId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Artist { get; set; } = string.Empty;
    public string Creator { get; set; } = string.Empty;
    public string CoverUrl { get; set; } = string.Empty;
    public bool? NoVideo { get; set; }
}

public sealed class DownloadTaskItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public long BeatmapsetId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Artist { get; set; } = string.Empty;
    public string Creator { get; set; } = string.Empty;
    public string CoverUrl { get; set; } = string.Empty;
    public bool NoVideo { get; set; }
    public string Status { get; set; } = DownloadStatuses.Queued;
    public double Progress { get; set; }
    public long BytesReceived { get; set; }
    public long? TotalBytes { get; set; }
    public double SpeedBytesPerSec { get; set; }
    public string ActiveMirror { get; set; } = string.Empty;
    public string? ErrorMessage { get; set; }
    public string? SavedFilePath { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DownloadTaskItem Clone() => new()
    {
        Id = Id,
        BeatmapsetId = BeatmapsetId,
        Title = Title,
        Artist = Artist,
        Creator = Creator,
        CoverUrl = CoverUrl,
        NoVideo = NoVideo,
        Status = Status,
        Progress = Progress,
        BytesReceived = BytesReceived,
        TotalBytes = TotalBytes,
        SpeedBytesPerSec = SpeedBytesPerSec,
        ActiveMirror = ActiveMirror,
        ErrorMessage = ErrorMessage,
        SavedFilePath = SavedFilePath,
        CreatedAt = CreatedAt,
    };
}
