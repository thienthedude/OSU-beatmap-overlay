using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using OsuBeatOverlay.Core.Models;
using OsuBeatOverlay.Core.Services;
using Realms;

namespace OsuBeatOverlay.Lazer.Core.Services;

/// <summary>
/// Read-only, lock-free osu!lazer library & local score reader powered by Realm Dynamic API.
/// Copies client.realm into a private local snapshot before reading so osu!lazer is never locked
/// and schema updates across osu!lazer releases never crash the overlay.
/// </summary>
public sealed partial class LazerRealmLibraryService : ILocalLibraryService
{
    [GeneratedRegex(@"^\s*FullPath\s*=\s*(.+?)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex StorageFullPathRegex();

    [GeneratedRegex(@"^\s*Username\s*=\s*(.+?)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex GameUsernameRegex();

    [GeneratedRegex(@"^\s*WindowMode\s*=\s*Fullscreen\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex FrameworkFullscreenRegex();

    private readonly ConcurrentDictionary<long, byte> _ownedSetIds = new();
    private readonly object _watcherLock = new();
    private readonly object _snapshotLock = new();
    private readonly string _snapshotCacheDir;

    private FileSystemWatcher? _watcher;
    private Timer? _rescanDebounceTimer;

    private string _configuredDataDir = string.Empty;
    private string _configuredExePath = string.Empty;
    private string _processExePath = string.Empty;
    private string _resolvedDataDir = string.Empty;
    private string _resolvedExePath = string.Empty;

    private long _lastRealmLength = -1;
    private DateTime _lastRealmWriteUtc = DateTime.MinValue;
    private List<LocalRecentPlayItem> _cachedScores = [];

    public event Action<int>? LibraryChanged;

    public bool IsLazerEdition => true;
    public string ResolvedOsuDirectory => _resolvedDataDir;
    public string ResolvedSongsDirectory => _resolvedDataDir;
    public int OwnedCount => _ownedSetIds.Count;

    public LazerRealmLibraryService(string? snapshotCacheDirOverride = null)
    {
        _snapshotCacheDir = !string.IsNullOrWhiteSpace(snapshotCacheDirOverride)
            ? snapshotCacheDirOverride
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "OsuBeatOverlay-Lazer",
                "realm-cache");
    }

    public bool IsOwned(long beatmapsetId) => _ownedSetIds.ContainsKey(beatmapsetId);

    public IReadOnlyCollection<long> GetOwnedIds() => _ownedSetIds.Keys.ToArray();

    public void MarkOwned(long beatmapsetId)
    {
        if (beatmapsetId <= 0)
            return;

        if (_ownedSetIds.TryAdd(beatmapsetId, 1))
        {
            LibraryChanged?.Invoke(_ownedSetIds.Count);
        }
    }

    public void Configure(string? configuredOsuDir, string? configuredExecutablePath = null)
    {
        _configuredDataDir = configuredOsuDir?.Trim() ?? string.Empty;
        _configuredExePath = configuredExecutablePath?.Trim() ?? string.Empty;
        RefreshPathsAndScan();
    }

    public void UpdateFromOsuExecutable(string? osuExePath)
    {
        if (string.IsNullOrWhiteSpace(osuExePath) || !File.Exists(osuExePath))
            return;

        if (!string.Equals(_processExePath, osuExePath, StringComparison.OrdinalIgnoreCase))
        {
            _processExePath = osuExePath;
            _resolvedExePath = ResolveLazerExecutablePath();
        }
    }

    public void RefreshPathsAndScan()
    {
        var dataDir = ResolveLazerDataDirectory();
        var dirChanged = !string.Equals(_resolvedDataDir, dataDir, StringComparison.OrdinalIgnoreCase);

        _resolvedDataDir = dataDir;
        _resolvedExePath = ResolveLazerExecutablePath();

        RescanNow();

        if (dirChanged)
        {
            SetupWatcher(dataDir);
        }
    }

    public void RescanNow()
    {
        var dataDir = _resolvedDataDir;
        var realmPath = string.IsNullOrWhiteSpace(dataDir) ? string.Empty : Path.Combine(dataDir, "client.realm");
        if (string.IsNullOrWhiteSpace(realmPath) || !File.Exists(realmPath))
        {
            if (!_ownedSetIds.IsEmpty)
            {
                _ownedSetIds.Clear();
                lock (_snapshotLock)
                {
                    _cachedScores = [];
                    _lastRealmLength = -1;
                    _lastRealmWriteUtc = DateTime.MinValue;
                }
                LibraryChanged?.Invoke(0);
            }
            return;
        }

        var (ownedIds, scores, ok) = ReadRealmSnapshotSafe(realmPath);
        if (!ok)
            return;

        _ownedSetIds.Clear();
        foreach (var id in ownedIds)
            _ownedSetIds.TryAdd(id, 1);

        lock (_snapshotLock)
        {
            _cachedScores = scores;
        }

        LibraryChanged?.Invoke(_ownedSetIds.Count);
    }

    public string? GetOsuExecutablePath()
    {
        if (!string.IsNullOrWhiteSpace(_resolvedExePath) && File.Exists(_resolvedExePath))
            return _resolvedExePath;

        var refreshed = ResolveLazerExecutablePath();
        _resolvedExePath = refreshed;
        return string.IsNullOrWhiteSpace(refreshed) ? null : refreshed;
    }

    public string DetectOsuUsername()
    {
        var dataDir = _resolvedDataDir;
        if (string.IsNullOrWhiteSpace(dataDir) || !Directory.Exists(dataDir))
            return string.Empty;

        var gameIni = Path.Combine(dataDir, "game.ini");
        if (!File.Exists(gameIni))
            return string.Empty;

        try
        {
            foreach (var line in File.ReadLines(gameIni))
            {
                var m = GameUsernameRegex().Match(line);
                if (m.Success)
                {
                    var name = m.Groups[1].Value.Trim();
                    if (!string.IsNullOrWhiteSpace(name))
                        return name;
                }
            }
        }
        catch
        {
            // Ignore unreadable game.ini
        }

        return string.Empty;
    }

    public bool DetectOsuFullscreenFromCfg()
    {
        var dataDir = _resolvedDataDir;
        if (string.IsNullOrWhiteSpace(dataDir) || !Directory.Exists(dataDir))
            return false;

        var fwIni = Path.Combine(dataDir, "framework.ini");
        if (!File.Exists(fwIni))
            return false;

        try
        {
            foreach (var line in File.ReadLines(fwIni))
            {
                if (FrameworkFullscreenRegex().IsMatch(line))
                    return true;
            }
        }
        catch
        {
            // Ignore unreadable framework.ini
        }

        return false;
    }

    public List<LocalRecentPlayItem> ReadRecentLocalScores(int limit = 30)
    {
        EnsureFreshCacheIfRealmChanged();
        lock (_snapshotLock)
        {
            return _cachedScores
                .OrderByDescending(s => s.PlayedAt, StringComparer.Ordinal)
                .Take(Math.Clamp(limit, 1, 100))
                .ToList();
        }
    }

    public LocalRecentPlayItem? FindBestLocalScoreForBeatmap(
        long beatmapId,
        string? beatmapChecksum,
        int modeInt,
        string? preferredUsername = null)
    {
        EnsureFreshCacheIfRealmChanged();
        List<LocalRecentPlayItem> snapshot;
        lock (_snapshotLock)
        {
            snapshot = _cachedScores;
        }

        if (snapshot.Count == 0)
            return null;

        var matches = snapshot.Where(s =>
            (beatmapId > 0 && s.BeatmapId == beatmapId) ||
            (!string.IsNullOrWhiteSpace(beatmapChecksum) &&
             string.Equals(s.BeatmapMd5, beatmapChecksum.Trim(), StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (matches.Count == 0)
            return null;

        var modeFiltered = matches.Where(s => s.ModeInt == modeInt).ToList();
        var candidates = modeFiltered.Count > 0 ? modeFiltered : matches;

        if (!string.IsNullOrWhiteSpace(preferredUsername))
        {
            var userFiltered = candidates
                .Where(s => string.Equals(s.PlayerName, preferredUsername.Trim(), StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (userFiltered.Count > 0)
                candidates = userFiltered;
        }

        return candidates.OrderByDescending(s => s.Score).FirstOrDefault();
    }

    private void EnsureFreshCacheIfRealmChanged()
    {
        if (string.IsNullOrWhiteSpace(_resolvedDataDir))
            return;

        var realmPath = Path.Combine(_resolvedDataDir, "client.realm");
        if (!File.Exists(realmPath))
            return;

        try
        {
            var info = new FileInfo(realmPath);
            if (info.Length != _lastRealmLength || Math.Abs((info.LastWriteTimeUtc - _lastRealmWriteUtc).TotalSeconds) > 1.0)
            {
                RescanNow();
            }
        }
        catch
        {
            // Ignore transient stat error
        }
    }

    /// <summary>
    /// Copies client.realm to a private snapshot file and inspects BeatmapSet & Score tables via Realm Dynamic API.
    /// Completely isolated from osu!lazer's live write transactions and resilient to future Realm schema changes.
    /// </summary>
    public (HashSet<long> OwnedBeatmapsetIds, List<LocalRecentPlayItem> Scores, bool Success) ReadRealmSnapshotSafe(string realmFilePath)
    {
        var owned = new HashSet<long>();
        var scores = new List<LocalRecentPlayItem>();

        lock (_snapshotLock)
        {
            Directory.CreateDirectory(_snapshotCacheDir);
            var snapshotPath = Path.Combine(_snapshotCacheDir, $"snapshot-{Guid.NewGuid():N}.realm");

            try
            {
                var info = new FileInfo(realmFilePath);
                using (var src = new FileStream(realmFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var dst = new FileStream(snapshotPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    src.CopyTo(dst);
                }

                var config = new RealmConfiguration(snapshotPath)
                {
                    IsReadOnly = true,
                    IsDynamic = true,
                };

                // Detach from any caller SynchronizationContext (WPF Dispatcher or test runner)
                // so Realm never posts async scheduler callbacks after this short-lived snapshot is disposed.
                var previousSyncContext = SynchronizationContext.Current;
                SynchronizationContext.SetSynchronizationContext(null);
                try
                {
                    using var realm = Realm.GetInstance(config);
                    ReadOwnedBeatmapsetsDynamic(realm, owned);
                    ReadScoresDynamic(realm, scores);
                }
                finally
                {
                    SynchronizationContext.SetSynchronizationContext(previousSyncContext);
                }

                _lastRealmLength = info.Length;
                _lastRealmWriteUtc = info.LastWriteTimeUtc;
                return (owned, scores, true);
            }
            catch
            {
                return (owned, scores, false);
            }
            finally
            {
                CleanupRealmSnapshotFiles(snapshotPath);
            }
        }
    }

    private static void ReadOwnedBeatmapsetsDynamic(Realm realm, HashSet<long> owned)
    {
        if (!realm.Schema.TryFindObjectSchema("BeatmapSet", out _))
            return;

        foreach (var setObj in realm.DynamicApi.All("BeatmapSet"))
        {
            if (GetDynamicBool(setObj, "DeletePending"))
                continue;

            var onlineId = GetDynamicLong(setObj, "OnlineID");
            if (onlineId > 0)
            {
                owned.Add(onlineId);
            }
        }
    }

    private static void ReadScoresDynamic(Realm realm, List<LocalRecentPlayItem> scores)
    {
        if (!realm.Schema.TryFindObjectSchema("Score", out _))
            return;

        foreach (var scoreObj in realm.DynamicApi.All("Score"))
        {
            if (GetDynamicBool(scoreObj, "DeletePending"))
                continue;

            var totalScore = GetDynamicLong(scoreObj, "TotalScore");
            var legacyScore = GetDynamicLong(scoreObj, "LegacyTotalScore");
            var scoreVal = totalScore > 0 ? totalScore : legacyScore;

            var rawAcc = GetDynamicDouble(scoreObj, "Accuracy");
            var accPct = rawAcc <= 1.0001 ? Math.Round(rawAcc * 100.0, 2) : Math.Round(rawAcc, 2);
            var maxCombo = (int)GetDynamicLong(scoreObj, "MaxCombo");
            var rankInt = (int)GetDynamicLong(scoreObj, "Rank");
            var rankStr = MapLazerRankInt(rankInt);

            var playedAt = string.Empty;
            if (TryGetDynamicDateTimeOffset(scoreObj, "Date", out var dt))
            {
                playedAt = dt.ToUniversalTime().ToString("O");
            }

            var modeInt = 0;
            if (TryGetDynamicObject(scoreObj, "Ruleset", out var rulesetObj) && rulesetObj is not null)
            {
                modeInt = (int)GetDynamicLong(rulesetObj, "OnlineID");
            }

            var playerName = string.Empty;
            if (TryGetDynamicObject(scoreObj, "User", out var userObj) && userObj is not null)
            {
                playerName = GetDynamicString(userObj, "Username");
            }

            long beatmapId = 0, beatmapsetId = 0;
            string md5 = GetDynamicString(scoreObj, "BeatmapHash");
            string title = string.Empty, artist = string.Empty, creator = string.Empty, version = string.Empty;
            double starRating = 0;

            if (TryGetDynamicObject(scoreObj, "BeatmapInfo", out var bmObj) && bmObj is not null)
            {
                beatmapId = GetDynamicLong(bmObj, "OnlineID");
                if (string.IsNullOrWhiteSpace(md5))
                    md5 = GetDynamicString(bmObj, "MD5Hash");
                version = GetDynamicString(bmObj, "DifficultyName");
                starRating = Math.Round(GetDynamicDouble(bmObj, "StarRating"), 2);

                if (TryGetDynamicObject(bmObj, "BeatmapSet", out var setObj) && setObj is not null)
                {
                    beatmapsetId = GetDynamicLong(setObj, "OnlineID");
                }

                if (TryGetDynamicObject(bmObj, "Metadata", out var metaObj) && metaObj is not null)
                {
                    title = GetDynamicString(metaObj, "Title");
                    if (string.IsNullOrWhiteSpace(title))
                        title = GetDynamicString(metaObj, "TitleUnicode");
                    artist = GetDynamicString(metaObj, "Artist");
                    if (string.IsNullOrWhiteSpace(artist))
                        artist = GetDynamicString(metaObj, "ArtistUnicode");
                    if (TryGetDynamicObject(metaObj, "Author", out var authObj) && authObj is not null)
                        creator = GetDynamicString(authObj, "Username");
                }
            }

            var (cGeki, c300, cKatu, c100, c50, cMiss) = ParseLazerStatisticsJson(GetDynamicString(scoreObj, "StatisticsJson"));
            var mods = ParseLazerModsJson(GetDynamicString(scoreObj, "ModsJson"));
            var isPerfect = cMiss == 0 && rankStr is "SS" or "SSH" or "S" or "SH";

            scores.Add(new LocalRecentPlayItem
            {
                BeatmapsetId = beatmapsetId,
                BeatmapId = beatmapId,
                BeatmapMd5 = md5,
                Title = string.IsNullOrWhiteSpace(title) ? $"Beatmap #{beatmapId}" : title,
                Artist = artist,
                Creator = creator,
                Version = version,
                CoverUrl = beatmapsetId > 0 ? $"https://assets.ppy.sh/beatmaps/{beatmapsetId}/covers/list.jpg" : string.Empty,
                PreviewUrl = beatmapsetId > 0 ? $"https://b.ppy.sh/preview/{beatmapsetId}.mp3" : string.Empty,
                ModeInt = modeInt,
                DifficultyRating = starRating,
                PlayerName = playerName,
                Rank = rankStr,
                Accuracy = accPct,
                Score = scoreVal,
                MaxCombo = maxCombo,
                Perfect = isPerfect,
                Mods = mods,
                CountGeki = cGeki,
                Count300 = c300,
                CountKatu = cKatu,
                Count100 = c100,
                Count50 = c50,
                CountMiss = cMiss,
                PlayedAt = playedAt,
            });
        }
    }

    public static (int Geki, int C300, int Katu, int C100, int C50, int Miss) ParseLazerStatisticsJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return (0, 0, 0, 0, 0, 0);

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return (0, 0, 0, 0, 0, 0);

            int geki = ReadJsonInt(root, "perfect");
            int c300 = ReadJsonInt(root, "great");
            int katu = ReadJsonInt(root, "good");
            int c100 = ReadJsonInt(root, "ok");
            int c50 = ReadJsonInt(root, "meh");
            int miss = ReadJsonInt(root, "miss");
            return (geki, c300, katu, c100, c50, miss);
        }
        catch
        {
            return (0, 0, 0, 0, 0, 0);
        }
    }

    public static List<string> ParseLazerModsJson(string? json)
    {
        var list = new List<string>();
        if (string.IsNullOrWhiteSpace(json))
            return list;

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                return list;

            foreach (var item in doc.RootElement.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Object &&
                    item.TryGetProperty("acronym", out var acr) &&
                    acr.ValueKind == JsonValueKind.String)
                {
                    var val = acr.GetString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(val))
                        list.Add(val);
                }
            }
        }
        catch
        {
            // Ignore malformed ModsJson
        }

        return list;
    }

    private static string MapLazerRankInt(int rankInt) => rankInt switch
    {
        0 => "D",
        1 => "C",
        2 => "B",
        3 => "A",
        4 => "S",
        5 => "SH",
        6 => "SS",
        7 => "SSH",
        _ => "F",
    };

    private string ResolveLazerDataDirectory()
    {
        if (IsValidLazerDataDir(_configuredDataDir))
            return _configuredDataDir;

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var defaultDir = Path.Combine(appData, "osu");

        // osu!lazer writes storage.ini in %APPDATA%\osu when user moves data folder to another drive
        var storageIni = Path.Combine(defaultDir, "storage.ini");
        if (File.Exists(storageIni))
        {
            try
            {
                foreach (var line in File.ReadLines(storageIni))
                {
                    var m = StorageFullPathRegex().Match(line);
                    if (m.Success)
                    {
                        var customPath = m.Groups[1].Value.Trim();
                        if (IsValidLazerDataDir(customPath))
                            return customPath;
                    }
                }
            }
            catch
            {
                // Fall back to default directory
            }
        }

        if (IsValidLazerDataDir(defaultDir))
            return defaultDir;

        return Directory.Exists(defaultDir) ? defaultDir : string.Empty;
    }

    private static bool IsValidLazerDataDir(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            return false;

        return File.Exists(Path.Combine(path, "client.realm")) ||
               File.Exists(Path.Combine(path, "game.ini")) ||
               File.Exists(Path.Combine(path, "framework.ini"));
    }

    private string ResolveLazerExecutablePath()
    {
        if (!string.IsNullOrWhiteSpace(_configuredExePath) && File.Exists(_configuredExePath))
            return _configuredExePath;

        if (!string.IsNullOrWhiteSpace(_processExePath) && File.Exists(_processExePath))
            return _processExePath;

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var candidates = new[]
        {
            Path.Combine(localAppData, "osulazer", "current", "osu!.exe"),
            Path.Combine(localAppData, "osulazer", "osu!.exe"),
            Path.Combine(localAppData, "osu-lazer", "current", "osu!.exe"),
        };

        foreach (var path in candidates)
        {
            if (File.Exists(path))
                return path;
        }

        // Check if registry osu:// handler points to osulazer
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Classes\osu\shell\open\command");
            var raw = key?.GetValue(null)?.ToString();
            if (!string.IsNullOrWhiteSpace(raw) && raw.Contains("lazer", StringComparison.OrdinalIgnoreCase))
            {
                var trimmed = raw.Trim();
                if (trimmed.StartsWith('"'))
                {
                    var end = trimmed.IndexOf('"', 1);
                    if (end > 1)
                    {
                        var exe = trimmed[1..end];
                        if (File.Exists(exe))
                            return exe;
                    }
                }
            }
        }
        catch
        {
            // Ignore inaccessible registry
        }

        return string.Empty;
    }

    private void SetupWatcher(string dataDir)
    {
        lock (_watcherLock)
        {
            _watcher?.Dispose();
            _watcher = null;

            if (string.IsNullOrWhiteSpace(dataDir) || !Directory.Exists(dataDir))
                return;

            try
            {
                _watcher = new FileSystemWatcher(dataDir, "client.realm")
                {
                    IncludeSubdirectories = false,
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
                    EnableRaisingEvents = true,
                };
                _watcher.Changed += OnRealmChanged;
                _watcher.Created += OnRealmChanged;
                _watcher.Renamed += OnRealmChanged;
            }
            catch
            {
                _watcher?.Dispose();
                _watcher = null;
            }
        }
    }

    private void OnRealmChanged(object sender, FileSystemEventArgs e)
    {
        lock (_watcherLock)
        {
            _rescanDebounceTimer ??= new Timer(_ => RescanNow(), null, Timeout.Infinite, Timeout.Infinite);
            _rescanDebounceTimer.Change(1500, Timeout.Infinite);
        }
    }

    private static bool TryGetDynamicValue(IRealmObjectBase obj, string propName, out RealmValue val)
    {
        val = default;
        if (obj.ObjectSchema is null || !obj.ObjectSchema.TryFindProperty(propName, out _))
            return false;

        try
        {
            val = obj.DynamicApi.Get<RealmValue>(propName);
            return val.Type != RealmValueType.Null;
        }
        catch
        {
            return false;
        }
    }

    private static bool GetDynamicBool(IRealmObjectBase obj, string propName) =>
        TryGetDynamicValue(obj, propName, out var v) && v.Type == RealmValueType.Bool && v.AsBool();

    private static long GetDynamicLong(IRealmObjectBase obj, string propName)
    {
        if (!TryGetDynamicValue(obj, propName, out var v))
            return 0;
        return v.Type == RealmValueType.Int ? v.AsInt64() : 0;
    }

    private static double GetDynamicDouble(IRealmObjectBase obj, string propName)
    {
        if (!TryGetDynamicValue(obj, propName, out var v))
            return 0;
        return v.Type switch
        {
            RealmValueType.Double => v.AsDouble(),
            RealmValueType.Float => v.AsFloat(),
            RealmValueType.Int => v.AsInt64(),
            _ => 0,
        };
    }

    private static string GetDynamicString(IRealmObjectBase obj, string propName) =>
        TryGetDynamicValue(obj, propName, out var v) && v.Type == RealmValueType.String
            ? (v.AsString() ?? string.Empty)
            : string.Empty;

    private static bool TryGetDynamicDateTimeOffset(IRealmObjectBase obj, string propName, out DateTimeOffset dt)
    {
        dt = default;
        if (!TryGetDynamicValue(obj, propName, out var v) || v.Type != RealmValueType.Date)
            return false;
        dt = v.AsDate();
        return true;
    }

    private static bool TryGetDynamicObject(IRealmObjectBase obj, string propName, out IRealmObjectBase? child)
    {
        child = null;
        if (!TryGetDynamicValue(obj, propName, out var v) || v.Type != RealmValueType.Object)
            return false;
        child = v.AsIRealmObject();
        return child is not null;
    }

    private static int ReadJsonInt(JsonElement obj, string prop)
    {
        foreach (var p in obj.EnumerateObject())
        {
            if (string.Equals(p.Name, prop, StringComparison.OrdinalIgnoreCase) &&
                p.Value.ValueKind == JsonValueKind.Number &&
                p.Value.TryGetInt32(out var val))
            {
                return val;
            }
        }
        return 0;
    }

    private static void CleanupRealmSnapshotFiles(string snapshotPath)
    {
        try { if (File.Exists(snapshotPath)) File.Delete(snapshotPath); } catch { }
        try { if (File.Exists(snapshotPath + ".lock")) File.Delete(snapshotPath + ".lock"); } catch { }
        try { if (File.Exists(snapshotPath + ".note")) File.Delete(snapshotPath + ".note"); } catch { }
        try { if (Directory.Exists(snapshotPath + ".management")) Directory.Delete(snapshotPath + ".management", recursive: true); } catch { }
    }

    public void Dispose()
    {
        lock (_watcherLock)
        {
            _watcher?.Dispose();
            _watcher = null;
            _rescanDebounceTimer?.Dispose();
            _rescanDebounceTimer = null;
        }
    }
}
