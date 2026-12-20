namespace OsuBeatOverlay.Core.Models;

public sealed class LiveGameplayTelemetry
{
    public bool Connected { get; set; }
    public string SourceName { get; set; } = string.Empty; // "tosu v2" | "gosumemory"
    public int GameState { get; set; } // 2 = Playing, 7 = Results
    public bool IsPlayingOrResults => GameState is 2 or 7;
    public int ModeInt { get; set; } // 0=osu, 1=taiko, 2=catch, 3=mania
    public bool OsuFullscreen { get; set; } // True when osu! is in Exclusive Fullscreen mode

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
