namespace OsuBeatOverlay.Core.Models;

public sealed class BeatmapRankScoreEntry
{
    public int GlobalRank { get; set; }
    public int CountryRank { get; set; }
    public long UserId { get; set; }
    public string Username { get; set; } = string.Empty;
    public string AvatarUrl { get; set; } = string.Empty;
    public string CountryCode { get; set; } = string.Empty;
    public string CountryName { get; set; } = string.Empty;
    public long Score { get; set; }
    public double Accuracy { get; set; }
    public double? Pp { get; set; }
    public int MaxCombo { get; set; }
    public string Rank { get; set; } = "A";
    public List<string> Mods { get; set; } = [];
    public int CountGeki { get; set; }
    public int Count300 { get; set; }
    public int CountKatu { get; set; }
    public int Count100 { get; set; }
    public int Count50 { get; set; }
    public int CountMiss { get; set; }
    public string EndedAt { get; set; } = string.Empty;
    public bool IsCurrentUser { get; set; }
    public string SourceTag { get; set; } = "online"; // "online" | "tosu" | "local"
}

public sealed class BeatmapCountryRankingRequest
{
    public long BeatmapId { get; set; }
    public long BeatmapsetId { get; set; }
    public string BeatmapChecksum { get; set; } = string.Empty;
    public string Mode { get; set; } = "osu";
    public string CountryCode { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public bool ClassicOnly { get; set; } = true;
    public bool ForceRefresh { get; set; }
}

public sealed class BeatmapCountryRankingResult
{
    public long BeatmapId { get; set; }
    public long BeatmapsetId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Artist { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string Mode { get; set; } = "osu";
    public int ModeInt { get; set; }
    public string CountryCode { get; set; } = "VN";
    public bool ClassicOnly { get; set; } = true;
    public string Source { get; set; } = "osu-public-top50"; // "osu-public-top50" | "tosu-ingame-country" | "mixed"
    public int TotalGlobalFetched { get; set; }
    public List<BeatmapRankScoreEntry> CountryScores { get; set; } = [];
    public List<BeatmapRankScoreEntry> GlobalScores { get; set; } = [];
    public BeatmapRankScoreEntry? MyBestScore { get; set; }
    public int? MyCountryRank { get; set; }
    public int? MyGlobalRank { get; set; }
    public string MyRankSource { get; set; } = "not_played"; // "top50_match" | "tosu_ingame_country" | "local_pb" | "not_played"
    public long? PointsToNextCountryRank { get; set; }
    public string? NextCountryTargetName { get; set; }
    public int? NextCountryTargetRank { get; set; }
    public long? PointsToTop50Global { get; set; }
    public long? Top50CutoffScore { get; set; }
    public bool HasTosuCountryData { get; set; }
    public string? Error { get; set; }
}
