using OsuBeatOverlay.Core.Models;

namespace OsuBeatOverlay.Core.Services;

/// <summary>
/// Watches live telemetry while in Multiplayer lobbies (states 11-14) and detects when the host
/// selects a beatmapset that is not present in the player's local Songs/ library.
/// </summary>
public sealed class MultiplayerWatcherService
{
    private readonly object _lock = new();
    private readonly HashSet<long> _notifiedSetIds = [];
    private long _lastObservedSetId;
    private DateTimeOffset _lastNotifiedAt = DateTimeOffset.MinValue;

    public event Action<long, long>? MissingBeatmapDetected;

    public void OnTelemetry(
        LiveGameplayTelemetry telemetry,
        string multiplayerMode,
        Func<long, bool> isOwned,
        Func<long, bool> isAlreadyQueuedOrDownloading)
    {
        if (!telemetry.Connected ||
            string.Equals(multiplayerMode, "Off", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (!telemetry.IsInMultiplayer)
        {
            lock (_lock)
            {
                _lastObservedSetId = 0;
            }
            return;
        }

        var setId = telemetry.BeatmapsetId;
        var bmId = telemetry.BeatmapId;
        if (setId <= 0)
            return;

        if (isOwned(setId) || isAlreadyQueuedOrDownloading(setId))
        {
            lock (_lock)
            {
                _lastObservedSetId = setId;
            }
            return;
        }

        lock (_lock)
        {
            if (_lastObservedSetId == setId || _notifiedSetIds.Contains(setId))
                return;

            // Gentle cooldown so rapid host map scrolling doesn't flood requests
            if ((DateTimeOffset.UtcNow - _lastNotifiedAt).TotalMilliseconds < 1500)
                return;

            _lastObservedSetId = setId;
            _notifiedSetIds.Add(setId);
            _lastNotifiedAt = DateTimeOffset.UtcNow;
        }

        MissingBeatmapDetected?.Invoke(setId, bmId);
    }

    public void ClearHistory()
    {
        lock (_lock)
        {
            _notifiedSetIds.Clear();
            _lastObservedSetId = 0;
        }
    }
}
