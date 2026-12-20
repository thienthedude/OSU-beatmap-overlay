using System.Text.RegularExpressions;

namespace OsuBeatOverlay.Core.Native;

public sealed record OsuWindowState(
    bool IsRunning,
    bool IsForeground,
    bool IsMinimized,
    bool IsPlayingMap,
    string? CurrentPlayingTitle,
    string? OsuExecutablePath,
    int Left,
    int Top,
    int Width,
    int Height)
{
    public static OsuWindowState NotRunning { get; } = new(false, false, false, false, null, null, 0, 0, 0, 0);
}

public static partial class OsuTitleParser
{
    // osu! stable titles:
    // Menu / Song Select / Multi Lobby: "osu!" or "osu!cuttingedge" or "osu!beta"
    // Playing / Replay: "osu!  - Artist - Title [Diff]" (two spaces before dash) or "osu! - Artist - Title [Diff]"
    [GeneratedRegex(@"^osu!(?:cuttingedge|beta|tourney)?\s+-\s+(.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex PlayingTitleRegex();

    public static bool TryParsePlayingMap(string? windowTitle, out string? mapTitle)
    {
        mapTitle = null;
        if (string.IsNullOrWhiteSpace(windowTitle))
            return false;

        var trimmed = windowTitle.Trim();
        var match = PlayingTitleRegex().Match(trimmed);
        if (!match.Success)
            return false;

        var extracted = match.Groups[1].Value.Trim();
        if (string.IsNullOrEmpty(extracted))
            return false;

        mapTitle = extracted;
        return true;
    }
}
