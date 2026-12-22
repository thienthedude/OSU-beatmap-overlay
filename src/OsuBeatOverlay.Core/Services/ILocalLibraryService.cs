using OsuBeatOverlay.Core.Models;

namespace OsuBeatOverlay.Core.Services;

/// <summary>
/// Abstraction over osu! local beatmap & score storage so osu! (stable) uses Songs/ + osu!.db/scores.db
/// while osu! (lazer) uses read-only Realm snapshots of client.realm without pulling Realm into the Stable binary.
/// </summary>
public interface ILocalLibraryService : IDisposable
{
    event Action<int>? LibraryChanged;

    bool IsLazerEdition { get; }
    string ResolvedOsuDirectory { get; }
    string ResolvedSongsDirectory { get; }
    int OwnedCount { get; }

    bool IsOwned(long beatmapsetId);
    IReadOnlyCollection<long> GetOwnedIds();
    void MarkOwned(long beatmapsetId);

    void Configure(string? configuredOsuDir, string? configuredExecutablePath = null);
    void UpdateFromOsuExecutable(string? osuExePath);
    void RefreshPathsAndScan();
    void RescanNow();

    string? GetOsuExecutablePath();
    string DetectOsuUsername();
    bool DetectOsuFullscreenFromCfg();

    List<LocalRecentPlayItem> ReadRecentLocalScores(int limit = 30);
    LocalRecentPlayItem? FindBestLocalScoreForBeatmap(
        long beatmapId,
        string? beatmapChecksum,
        int modeInt,
        string? preferredUsername = null);
}
