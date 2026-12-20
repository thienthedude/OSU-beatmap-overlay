namespace OsuBeatOverlay.Core.Models;

public sealed class OsuUserGradeCounts
{
    public int Ssh { get; set; }
    public int Ss { get; set; }
    public int Sh { get; set; }
    public int S { get; set; }
    public int A { get; set; }
}

public sealed class OsuUserProfile
{
    public long Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string AvatarUrl { get; set; } = string.Empty;
    public string CoverUrl { get; set; } = string.Empty;
    public string CountryCode { get; set; } = string.Empty;
    public string CountryName { get; set; } = string.Empty;
    public string Mode { get; set; } = "osu";
    public string DefaultPlaymode { get; set; } = "osu";
    public bool IsSupporter { get; set; }
    public bool IsOnline { get; set; }
    public string? Title { get; set; }
    public string? JoinDate { get; set; }

    public int? GlobalRank { get; set; }
    public int? CountryRank { get; set; }
    public int? HighestRank { get; set; }
    public double Pp { get; set; }
    public double HitAccuracy { get; set; }
    public long PlayCount { get; set; }
    public long PlayTimeSeconds { get; set; }
    public long RankedScore { get; set; }
    public long TotalScore { get; set; }
    public int MaxCombo { get; set; }
    public int LevelCurrent { get; set; }
    public int LevelProgress { get; set; }
    public OsuUserGradeCounts GradeCounts { get; set; } = new();
    public List<int> RankHistory { get; set; } = new();
}

public sealed class OsuScoreItem
{
    public long Id { get; set; }
    public long BeatmapId { get; set; }
    public long BeatmapsetId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Artist { get; set; } = string.Empty;
    public string Creator { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string CoverUrl { get; set; } = string.Empty;
    public string PreviewUrl { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string Mode { get; set; } = "osu";
    public int ModeInt { get; set; }
    public double DifficultyRating { get; set; }
    public double Bpm { get; set; }
    public int TotalLength { get; set; }

    public string Rank { get; set; } = "F";
    public bool Passed { get; set; }
    public bool Perfect { get; set; }
    public double? Pp { get; set; }
    public double Accuracy { get; set; } // 0..100 percentage
    public long Score { get; set; }
    public int MaxCombo { get; set; }
    public List<string> Mods { get; set; } = new();
    public int CountGeki { get; set; } // Mania 300g / perfect
    public int Count300 { get; set; }
    public int CountKatu { get; set; } // Mania 200 / good
    public int Count100 { get; set; }
    public int Count50 { get; set; }
    public int CountMiss { get; set; }
    public string EndedAt { get; set; } = string.Empty;
    public bool Owned { get; set; }
}

public sealed class LocalRecentPlayItem
{
    public long BeatmapsetId { get; set; }
    public long BeatmapId { get; set; }
    public string BeatmapMd5 { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Artist { get; set; } = string.Empty;
    public string Creator { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string CoverUrl { get; set; } = string.Empty;
    public string PreviewUrl { get; set; } = string.Empty;
    public int ModeInt { get; set; }
    public double DifficultyRating { get; set; }

    public string PlayerName { get; set; } = string.Empty;
    public string Rank { get; set; } = "A";
    public double Accuracy { get; set; } // 0..100
    public long Score { get; set; }
    public int MaxCombo { get; set; }
    public bool Perfect { get; set; }
    public List<string> Mods { get; set; } = new();
    public int CountGeki { get; set; }
    public int Count300 { get; set; }
    public int CountKatu { get; set; }
    public int Count100 { get; set; }
    public int Count50 { get; set; }
    public int CountMiss { get; set; }
    public string PlayedAt { get; set; } = string.Empty;
}

public sealed class SessionPlayItem
{
    public string RawTitle { get; set; } = string.Empty;
    public string Artist { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string StartedAt { get; set; } = string.Empty;
    public int DurationSeconds { get; set; }
}

public sealed class ProfileBundle
{
    public OsuUserProfile? Profile { get; set; }
    public List<OsuScoreItem> RecentScores { get; set; } = new();
    public List<OsuScoreItem> BestScores { get; set; } = new();
    public List<LocalRecentPlayItem> LocalRecentPlays { get; set; } = new();
    public List<SessionPlayItem> SessionPlays { get; set; } = new();
    public string DetectedUsername { get; set; } = string.Empty;
    public string? Error { get; set; }
}
