namespace OsuBeatOverlay.Core.Models;

public sealed class SessionRecordedPlay
{
    public long BeatmapsetId { get; set; }
    public long BeatmapId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Artist { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public int ModeInt { get; set; }
    public double Stars { get; set; }
    public int KeyCount { get; set; }
    public string Mods { get; set; } = string.Empty;
    public double Pp { get; set; }
    public double Accuracy { get; set; }
    public string Grade { get; set; } = string.Empty;
    public bool Passed { get; set; }
    public string Outcome { get; set; } = "Pass"; // "Pass" | "Fail" | "Quit" | "Retry"
    public int ProgressPercent { get; set; }
    public int CountGeki { get; set; }
    public int Count300 { get; set; }
    public int CountKatu { get; set; }
    public int Count100 { get; set; }
    public int Count50 { get; set; }
    public int CountMiss { get; set; }
    public int DurationSeconds { get; set; }
    public string PlayedAt { get; set; } = string.Empty;
}

public sealed class SessionSummary
{
    public string DateKey { get; set; } = string.Empty;
    public string StartedAt { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public int ModeInt { get; set; }
    public double StartPp { get; set; }
    public double CurrentPp { get; set; }
    public double PpDelta => Math.Round(CurrentPp - StartPp, 1);
    public int StartGlobalRank { get; set; }
    public int CurrentGlobalRank { get; set; }
    // Positive RankDelta means improved rank (e.g., 9520 -> 9400 = +120 ranks gained)
    public int RankDelta => (StartGlobalRank > 0 && CurrentGlobalRank > 0) ? (StartGlobalRank - CurrentGlobalRank) : 0;
    public double DailyPpGoal { get; set; } = 25.0;
    public int TotalPlays { get; set; }
    public int PassCount { get; set; }
    public int FailCount { get; set; }
    public int QuitCount { get; set; }
    public int RetryCount { get; set; }
    public int FailOrRetryCount { get; set; }
    public int TotalPlaySeconds { get; set; }
    public SessionRecordedPlay? BestPlay { get; set; }
    public List<SessionRecordedPlay> Plays { get; set; } = [];
}

public sealed class RecommendationRequest
{
    public string? Username { get; set; }
    public string? Mode { get; set; } // "auto" | "osu" | "taiko" | "fruits" | "mania"
    public string Preset { get; set; } = "farm"; // "farm" | "push" | "warmup"
    public int? KeyCountFilter { get; set; } // Mania 4 / 7 / null (any)
    public double? ManualStars { get; set; }
    public int Limit { get; set; } = 18;
}

public sealed class SkillProfileDna
{
    public string Username { get; set; } = string.Empty;
    public string Mode { get; set; } = "osu";
    public int ModeInt { get; set; }
    public double ComfortStars { get; set; }
    public double MinTargetStars { get; set; }
    public double MaxTargetStars { get; set; }
    public double MinBpm { get; set; }
    public double MaxBpm { get; set; }
    public double TargetPp { get; set; }
    public int? PreferredKeyCount { get; set; }
    public int SampledTopPlays { get; set; }
}

public sealed class RecommendedBeatmapItem
{
    public BeatmapsetItem Beatmapset { get; set; } = new();
    public double MatchScore { get; set; }
    public double MatchedStars { get; set; }
    public double EstimatedTargetPp { get; set; }
    public string MatchedDiffName { get; set; } = string.Empty;
    public string MatchReason { get; set; } = string.Empty;
}

public sealed class RecommendationResult
{
    public string Preset { get; set; } = "farm";
    public SkillProfileDna Dna { get; set; } = new();
    public List<RecommendedBeatmapItem> Items { get; set; } = [];
    public string MirrorUsed { get; set; } = string.Empty;
    public string? Error { get; set; }
}
