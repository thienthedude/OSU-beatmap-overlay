namespace OsuBeatOverlay.Core.Models;

public sealed class TosuLeaderboardSlot
{
    public int Position { get; set; }
    public string Name { get; set; } = string.Empty;
    public long Score { get; set; }
    public int Combo { get; set; }
    public int MaxCombo { get; set; }
    public string Mods { get; set; } = string.Empty;
    public double Accuracy { get; set; }
    public bool IsCurrentPlayer { get; set; }
}

public sealed class LiveGameplayTelemetry
{
    public bool Connected { get; set; }
    public bool PreciseConnected { get; set; }
    public string SourceName { get; set; } = string.Empty; // "tosu v2" | "gosumemory"
    public int GameState { get; set; } // 2 = Playing, 7 = Results, 11-14 = Multiplayer Lobby/Match
    public bool IsPlayingOrResults => GameState is 2 or 7;
    public bool IsInMultiplayer => GameState is 11 or 12 or 13 or 14;
    public int ModeInt { get; set; } // 0=osu, 1=taiko, 2=catch, 3=mania
    public bool OsuFullscreen { get; set; } // True when osu! is in Exclusive Fullscreen mode

    // Current beatmap identity & progress (for Strain Graph, Session Tracker, Country Ranking & Multiplayer helper)
    public long BeatmapsetId { get; set; }
    public long BeatmapId { get; set; }
    public string BeatmapChecksum { get; set; } = string.Empty;
    public string BeatmapTitle { get; set; } = string.Empty;
    public string BeatmapArtist { get; set; } = string.Empty;
    public string BeatmapVersion { get; set; } = string.Empty;
    public string BeatmapMapper { get; set; } = string.Empty;
    public int MapCurrentMs { get; set; }
    public int MapLengthMs { get; set; }
    public double MapProgressRatio { get; set; }
    public double[] StrainPoints { get; set; } = [];

    // Early / Late hit error meter (ms offsets: negative = Early, positive = Late)
    public double[] HitErrors { get; set; } = [];
    public double MeanHitErrorMs { get; set; }

    // Live gameplay score outcome & player profile snapshot
    public bool IsFailed { get; set; }
    public double HealthHp { get; set; } = -1; // -1 = unknown, 0..100+ = live HP bar
    public long Score { get; set; }
    public string Grade { get; set; } = string.Empty;
    public string ProfileName { get; set; } = string.Empty;
    public string ProfileCountryCode { get; set; } = string.Empty;
    public double ProfilePp { get; set; }
    public int ProfileGlobalRank { get; set; }
    public int ProfileModeInt { get; set; }

    // Live in-game leaderboard snapshot from tosu (exact rank even outside Top 50 when Supporter selects Country)
    public string LeaderboardType { get; set; } = string.Empty; // "global" | "country" | "mods" | "local" | "friend"
    public bool LeaderboardVisible { get; set; }
    public int InGameRank { get; set; }
    public long InGameScore { get; set; }
    public List<TosuLeaderboardSlot> InGameLeaderboardSlots { get; set; } = [];

    // Map difficulty & mods context
    public double LiveStars { get; set; }
    public double TotalStars { get; set; }
    public string ActiveMods { get; set; } = string.Empty;
    public int KeyCount { get; set; } // For osu!mania (4K, 7K, etc.)
    public double UnstableRate { get; set; }

    public double CurrentPp { get; set; }
    public double FcPp { get; set; }
    public double SsPp { get; set; }
    public double Pp99 { get; set; }
    public double Pp98 { get; set; }
    public double Pp95 { get; set; }
    public double Accuracy { get; set; }
    public int Combo { get; set; }
    public int MaxCombo { get; set; }

    public int CountGeki { get; set; } // Mania MAX (300g)
    public int Count300 { get; set; }  // Great / 300
    public int CountKatu { get; set; } // Mania 200
    public int Count100 { get; set; }  // 100 / OK
    public int Count50 { get; set; }   // 50 / Meh
    public int CountMiss { get; set; } // Miss (0)
    public int SliderBreaks { get; set; }

    public static LiveGameplayTelemetry Disconnected { get; } = new() { Connected = false };
}
