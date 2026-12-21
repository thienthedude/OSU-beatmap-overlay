using System.Text.Json;
using OsuBeatOverlay.Core.Models;

namespace OsuBeatOverlay.Core.Services;

/// <summary>
/// Tracks today's osu! grind session: plays, passes, fails/retries, playtime, best play of the day,
/// and live PP / Global Rank deltas compared against the session baseline.
/// </summary>
public sealed class SessionTrackerService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly object _lock = new();
    private readonly string _persistPath;
    private SessionSummary _summary;

    // Active play tracking state
    private bool _inGameplay;
    private DateTimeOffset _playStartedAt;
    private int _lastPlayMs;
    private int _maxPlayMsSeen;
    private LiveGameplayTelemetry? _lastPlaySnapshot;
    private long _activeBeatmapsetId;
    private long _activeBeatmapId;
    private string _activeTitle = string.Empty;
    private string _activeArtist = string.Empty;
    private string _activeVersion = string.Empty;
    private bool _recordedResultForCurrentPlay;
    private DateTimeOffset _lastPersistUtc = DateTimeOffset.MinValue;

    public event Action<SessionSummary>? SummaryChanged;

    public SessionTrackerService(string? customPersistPath = null, double initialDailyPpGoal = 25.0)
    {
        if (!string.IsNullOrWhiteSpace(customPersistPath))
        {
            _persistPath = customPersistPath;
        }
        else
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var dir = Path.Combine(appData, "OsuBeatOverlay");
            Directory.CreateDirectory(dir);
            _persistPath = Path.Combine(dir, "session-today.json");
        }

        _summary = LoadOrCreateToday(initialDailyPpGoal);
    }

    public SessionSummary GetSnapshot()
    {
        lock (_lock)
        {
            return CloneSummaryLocked();
        }
    }

    public void UpdateDailyGoal(double dailyPpGoal)
    {
        SessionSummary? notify = null;
        lock (_lock)
        {
            EnsureTodayLocked();
            var clamped = Math.Clamp(dailyPpGoal, 0, 5000);
            if (Math.Abs(_summary.DailyPpGoal - clamped) >= 0.1)
            {
                _summary.DailyPpGoal = clamped;
                SaveLocked(force: true);
                notify = CloneSummaryLocked();
            }
        }
        if (notify is not null)
            SummaryChanged?.Invoke(notify);
    }

    public SessionSummary ResetSession()
    {
        SessionSummary snapshot;
        lock (_lock)
        {
            var prevGoal = _summary.DailyPpGoal;
            var prevUser = _summary.Username;
            var prevPp = _summary.CurrentPp;
            var prevRank = _summary.CurrentGlobalRank;
            var prevMode = _summary.ModeInt;

            _summary = CreateFreshToday(prevGoal);
            _summary.Username = prevUser;
            _summary.ModeInt = prevMode;
            _summary.StartPp = prevPp;
            _summary.CurrentPp = prevPp;
            _summary.StartGlobalRank = prevRank;
            _summary.CurrentGlobalRank = prevRank;

            _inGameplay = false;
            _lastPlaySnapshot = null;
            ClearActiveBeatmapMetaLocked();
            _recordedResultForCurrentPlay = false;

            SaveLocked(force: true);
            snapshot = CloneSummaryLocked();
        }

        SummaryChanged?.Invoke(snapshot);
        return snapshot;
    }

    public void OnProfileFetched(OsuUserProfile profile)
    {
        if (profile is null || profile.Pp <= 0)
            return;

        SessionSummary? notify = null;
        lock (_lock)
        {
            EnsureTodayLocked();
            var modeInt = ModeToInt(profile.Mode);
            var changed = UpdateProfileMetricsLocked(profile.Username, modeInt, profile.Pp, profile.GlobalRank ?? 0);
            if (changed)
            {
                SaveLocked(force: false);
                notify = CloneSummaryLocked();
            }
        }

        if (notify is not null)
            SummaryChanged?.Invoke(notify);
    }

    public void OnTelemetry(LiveGameplayTelemetry t, string? fallbackWindowTitle = null)
    {
        if (!t.Connected)
            return;

        SessionSummary? notify = null;
        lock (_lock)
        {
            EnsureTodayLocked();
            var changed = false;

            if (t.ProfilePp > 0 || t.ProfileGlobalRank > 0)
            {
                if (UpdateProfileMetricsLocked(t.ProfileName, t.ProfileModeInt, t.ProfilePp, t.ProfileGlobalRank))
                    changed = true;
            }

            if (t.GameState == 2) // Playing
            {
                if (!_inGameplay)
                {
                    _inGameplay = true;
                    _playStartedAt = DateTimeOffset.UtcNow;
                    _lastPlayMs = t.MapCurrentMs;
                    _maxPlayMsSeen = t.MapCurrentMs;
                    _lastPlaySnapshot = t;
                    ClearActiveBeatmapMetaLocked();
                    CaptureActiveBeatmapMetaLocked(t, fallbackWindowTitle);
                    _recordedResultForCurrentPlay = false;
                }
                else
                {
                    // Detect quick-retry inside gameplay (map timer jumps backwards after >= 6s of play)
                    var elapsed = (int)(DateTimeOffset.UtcNow - _playStartedAt).TotalSeconds;
                    if (_maxPlayMsSeen >= 6000 && t.MapCurrentMs >= 0 && t.MapCurrentMs + 3500 < _lastPlayMs && elapsed >= 4)
                    {
                        if (_lastPlaySnapshot is not null)
                        {
                            RecordPlayLocked(_lastPlaySnapshot, passed: false, elapsed, fallbackWindowTitle);
                            changed = true;
                        }
                        _playStartedAt = DateTimeOffset.UtcNow;
                        _maxPlayMsSeen = t.MapCurrentMs;
                    }

                    _lastPlayMs = t.MapCurrentMs;
                    if (t.MapCurrentMs > _maxPlayMsSeen)
                        _maxPlayMsSeen = t.MapCurrentMs;
                    _lastPlaySnapshot = t;
                    CaptureActiveBeatmapMetaLocked(t, fallbackWindowTitle);
                }
            }
            else if (t.GameState == 7) // Results Screen
            {
                if (_inGameplay && !_recordedResultForCurrentPlay)
                {
                    var elapsed = Math.Max(5, (int)(DateTimeOffset.UtcNow - _playStartedAt).TotalSeconds);
                    var hasFinalStats = t.Score > 0 || t.CurrentPp > 0 || t.Count300 > 0 || t.CountGeki > 0;
                    var source = hasFinalStats ? t : (_lastPlaySnapshot ?? t);
                    CaptureActiveBeatmapMetaLocked(source, fallbackWindowTitle);
                    RecordPlayLocked(source, passed: !source.IsFailed, elapsed, fallbackWindowTitle);
                    _inGameplay = false;
                    _recordedResultForCurrentPlay = true;
                    _lastPlaySnapshot = null;
                    ClearActiveBeatmapMetaLocked();
                    changed = true;
                }
            }
            else
            {
                // Left gameplay back to Song Select / Menu / Multi Lobby without reaching Results Screen
                if (_inGameplay)
                {
                    var elapsed = (int)(DateTimeOffset.UtcNow - _playStartedAt).TotalSeconds;
                    if (elapsed >= 6 && _lastPlaySnapshot is not null && HasAnyHit(_lastPlaySnapshot))
                    {
                        RecordPlayLocked(_lastPlaySnapshot, passed: false, elapsed, fallbackWindowTitle);
                        changed = true;
                    }
                    _inGameplay = false;
                    _lastPlaySnapshot = null;
                    ClearActiveBeatmapMetaLocked();
                }
                _recordedResultForCurrentPlay = false;
            }

            if (changed)
            {
                SaveLocked(force: true);
                notify = CloneSummaryLocked();
            }
        }

        if (notify is not null)
            SummaryChanged?.Invoke(notify);
    }

    private bool UpdateProfileMetricsLocked(string username, int modeInt, double pp, int globalRank)
    {
        var changed = false;

        if (!string.IsNullOrWhiteSpace(username) && !string.Equals(_summary.Username, username, StringComparison.OrdinalIgnoreCase))
        {
            // Different account or first detection
            var wasEmpty = string.IsNullOrEmpty(_summary.Username);
            _summary.Username = username;
            if (!wasEmpty && pp > 0)
            {
                _summary.StartPp = Math.Round(pp, 1);
                _summary.StartGlobalRank = globalRank;
            }
            changed = true;
        }

        // If mode switched (e.g. Std -> Mania), rebase StartPp/StartGlobalRank cleanly for that mode
        if (_summary.StartPp > 0 && _summary.ModeInt != modeInt && pp > 0)
        {
            _summary.ModeInt = modeInt;
            _summary.StartPp = Math.Round(pp, 1);
            _summary.CurrentPp = Math.Round(pp, 1);
            _summary.StartGlobalRank = globalRank;
            _summary.CurrentGlobalRank = globalRank;
            return true;
        }

        _summary.ModeInt = modeInt;

        if (pp > 0)
        {
            var roundedPp = Math.Round(pp, 1);
            if (_summary.StartPp <= 0)
            {
                _summary.StartPp = roundedPp;
                changed = true;
            }
            if (Math.Abs(_summary.CurrentPp - roundedPp) >= 0.05)
            {
                _summary.CurrentPp = roundedPp;
                changed = true;
            }
        }

        if (globalRank > 0)
        {
            if (_summary.StartGlobalRank <= 0)
            {
                _summary.StartGlobalRank = globalRank;
                changed = true;
            }
            if (_summary.CurrentGlobalRank != globalRank)
            {
                _summary.CurrentGlobalRank = globalRank;
                changed = true;
            }
        }

        return changed;
    }

    private void CaptureActiveBeatmapMetaLocked(LiveGameplayTelemetry snap, string? fallbackWindowTitle)
    {
        if (snap.BeatmapsetId > 0) _activeBeatmapsetId = snap.BeatmapsetId;
        if (snap.BeatmapId > 0) _activeBeatmapId = snap.BeatmapId;
        if (!string.IsNullOrWhiteSpace(snap.BeatmapTitle)) _activeTitle = snap.BeatmapTitle.Trim();
        if (!string.IsNullOrWhiteSpace(snap.BeatmapArtist)) _activeArtist = snap.BeatmapArtist.Trim();
        if (!string.IsNullOrWhiteSpace(snap.BeatmapVersion)) _activeVersion = snap.BeatmapVersion.Trim();

        if (string.IsNullOrWhiteSpace(_activeTitle) && !string.IsNullOrWhiteSpace(fallbackWindowTitle))
        {
            var parsed = LocalRecentPlaysService.ParseSessionTitle(fallbackWindowTitle);
            if (!string.IsNullOrWhiteSpace(parsed.Title)) _activeTitle = parsed.Title;
            if (string.IsNullOrWhiteSpace(_activeArtist) && !string.IsNullOrWhiteSpace(parsed.Artist)) _activeArtist = parsed.Artist;
            if (string.IsNullOrWhiteSpace(_activeVersion) && !string.IsNullOrWhiteSpace(parsed.Version)) _activeVersion = parsed.Version;
        }
    }

    private void ClearActiveBeatmapMetaLocked()
    {
        _activeBeatmapsetId = 0;
        _activeBeatmapId = 0;
        _activeTitle = string.Empty;
        _activeArtist = string.Empty;
        _activeVersion = string.Empty;
    }

    private void RecordPlayLocked(LiveGameplayTelemetry snap, bool passed, int durationSeconds, string? fallbackWindowTitle = null)
    {
        var title = !string.IsNullOrWhiteSpace(snap.BeatmapTitle) ? snap.BeatmapTitle.Trim() : _activeTitle;
        var artist = !string.IsNullOrWhiteSpace(snap.BeatmapArtist) ? snap.BeatmapArtist.Trim() : _activeArtist;
        var version = !string.IsNullOrWhiteSpace(snap.BeatmapVersion) ? snap.BeatmapVersion.Trim() : _activeVersion;

        if (string.IsNullOrWhiteSpace(title) && !string.IsNullOrWhiteSpace(fallbackWindowTitle))
        {
            var parsed = LocalRecentPlaysService.ParseSessionTitle(fallbackWindowTitle);
            title = parsed.Title;
            if (string.IsNullOrWhiteSpace(artist)) artist = parsed.Artist;
            if (string.IsNullOrWhiteSpace(version)) version = parsed.Version;
        }

        var play = new SessionRecordedPlay
        {
            BeatmapsetId = snap.BeatmapsetId > 0 ? snap.BeatmapsetId : _activeBeatmapsetId,
            BeatmapId = snap.BeatmapId > 0 ? snap.BeatmapId : _activeBeatmapId,
            Title = string.IsNullOrWhiteSpace(title) ? "Unknown Beatmap" : title,
            Artist = artist,
            Version = version,
            ModeInt = snap.ModeInt,
            Stars = snap.TotalStars > 0 ? snap.TotalStars : snap.LiveStars,
            KeyCount = snap.KeyCount,
            Mods = snap.ActiveMods,
            Pp = Math.Round(snap.CurrentPp, 1),
            Accuracy = Math.Round(snap.Accuracy, 2),
            Grade = passed ? (string.IsNullOrWhiteSpace(snap.Grade) ? InferGrade(snap) : snap.Grade) : "F",
            Passed = passed,
            CountGeki = snap.CountGeki,
            Count300 = snap.Count300,
            CountKatu = snap.CountKatu,
            Count100 = snap.Count100,
            Count50 = snap.Count50,
            CountMiss = snap.CountMiss,
            DurationSeconds = Math.Max(1, durationSeconds),
            PlayedAt = DateTimeOffset.UtcNow.ToString("o"),
        };

        _summary.TotalPlays++;
        if (passed)
            _summary.PassCount++;
        else
            _summary.FailOrRetryCount++;

        _summary.TotalPlaySeconds += play.DurationSeconds;
        _summary.Plays.Insert(0, play);
        if (_summary.Plays.Count > 60)
            _summary.Plays.RemoveRange(60, _summary.Plays.Count - 60);

        if (passed && (_summary.BestPlay is null || play.Pp > _summary.BestPlay.Pp ||
            (Math.Abs(play.Pp - _summary.BestPlay.Pp) < 0.1 && play.Accuracy > _summary.BestPlay.Accuracy)))
        {
            _summary.BestPlay = play;
        }
    }

    private static bool HasAnyHit(LiveGameplayTelemetry t) =>
        (t.CountGeki + t.Count300 + t.CountKatu + t.Count100 + t.Count50 + t.CountMiss) > 0;

    private static string InferGrade(LiveGameplayTelemetry t)
    {
        if (t.Accuracy >= 99.99) return "SS";
        if (t.Accuracy >= 95.0 && (t.ModeInt == 3 || t.CountMiss == 0)) return "S";
        if (t.Accuracy >= 90.0) return "A";
        if (t.Accuracy >= 80.0) return "B";
        if (t.Accuracy >= 70.0) return "C";
        return "D";
    }

    private static int ModeToInt(string? mode) => (mode ?? string.Empty).ToLowerInvariant() switch
    {
        "taiko" => 1,
        "fruits" or "catch" => 2,
        "mania" => 3,
        _ => 0,
    };

    private void EnsureTodayLocked()
    {
        var today = DateTime.Now.ToString("yyyy-MM-dd");
        if (!string.Equals(_summary.DateKey, today, StringComparison.Ordinal))
        {
            var prevGoal = _summary.DailyPpGoal;
            var prevUser = _summary.Username;
            var prevMode = _summary.ModeInt;
            var prevPp = _summary.CurrentPp;
            var prevRank = _summary.CurrentGlobalRank;

            _summary = CreateFreshToday(prevGoal);
            _summary.Username = prevUser;
            _summary.ModeInt = prevMode;
            _summary.StartPp = prevPp;
            _summary.CurrentPp = prevPp;
            _summary.StartGlobalRank = prevRank;
            _summary.CurrentGlobalRank = prevRank;
        }
    }

    private SessionSummary LoadOrCreateToday(double fallbackGoal)
    {
        var today = DateTime.Now.ToString("yyyy-MM-dd");
        try
        {
            if (File.Exists(_persistPath))
            {
                var loaded = JsonSerializer.Deserialize<SessionSummary>(File.ReadAllText(_persistPath), JsonOptions);
                if (loaded is not null && string.Equals(loaded.DateKey, today, StringComparison.Ordinal))
                {
                    loaded.Plays ??= [];
                    loaded.DailyPpGoal = fallbackGoal;
                    return loaded;
                }
            }
        }
        catch
        {
            // Ignore corrupt cache and start fresh
        }

        return CreateFreshToday(fallbackGoal);
    }

    private static SessionSummary CreateFreshToday(double dailyPpGoal) => new()
    {
        DateKey = DateTime.Now.ToString("yyyy-MM-dd"),
        StartedAt = DateTimeOffset.UtcNow.ToString("o"),
        DailyPpGoal = Math.Clamp(dailyPpGoal, 0, 5000),
        Plays = [],
    };

    private void SaveLocked(bool force)
    {
        if (!force && (DateTimeOffset.UtcNow - _lastPersistUtc).TotalSeconds < 5)
            return;

        try
        {
            var dir = Path.GetDirectoryName(_persistPath);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);

            File.WriteAllText(_persistPath, JsonSerializer.Serialize(_summary, JsonOptions));
            _lastPersistUtc = DateTimeOffset.UtcNow;
        }
        catch
        {
            // Never crash on session cache write failure
        }
    }

    private SessionSummary CloneSummaryLocked() => new()
    {
        DateKey = _summary.DateKey,
        StartedAt = _summary.StartedAt,
        Username = _summary.Username,
        ModeInt = _summary.ModeInt,
        StartPp = _summary.StartPp,
        CurrentPp = _summary.CurrentPp,
        StartGlobalRank = _summary.StartGlobalRank,
        CurrentGlobalRank = _summary.CurrentGlobalRank,
        DailyPpGoal = _summary.DailyPpGoal,
        TotalPlays = _summary.TotalPlays,
        PassCount = _summary.PassCount,
        FailOrRetryCount = _summary.FailOrRetryCount,
        TotalPlaySeconds = _summary.TotalPlaySeconds,
        BestPlay = _summary.BestPlay,
        Plays = [.. _summary.Plays],
    };
}
