namespace OsuBeatOverlay.Core.Models;

public sealed class BeatmapCovers
{
    public string Cover { get; set; } = string.Empty;
    public string Cover2x { get; set; } = string.Empty;
    public string Card { get; set; } = string.Empty;
    public string Card2x { get; set; } = string.Empty;
    public string List { get; set; } = string.Empty;
    public string Slimcover { get; set; } = string.Empty;

    public static BeatmapCovers FromSetId(long setId) => new()
    {
        Cover = $"https://assets.ppy.sh/beatmaps/{setId}/covers/cover.jpg",
        Cover2x = $"https://assets.ppy.sh/beatmaps/{setId}/covers/cover@2x.jpg",
        Card = $"https://assets.ppy.sh/beatmaps/{setId}/covers/card.jpg",
        Card2x = $"https://assets.ppy.sh/beatmaps/{setId}/covers/card@2x.jpg",
        List = $"https://assets.ppy.sh/beatmaps/{setId}/covers/list.jpg",
        Slimcover = $"https://assets.ppy.sh/beatmaps/{setId}/covers/slimcover.jpg",
    };
}

public sealed class BeatmapDifficulty
{
    public long Id { get; set; }
    public long BeatmapsetId { get; set; }
    public string Version { get; set; } = string.Empty;
    public string Mode { get; set; } = "osu";
    public int ModeInt { get; set; }
    public double DifficultyRating { get; set; }
    public int TotalLength { get; set; }
    public int HitLength { get; set; }
    public double Ar { get; set; }
    public double Cs { get; set; }
    public double Od { get; set; }
    public double Hp { get; set; }
    public double Bpm { get; set; }
    public int? MaxCombo { get; set; }
    public int CountCircles { get; set; }
    public int CountSliders { get; set; }
    public int CountSpinners { get; set; }
    public long Playcount { get; set; }
    public long Passcount { get; set; }
    public string Status { get; set; } = string.Empty;
    public double EstimatedSsPp { get; set; }
}

public sealed class BeatmapsetItem
{
    public long Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string TitleUnicode { get; set; } = string.Empty;
    public string Artist { get; set; } = string.Empty;
    public string ArtistUnicode { get; set; } = string.Empty;
    public string Creator { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public string Tags { get; set; } = string.Empty;
    public string Status { get; set; } = "ranked";
    public int Ranked { get; set; }
    public double Bpm { get; set; }
    public long FavouriteCount { get; set; }
    public long PlayCount { get; set; }
    public bool Nsfw { get; set; }
    public bool Video { get; set; }
    public bool Storyboard { get; set; }
    public string PreviewUrl { get; set; } = string.Empty;
    public string? RankedDate { get; set; }
    public string? LastUpdated { get; set; }
    public int GenreId { get; set; }
    public int LanguageId { get; set; }
    public BeatmapCovers Covers { get; set; } = new();
    public List<BeatmapDifficulty> Beatmaps { get; set; } = new();
    public double MinStars { get; set; }
    public double MaxStars { get; set; }
    public double MaxSsPp { get; set; }
    public bool Owned { get; set; }
    public string SourceMirror { get; set; } = string.Empty;
}

public sealed class BeatmapSearchQuery
{
    public string Query { get; set; } = string.Empty;
    public int? Mode { get; set; } // null = all, 0=osu, 1=taiko, 2=catch, 3=mania
    public string Status { get; set; } = "leaderboard"; // leaderboard | ranked | qualified | loved | pending | wip | graveyard | any
    public string Sort { get; set; } = "ranked_desc";
    public int Offset { get; set; } = 0;
    public int Limit { get; set; } = 24;

    // Advanced filters
    public double? MinStars { get; set; }
    public double? MaxStars { get; set; }
    public double? MinBpm { get; set; }
    public double? MaxBpm { get; set; }
    public double? MinAr { get; set; }
    public double? MaxAr { get; set; }
    public double? MinCs { get; set; }
    public double? MaxCs { get; set; }
    public double? MinOd { get; set; }
    public double? MaxOd { get; set; }
    public double? MinHp { get; set; }
    public double? MaxHp { get; set; }
    public int? MinLength { get; set; }
    public int? MaxLength { get; set; }
    public int? GenreId { get; set; }
    public int? LanguageId { get; set; }
    public bool IncludeNsfw { get; set; } = false;
    public bool HideOwned { get; set; } = false;

    public bool HasLocalPostFilters =>
        MinStars.HasValue || MaxStars.HasValue ||
        MinBpm.HasValue || MaxBpm.HasValue ||
        MinAr.HasValue || MaxAr.HasValue ||
        MinCs.HasValue || MaxCs.HasValue ||
        MinOd.HasValue || MaxOd.HasValue ||
        MinHp.HasValue || MaxHp.HasValue ||
        MinLength.HasValue || MaxLength.HasValue ||
        GenreId.HasValue || LanguageId.HasValue ||
        !IncludeNsfw || HideOwned ||
        Status == "leaderboard";
}

public sealed class BeatmapSearchResult
{
    public List<BeatmapsetItem> Items { get; set; } = new();
    public bool HasMore { get; set; }
    public int NextOffset { get; set; }
    public string MirrorUsed { get; set; } = string.Empty;
    public bool DirectMatch { get; set; }
    public string? Error { get; set; }
}
