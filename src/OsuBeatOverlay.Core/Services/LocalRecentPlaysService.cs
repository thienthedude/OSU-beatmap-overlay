using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using OsuBeatOverlay.Core.Models;
using OsuBeatOverlay.Core.Native;

namespace OsuBeatOverlay.Core.Services;

public sealed partial class LocalRecentPlaysService
{
    // Parses "Artist - Title [Difficulty]" from osu! window title
    [GeneratedRegex(@"^(.+?)\s+-\s+(.+?)\s+\[([^\]]+)\]$")]
    private static partial Regex PlayingMapTitleRegex();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly string _sessionHistoryPath;
    private readonly object _sessionLock = new();
    private readonly List<SessionPlayItem> _sessionPlays;

    private string? _activeTitle;
    private DateTimeOffset _activeStartedAt;

    public event Action<List<SessionPlayItem>>? SessionPlaysChanged;

    public LocalRecentPlaysService(string? customSessionPath = null, string? appDataFolderName = null)
    {
        if (!string.IsNullOrWhiteSpace(customSessionPath))
        {
            _sessionHistoryPath = customSessionPath;
        }
        else
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var folder = string.IsNullOrWhiteSpace(appDataFolderName) ? "OsuBeatOverlay" : appDataFolderName;
            var dir = Path.Combine(appData, folder);
            Directory.CreateDirectory(dir);
            _sessionHistoryPath = Path.Combine(dir, "session_recent.json");
        }

        _sessionPlays = LoadSessionPlays();
    }

    public List<SessionPlayItem> GetSessionPlays()
    {
        lock (_sessionLock)
        {
            return _sessionPlays.ToList();
        }
    }

    public void OnOsuWindowStateChanged(OsuWindowState state)
    {
        if (state.IsRunning && state.IsPlayingMap && !string.IsNullOrWhiteSpace(state.CurrentPlayingTitle))
        {
            var title = state.CurrentPlayingTitle.Trim();
            if (!string.Equals(_activeTitle, title, StringComparison.Ordinal))
            {
                FinalizeActiveSession();
                StartNewSession(title);
            }
        }
        else if (_activeTitle is not null)
        {
            FinalizeActiveSession();
        }
    }

    private void StartNewSession(string rawTitle)
    {
        _activeTitle = rawTitle;
        _activeStartedAt = DateTimeOffset.UtcNow;

        var parsed = ParseSessionTitle(rawTitle);
        var entry = new SessionPlayItem
        {
            RawTitle = rawTitle,
            Artist = parsed.Artist,
            Title = parsed.Title,
            Version = parsed.Version,
            StartedAt = _activeStartedAt.ToString("O"),
            DurationSeconds = 0,
        };

        List<SessionPlayItem> snapshot;
        lock (_sessionLock)
        {
            // Deduplicate consecutive retries of the same map by refreshing top entry
            if (_sessionPlays.Count > 0 &&
                string.Equals(_sessionPlays[0].RawTitle, rawTitle, StringComparison.Ordinal) &&
                DateTimeOffset.TryParse(_sessionPlays[0].StartedAt, out var prevTime) &&
                (_activeStartedAt - prevTime).TotalMinutes < 3)
            {
                _sessionPlays[0] = entry;
            }
            else
            {
                _sessionPlays.Insert(0, entry);
                if (_sessionPlays.Count > 40)
                    _sessionPlays.RemoveRange(40, _sessionPlays.Count - 40);
            }

            SaveSessionPlays(_sessionPlays);
            snapshot = _sessionPlays.ToList();
        }

        SessionPlaysChanged?.Invoke(snapshot);
    }

    private void FinalizeActiveSession()
    {
        if (_activeTitle is null)
            return;

        var duration = (int)Math.Max(0, (DateTimeOffset.UtcNow - _activeStartedAt).TotalSeconds);
        List<SessionPlayItem> snapshot;
        lock (_sessionLock)
        {
            if (_sessionPlays.Count > 0 && string.Equals(_sessionPlays[0].RawTitle, _activeTitle, StringComparison.Ordinal))
            {
                _sessionPlays[0].DurationSeconds = Math.Max(_sessionPlays[0].DurationSeconds, duration);
                SaveSessionPlays(_sessionPlays);
            }
            snapshot = _sessionPlays.ToList();
        }

        _activeTitle = null;
        SessionPlaysChanged?.Invoke(snapshot);
    }

    public static (string Artist, string Title, string Version) ParseSessionTitle(string rawTitle)
    {
        var m = PlayingMapTitleRegex().Match(rawTitle.Trim());
        if (m.Success)
        {
            return (m.Groups[1].Value.Trim(), m.Groups[2].Value.Trim(), m.Groups[3].Value.Trim());
        }

        var dash = rawTitle.IndexOf(" - ", StringComparison.Ordinal);
        if (dash > 0)
        {
            return (rawTitle[..dash].Trim(), rawTitle[(dash + 3)..].Trim(), string.Empty);
        }

        return (string.Empty, rawTitle.Trim(), string.Empty);
    }

    public static List<LocalRecentPlayItem> ReadRecentLocalScores(string osuDirectory, int limit = 30)
    {
        if (string.IsNullOrWhiteSpace(osuDirectory) || !Directory.Exists(osuDirectory))
            return [];

        var scoresDbPath = Path.Combine(osuDirectory, "scores.db");
        if (!File.Exists(scoresDbPath))
            return [];

        var rawScores = ReadRawScoresFromScoresDb(scoresDbPath);
        if (rawScores.Count == 0)
            return [];

        var topRecent = rawScores
            .OrderByDescending(s => s.TimestampTicks)
            .Take(Math.Clamp(limit, 1, 100))
            .ToList();

        var neededMd5s = new HashSet<string>(
            topRecent.Select(s => s.BeatmapMd5).Where(m => !string.IsNullOrWhiteSpace(m)),
            StringComparer.OrdinalIgnoreCase);

        var osuDbPath = Path.Combine(osuDirectory, "osu!.db");
        var metadataByMd5 = File.Exists(osuDbPath)
            ? LookupBeatmapsInOsuDb(osuDbPath, neededMd5s)
            : new Dictionary<string, OsuDbBeatmapMeta>(StringComparer.OrdinalIgnoreCase);

        var results = new List<LocalRecentPlayItem>(topRecent.Count);
        foreach (var sc in topRecent)
        {
            metadataByMd5.TryGetValue(sc.BeatmapMd5, out var meta);
            var setId = meta?.BeatmapsetId ?? 0;
            var acc = ComputeAccuracy(sc.ModeInt, sc.CountGeki, sc.Count300, sc.CountKatu, sc.Count100, sc.Count50, sc.CountMiss);
            var mods = DecodeMods(sc.Mods);
            var rank = ComputeGrade(sc.ModeInt, sc.CountGeki, sc.Count300, sc.CountKatu, sc.Count100, sc.Count50, sc.CountMiss, sc.Mods);

            var playedAtUtc = sc.TimestampTicks > 0 && sc.TimestampTicks <= DateTime.MaxValue.Ticks
                ? new DateTime(sc.TimestampTicks, DateTimeKind.Utc).ToString("O")
                : string.Empty;

            results.Add(new LocalRecentPlayItem
            {
                BeatmapsetId = setId,
                BeatmapId = meta?.BeatmapId ?? 0,
                BeatmapMd5 = sc.BeatmapMd5,
                Title = meta?.Title ?? $"Beatmap ({sc.BeatmapMd5[..Math.Min(8, sc.BeatmapMd5.Length)]})",
                Artist = meta?.Artist ?? string.Empty,
                Creator = meta?.Creator ?? string.Empty,
                Version = meta?.Version ?? string.Empty,
                CoverUrl = setId > 0 ? $"https://assets.ppy.sh/beatmaps/{setId}/covers/list.jpg" : string.Empty,
                PreviewUrl = setId > 0 ? $"https://b.ppy.sh/preview/{setId}.mp3" : string.Empty,
                ModeInt = sc.ModeInt,
                DifficultyRating = meta?.GetStarRating(sc.ModeInt) ?? 0,
                PlayerName = sc.PlayerName,
                Rank = rank,
                Accuracy = Math.Round(acc, 2),
                Score = sc.Score,
                MaxCombo = sc.MaxCombo,
                Perfect = sc.Perfect,
                Mods = mods,
                CountGeki = sc.CountGeki,
                Count300 = sc.Count300,
                CountKatu = sc.CountKatu,
                Count100 = sc.Count100,
                Count50 = sc.Count50,
                CountMiss = sc.CountMiss,
                PlayedAt = playedAtUtc,
            });
        }

        return results;
    }

    public static LocalRecentPlayItem? FindBestLocalScoreForBeatmap(
        string osuDirectory,
        long beatmapId,
        string? beatmapChecksum,
        int modeInt,
        string? preferredUsername = null)
    {
        if (string.IsNullOrWhiteSpace(osuDirectory) || !Directory.Exists(osuDirectory))
            return null;

        var scoresDbPath = Path.Combine(osuDirectory, "scores.db");
        if (!File.Exists(scoresDbPath))
            return null;

        var osuDbPath = Path.Combine(osuDirectory, "osu!.db");
        string? resolvedMd5 = !string.IsNullOrWhiteSpace(beatmapChecksum) ? beatmapChecksum.Trim() : null;
        OsuDbBeatmapMeta? resolvedMeta = null;

        if (File.Exists(osuDbPath))
        {
            if (!string.IsNullOrWhiteSpace(resolvedMd5))
            {
                var found = LookupBeatmapsInOsuDb(osuDbPath, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { resolvedMd5 });
                found.TryGetValue(resolvedMd5, out resolvedMeta);
            }
            else if (beatmapId > 0)
            {
                (resolvedMd5, resolvedMeta) = FindBeatmapInOsuDbById(osuDbPath, beatmapId);
            }
        }

        if (string.IsNullOrWhiteSpace(resolvedMd5))
            return null;

        var rawScores = ReadRawScoresFromScoresDb(scoresDbPath)
            .Where(s => string.Equals(s.BeatmapMd5, resolvedMd5, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (rawScores.Count == 0)
            return null;

        var modeFiltered = rawScores.Where(s => s.ModeInt == modeInt).ToList();
        var candidates = modeFiltered.Count > 0 ? modeFiltered : rawScores;

        if (!string.IsNullOrWhiteSpace(preferredUsername))
        {
            var userMatches = candidates
                .Where(s => string.Equals(s.PlayerName, preferredUsername.Trim(), StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (userMatches.Count > 0)
                candidates = userMatches;
        }

        var best = candidates.OrderByDescending(s => s.Score).First();
        var setId = resolvedMeta?.BeatmapsetId ?? 0;
        var acc = ComputeAccuracy(best.ModeInt, best.CountGeki, best.Count300, best.CountKatu, best.Count100, best.Count50, best.CountMiss);
        var mods = DecodeMods(best.Mods);
        var rank = ComputeGrade(best.ModeInt, best.CountGeki, best.Count300, best.CountKatu, best.Count100, best.Count50, best.CountMiss, best.Mods);
        var playedAtUtc = best.TimestampTicks > 0 && best.TimestampTicks <= DateTime.MaxValue.Ticks
            ? new DateTime(best.TimestampTicks, DateTimeKind.Utc).ToString("O")
            : string.Empty;

        return new LocalRecentPlayItem
        {
            BeatmapsetId = setId,
            BeatmapId = resolvedMeta?.BeatmapId ?? beatmapId,
            BeatmapMd5 = best.BeatmapMd5,
            Title = resolvedMeta?.Title ?? string.Empty,
            Artist = resolvedMeta?.Artist ?? string.Empty,
            Creator = resolvedMeta?.Creator ?? string.Empty,
            Version = resolvedMeta?.Version ?? string.Empty,
            CoverUrl = setId > 0 ? $"https://assets.ppy.sh/beatmaps/{setId}/covers/list.jpg" : string.Empty,
            PreviewUrl = setId > 0 ? $"https://b.ppy.sh/preview/{setId}.mp3" : string.Empty,
            ModeInt = best.ModeInt,
            DifficultyRating = resolvedMeta?.GetStarRating(best.ModeInt) ?? 0,
            PlayerName = best.PlayerName,
            Rank = rank,
            Accuracy = Math.Round(acc, 2),
            Score = best.Score,
            MaxCombo = best.MaxCombo,
            Perfect = best.Perfect,
            Mods = mods,
            CountGeki = best.CountGeki,
            Count300 = best.Count300,
            CountKatu = best.CountKatu,
            Count100 = best.Count100,
            Count50 = best.Count50,
            CountMiss = best.CountMiss,
            PlayedAt = playedAtUtc,
        };
    }

    private static (string? Md5, OsuDbBeatmapMeta? Meta) FindBeatmapInOsuDbById(string path, long targetBeatmapId)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var br = new BinaryReader(fs, Encoding.UTF8, leaveOpen: false);

            var version = br.ReadInt32();
            _ = br.ReadInt32(); // folder count
            _ = br.ReadBoolean(); // account unlocked
            _ = br.ReadInt64(); // unlock date
            _ = ReadOsuString(br); // player name
            var numBeatmaps = br.ReadInt32();

            for (var i = 0; i < numBeatmaps && fs.Position < fs.Length; i++)
            {
                if (version < 20191106)
                    _ = br.ReadInt32();

                var artist = ReadOsuString(br);
                _ = ReadOsuString(br);
                var title = ReadOsuString(br);
                _ = ReadOsuString(br);
                var creator = ReadOsuString(br);
                var difficulty = ReadOsuString(br);
                _ = ReadOsuString(br);
                var md5 = ReadOsuString(br);
                _ = ReadOsuString(br);

                _ = br.ReadByte();
                _ = br.ReadUInt16();
                _ = br.ReadUInt16();
                _ = br.ReadUInt16();
                _ = br.ReadInt64();

                fs.Seek(version < 20140609 ? 4 : 16, SeekOrigin.Current);
                _ = br.ReadDouble();

                var stars = new double[4];
                if (version >= 20140609)
                {
                    for (var modeIdx = 0; modeIdx < 4; modeIdx++)
                    {
                        var pairCount = br.ReadInt32();
                        for (var p = 0; p < pairCount; p++)
                        {
                            _ = br.ReadByte();
                            var modBits = br.ReadInt32();
                            var valueMarker = br.ReadByte();
                            double starVal = valueMarker == 0x0c ? br.ReadSingle() : br.ReadDouble();
                            if (modBits == 0)
                                stars[modeIdx] = starVal;
                        }
                    }
                }

                fs.Seek(12, SeekOrigin.Current);
                var timingCount = br.ReadInt32();
                if (timingCount > 0)
                    fs.Seek((long)timingCount * 17, SeekOrigin.Current);

                var bmId = br.ReadInt32();
                var bmSetId = br.ReadInt32();
                _ = br.ReadInt32();

                fs.Seek(4, SeekOrigin.Current);
                _ = br.ReadInt16();
                _ = br.ReadSingle();
                _ = br.ReadByte();
                _ = ReadOsuString(br);
                _ = ReadOsuString(br);
                _ = br.ReadInt16();
                _ = ReadOsuString(br);
                _ = br.ReadBoolean();
                _ = br.ReadInt64();
                _ = br.ReadBoolean();
                _ = ReadOsuString(br);
                _ = br.ReadInt64();
                fs.Seek(5, SeekOrigin.Current);
                if (version < 20140609)
                    _ = br.ReadInt16();
                _ = br.ReadInt32();
                _ = br.ReadByte();

                if (bmId == targetBeatmapId)
                {
                    var meta = new OsuDbBeatmapMeta
                    {
                        Artist = artist,
                        Title = title,
                        Creator = creator,
                        Version = difficulty,
                        BeatmapId = bmId,
                        BeatmapsetId = bmSetId,
                    };
                    Array.Copy(stars, meta.NomodStars, 4);
                    return (md5, meta);
                }
            }
        }
        catch
        {
            // Ignore partial osu!.db read
        }

        return (null, null);
    }

    private sealed record RawLocalScore(
        int ModeInt,
        string BeatmapMd5,
        string PlayerName,
        int Count300,
        int Count100,
        int Count50,
        int CountGeki,
        int CountKatu,
        int CountMiss,
        long Score,
        int MaxCombo,
        bool Perfect,
        int Mods,
        long TimestampTicks);

    private sealed class OsuDbBeatmapMeta
    {
        public string Artist { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Creator { get; set; } = string.Empty;
        public string Version { get; set; } = string.Empty;
        public long BeatmapId { get; set; }
        public long BeatmapsetId { get; set; }
        public double[] NomodStars { get; } = new double[4];

        public double GetStarRating(int modeInt) =>
            modeInt >= 0 && modeInt < 4 ? Math.Round(NomodStars[modeInt], 2) : 0;
    }

    private static List<RawLocalScore> ReadRawScoresFromScoresDb(string path)
    {
        var scores = new List<RawLocalScore>();
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var br = new BinaryReader(fs, Encoding.UTF8, leaveOpen: false);

            if (fs.Length < 8)
                return scores;

            _ = br.ReadInt32(); // file version
            var beatmapCount = br.ReadInt32();
            if (beatmapCount < 0 || beatmapCount > 1_000_000)
                return scores;

            for (var i = 0; i < beatmapCount && fs.Position < fs.Length; i++)
            {
                var headerMd5 = ReadOsuString(br);
                var scoreCount = br.ReadInt32();
                if (scoreCount < 0 || scoreCount > 100_000)
                    break;

                for (var j = 0; j < scoreCount && fs.Position < fs.Length; j++)
                {
                    var mode = br.ReadByte();
                    var scoreVersion = br.ReadInt32();
                    var beatmapMd5 = ReadOsuString(br);
                    var playerName = ReadOsuString(br);
                    _ = ReadOsuString(br); // replay MD5
                    var c300 = br.ReadUInt16();
                    var c100 = br.ReadUInt16();
                    var c50 = br.ReadUInt16();
                    var cGeki = br.ReadUInt16();
                    var cKatu = br.ReadUInt16();
                    var cMiss = br.ReadUInt16();
                    var totalScore = br.ReadInt32();
                    var maxCombo = br.ReadUInt16();
                    var perfect = br.ReadBoolean();
                    var mods = br.ReadInt32();
                    _ = ReadOsuString(br); // lifebar graph
                    var timestampTicks = br.ReadInt64();
                    var replayLen = br.ReadInt32();
                    if (replayLen > 0)
                        fs.Seek(replayLen, SeekOrigin.Current);
                    if (scoreVersion >= 20140721)
                        _ = br.ReadInt64(); // online score ID
                    if ((mods & (1 << 23)) != 0) // Target Practice
                        _ = br.ReadDouble();

                    var effectiveMd5 = string.IsNullOrWhiteSpace(beatmapMd5) ? headerMd5 : beatmapMd5;
                    scores.Add(new RawLocalScore(
                        mode, effectiveMd5, playerName,
                        c300, c100, c50, cGeki, cKatu, cMiss,
                        totalScore, maxCombo, perfect, mods, timestampTicks));
                }
            }
        }
        catch
        {
            // Return whatever valid scores were parsed prior to any partial read
        }

        return scores;
    }

    private static Dictionary<string, OsuDbBeatmapMeta> LookupBeatmapsInOsuDb(string path, HashSet<string> neededMd5s)
    {
        var map = new Dictionary<string, OsuDbBeatmapMeta>(StringComparer.OrdinalIgnoreCase);
        if (neededMd5s.Count == 0)
            return map;

        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var br = new BinaryReader(fs, Encoding.UTF8, leaveOpen: false);

            var version = br.ReadInt32();
            _ = br.ReadInt32(); // folder count
            _ = br.ReadBoolean(); // account unlocked
            _ = br.ReadInt64(); // unlock date
            _ = ReadOsuString(br); // player name
            var numBeatmaps = br.ReadInt32();

            for (var i = 0; i < numBeatmaps && fs.Position < fs.Length && map.Count < neededMd5s.Count; i++)
            {
                if (version < 20191106)
                    _ = br.ReadInt32(); // entry byte size

                var artist = ReadOsuString(br);
                _ = ReadOsuString(br); // artist unicode
                var title = ReadOsuString(br);
                _ = ReadOsuString(br); // title unicode
                var creator = ReadOsuString(br);
                var difficulty = ReadOsuString(br);
                _ = ReadOsuString(br); // audio filename
                var md5 = ReadOsuString(br);
                _ = ReadOsuString(br); // .osu filename

                _ = br.ReadByte(); // ranked status
                _ = br.ReadUInt16(); // circles
                _ = br.ReadUInt16(); // sliders
                _ = br.ReadUInt16(); // spinners
                _ = br.ReadInt64(); // last modification time

                if (version < 20140609)
                    fs.Seek(4, SeekOrigin.Current); // AR, CS, HP, OD bytes
                else
                    fs.Seek(16, SeekOrigin.Current); // AR, CS, HP, OD singles

                _ = br.ReadDouble(); // slider velocity

                var stars = new double[4];
                if (version >= 20140609)
                {
                    for (var modeIdx = 0; modeIdx < 4; modeIdx++)
                    {
                        var pairCount = br.ReadInt32();
                        for (var p = 0; p < pairCount; p++)
                        {
                            _ = br.ReadByte(); // 0x08 int marker
                            var modBits = br.ReadInt32();
                            var valueMarker = br.ReadByte();
                            double starVal = valueMarker == 0x0c
                                ? br.ReadSingle()   // osu!.db >= 20250107 Int-Float
                                : br.ReadDouble();  // osu!.db < 20250107 Int-Double

                            if (modBits == 0)
                                stars[modeIdx] = starVal;
                        }
                    }
                }

                fs.Seek(12, SeekOrigin.Current); // drainTime, totalTime, previewTime

                var timingCount = br.ReadInt32();
                if (timingCount > 0)
                    fs.Seek((long)timingCount * 17, SeekOrigin.Current);

                var beatmapId = br.ReadInt32();
                var beatmapsetId = br.ReadInt32();
                _ = br.ReadInt32(); // threadId

                fs.Seek(4, SeekOrigin.Current); // 4 mode grades
                _ = br.ReadInt16(); // local offset
                _ = br.ReadSingle(); // stack leniency
                _ = br.ReadByte(); // gameplay mode
                _ = ReadOsuString(br); // source
                _ = ReadOsuString(br); // tags
                _ = br.ReadInt16(); // online offset
                _ = ReadOsuString(br); // title font
                _ = br.ReadBoolean(); // unplayed
                _ = br.ReadInt64(); // last played
                _ = br.ReadBoolean(); // isOsz2
                _ = ReadOsuString(br); // folder name
                _ = br.ReadInt64(); // last checked
                fs.Seek(5, SeekOrigin.Current); // 5 bool flags
                if (version < 20140609)
                    _ = br.ReadInt16();
                _ = br.ReadInt32(); // last mod time
                _ = br.ReadByte(); // mania scroll speed

                if (neededMd5s.Contains(md5))
                {
                    var meta = new OsuDbBeatmapMeta
                    {
                        Artist = artist,
                        Title = title,
                        Creator = creator,
                        Version = difficulty,
                        BeatmapId = beatmapId,
                        BeatmapsetId = beatmapsetId,
                    };
                    Array.Copy(stars, meta.NomodStars, 4);
                    map[md5] = meta;
                }
            }
        }
        catch
        {
            // Return any resolved entries if osu!.db was concurrently written
        }

        return map;
    }

    private static string ReadOsuString(BinaryReader br)
    {
        var flag = br.ReadByte();
        if (flag == 0x00)
            return string.Empty;

        var len = ReadUleb128(br);
        if (len <= 0)
            return string.Empty;

        var bytes = br.ReadBytes(len);
        return Encoding.UTF8.GetString(bytes);
    }

    private static int ReadUleb128(BinaryReader br)
    {
        var result = 0;
        var shift = 0;
        while (true)
        {
            var b = br.ReadByte();
            result |= (b & 0x7F) << shift;
            if ((b & 0x80) == 0)
                break;
            shift += 7;
        }
        return result;
    }

    public static double ComputeAccuracy(int modeInt, int geki, int c300, int katu, int c100, int c50, int miss)
    {
        return modeInt switch
        {
            1 => (c300 + c100 + miss) == 0 ? 100.0 : (c300 + 0.5 * c100) / (c300 + c100 + miss) * 100.0,
            2 => (c300 + c100 + c50 + katu + miss) == 0 ? 100.0 : (double)(c300 + c100 + c50) / (c300 + c100 + c50 + katu + miss) * 100.0,
            3 => (geki + c300 + katu + c100 + c50 + miss) == 0
                ? 100.0
                : (300.0 * (geki + c300) + 200.0 * katu + 100.0 * c100 + 50.0 * c50) / (300.0 * (geki + c300 + katu + c100 + c50 + miss)) * 100.0,
            _ => (c300 + c100 + c50 + miss) == 0
                ? 100.0
                : (300.0 * c300 + 100.0 * c100 + 50.0 * c50) / (300.0 * (c300 + c100 + c50 + miss)) * 100.0,
        };
    }

    public static string ComputeGrade(int modeInt, int geki, int c300, int katu, int c100, int c50, int miss, int mods)
    {
        var isSilver = (mods & ((1 << 3) | (1 << 10) | (1 << 20))) != 0; // HD, FL, FI
        var acc = ComputeAccuracy(modeInt, geki, c300, katu, c100, c50, miss);

        if (modeInt == 3) // osu!mania
        {
            if (acc >= 99.995) return isSilver ? "SSH" : "SS";
            if (acc >= 95.0) return isSilver ? "SH" : "S";
            if (acc >= 90.0) return "A";
            if (acc >= 80.0) return "B";
            if (acc >= 70.0) return "C";
            return "D";
        }

        if (modeInt == 2) // osu!catch
        {
            if (acc >= 99.995) return isSilver ? "SSH" : "SS";
            if (acc > 98.0) return isSilver ? "SH" : "S";
            if (acc > 94.0) return "A";
            if (acc > 90.0) return "B";
            if (acc > 85.0) return "C";
            return "D";
        }

        var total = c300 + c100 + c50 + miss;
        if (total == 0) return "D";
        var r300 = (double)c300 / total;
        var r50 = (double)c50 / total;

        if (r300 >= 0.99999) return isSilver ? "SSH" : "SS";
        if (r300 > 0.9 && r50 <= 0.01 && miss == 0) return isSilver ? "SH" : "S";
        if ((r300 > 0.8 && miss == 0) || r300 > 0.9) return "A";
        if ((r300 > 0.7 && miss == 0) || r300 > 0.8) return "B";
        if (r300 > 0.6) return "C";
        return "D";
    }

    public static List<string> DecodeMods(int mods)
    {
        var list = new List<string>();
        if (mods == 0) return list;

        (int Bit, string Name)[] table =
        [
            (1 << 0, "NF"), (1 << 1, "EZ"), (1 << 3, "HD"), (1 << 4, "HR"),
            (1 << 5, "SD"), (1 << 6, "DT"), (1 << 7, "RX"), (1 << 8, "HT"),
            (1 << 9, "NC"), (1 << 10, "FL"), (1 << 12, "SO"), (1 << 14, "PF"),
            (1 << 15, "4K"), (1 << 16, "5K"), (1 << 17, "6K"), (1 << 18, "7K"),
            (1 << 19, "8K"), (1 << 20, "FI"), (1 << 21, "RD"), (1 << 24, "9K"),
            (1 << 30, "MR"),
        ];

        var hasNc = (mods & (1 << 9)) != 0;
        var hasPf = (mods & (1 << 14)) != 0;

        foreach (var (bit, name) in table)
        {
            if ((mods & bit) == 0) continue;
            if (name == "DT" && hasNc) continue;
            if (name == "SD" && hasPf) continue;
            list.Add(name);
        }

        return list;
    }

    private List<SessionPlayItem> LoadSessionPlays()
    {
        try
        {
            if (File.Exists(_sessionHistoryPath))
            {
                var json = File.ReadAllText(_sessionHistoryPath);
                var items = JsonSerializer.Deserialize<List<SessionPlayItem>>(json, JsonOptions);
                if (items is not null)
                    return items;
            }
        }
        catch
        {
            // Ignore corrupt file
        }
        return [];
    }

    private void SaveSessionPlays(List<SessionPlayItem> items)
    {
        try
        {
            var dir = Path.GetDirectoryName(_sessionHistoryPath);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);

            File.WriteAllText(_sessionHistoryPath, JsonSerializer.Serialize(items, JsonOptions));
        }
        catch
        {
            // Ignore write errors
        }
    }
}
