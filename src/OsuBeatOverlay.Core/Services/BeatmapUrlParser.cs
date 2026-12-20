using System.Text.RegularExpressions;

namespace OsuBeatOverlay.Core.Services;

public sealed record ParsedBeatmapReference(long? BeatmapsetId, long? BeatmapId, string RawInput)
{
    public bool IsValid => BeatmapsetId.HasValue || BeatmapId.HasValue;
}

public static partial class BeatmapUrlParser
{
    // Matches:
    // https://osu.ppy.sh/beatmapsets/39804#osu/129891
    // https://osu.ppy.sh/beatmapsets/39804
    // https://osu.ppy.sh/s/39804
    // https://old.ppy.sh/s/39804
    // osu://s/39804 or osu://dl/39804
    [GeneratedRegex(@"(?:https?://(?:osu|old)\.ppy\.sh/(?:beatmapsets|s)/|osu://(?:s|dl)/)(\d+)(?:#[a-z]+/(\d+))?", RegexOptions.IgnoreCase)]
    private static partial Regex BeatmapsetUrlRegex();

    // Matches:
    // https://osu.ppy.sh/beatmaps/129891
    // https://osu.ppy.sh/b/129891
    // https://old.ppy.sh/b/129891
    // osu://b/129891
    [GeneratedRegex(@"(?:https?://(?:osu|old)\.ppy\.sh/(?:beatmaps|b)/|osu://b/)(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex BeatmapUrlRegex();

    // Matches explicit shorthand in search bar like "s/39804", "b/129891", "#39804", or a raw 3-9 digit ID
    [GeneratedRegex(@"^(?:s/|set:|#)(\d{1,9})$", RegexOptions.IgnoreCase)]
    private static partial Regex SearchSetShorthandRegex();

    [GeneratedRegex(@"^(?:b/|map:)(\d{1,9})$", RegexOptions.IgnoreCase)]
    private static partial Regex SearchBeatmapShorthandRegex();

    [GeneratedRegex(@"^\d{3,9}$")]
    private static partial Regex PureIdRegex();

    /// <summary>
    /// Strict parser for Clipboard Watcher: only recognizes explicit osu.ppy.sh / old.ppy.sh / osu:// links.
    /// </summary>
    public static bool TryParseClipboardUrl(string? text, out ParsedBeatmapReference? reference)
    {
        reference = null;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var trimmed = text.Trim();
        if (trimmed.Length > 512)
            return false;

        var setMatch = BeatmapsetUrlRegex().Match(trimmed);
        if (setMatch.Success && long.TryParse(setMatch.Groups[1].Value, out var setId))
        {
            long? bmId = null;
            if (setMatch.Groups[2].Success && long.TryParse(setMatch.Groups[2].Value, out var parsedBm))
                bmId = parsedBm;

            reference = new ParsedBeatmapReference(setId, bmId, setMatch.Value);
            return true;
        }

        var bmMatch = BeatmapUrlRegex().Match(trimmed);
        if (bmMatch.Success && long.TryParse(bmMatch.Groups[1].Value, out var onlyBmId))
        {
            reference = new ParsedBeatmapReference(null, onlyBmId, bmMatch.Value);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Flexible parser for the Search input box: supports full osu! URLs, s/ID, b/ID, or a bare beatmapset ID.
    /// </summary>
    public static bool TryParseSearchReference(string? input, out ParsedBeatmapReference? reference)
    {
        if (TryParseClipboardUrl(input, out reference))
            return true;

        reference = null;
        if (string.IsNullOrWhiteSpace(input))
            return false;

        var trimmed = input.Trim();

        var setShort = SearchSetShorthandRegex().Match(trimmed);
        if (setShort.Success && long.TryParse(setShort.Groups[1].Value, out var setId))
        {
            reference = new ParsedBeatmapReference(setId, null, trimmed);
            return true;
        }

        var bmShort = SearchBeatmapShorthandRegex().Match(trimmed);
        if (bmShort.Success && long.TryParse(bmShort.Groups[1].Value, out var bmId))
        {
            reference = new ParsedBeatmapReference(null, bmId, trimmed);
            return true;
        }

        if (PureIdRegex().IsMatch(trimmed) && long.TryParse(trimmed, out var pureId))
        {
            reference = new ParsedBeatmapReference(pureId, null, trimmed);
            return true;
        }

        return false;
    }
}
