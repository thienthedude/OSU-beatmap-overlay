using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using OsuBeatOverlay.Core.Models;

namespace OsuBeatOverlay.Core.Services;

public sealed partial class LocalLibraryService : ILocalLibraryService
{
    [GeneratedRegex(@"^(\d+)(?:\s|$|\.)")]
    private static partial Regex LeadingBeatmapsetIdRegex();

    [GeneratedRegex(@"^\s*BeatmapDirectory\s*=\s*(.+?)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex BeatmapDirectoryConfigRegex();

    [GeneratedRegex(@"^\s*Username\s*=\s*(.+?)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex UsernameConfigRegex();

    [GeneratedRegex(@"^\s*Fullscreen\s*=\s*(1|true)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex FullscreenConfigRegex();

    private readonly ConcurrentDictionary<long, byte> _ownedSetIds = new();
    private readonly object _watcherLock = new();
    private FileSystemWatcher? _watcher;
    private Timer? _rescanDebounceTimer;

    private string _configuredOsuDir = string.Empty;
    private string _processOsuDir = string.Empty;
    private string _resolvedOsuDir = string.Empty;
    private string _resolvedSongsDir = string.Empty;

    public event Action<int>? LibraryChanged;

    public bool IsLazerEdition => false;
    public string ResolvedOsuDirectory => _resolvedOsuDir;
    public string ResolvedSongsDirectory => _resolvedSongsDir;
    public int OwnedCount => _ownedSetIds.Count;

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
        _configuredOsuDir = configuredOsuDir?.Trim() ?? string.Empty;
        RefreshPathsAndScan();
    }

    public void UpdateFromOsuExecutable(string? osuExePath)
    {
        if (string.IsNullOrWhiteSpace(osuExePath))
            return;

        var dir = Path.GetDirectoryName(osuExePath);
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            return;

        if (!string.Equals(_processOsuDir, dir, StringComparison.OrdinalIgnoreCase))
        {
            _processOsuDir = dir;
            RefreshPathsAndScan();
        }
    }

    public void RefreshPathsAndScan()
    {
        var osuDir = ResolveOsuDirectory();
        var songsDir = ResolveSongsDirectory(osuDir);

        var songsDirChanged = !string.Equals(_resolvedSongsDir, songsDir, StringComparison.OrdinalIgnoreCase);
        _resolvedOsuDir = osuDir;
        _resolvedSongsDir = songsDir;

        RescanNow();

        if (songsDirChanged)
        {
            SetupWatcher(songsDir);
        }
    }

    public void RescanNow()
    {
        var songsDir = _resolvedSongsDir;
        if (string.IsNullOrWhiteSpace(songsDir) || !Directory.Exists(songsDir))
        {
            if (!_ownedSetIds.IsEmpty)
            {
                _ownedSetIds.Clear();
                LibraryChanged?.Invoke(0);
            }
            return;
        }

        var found = new HashSet<long>();
        try
        {
            foreach (var dirPath in Directory.EnumerateDirectories(songsDir))
            {
                var name = Path.GetFileName(dirPath);
                if (TryExtractSetId(name, out var id))
                    found.Add(id);
            }

            foreach (var filePath in Directory.EnumerateFiles(songsDir, "*.osz"))
            {
                var name = Path.GetFileNameWithoutExtension(filePath);
                if (TryExtractSetId(name, out var id))
                    found.Add(id);
            }
        }
        catch
        {
            // Folder might be transiently busy while osu! extracts
            return;
        }

        _ownedSetIds.Clear();
        foreach (var id in found)
            _ownedSetIds.TryAdd(id, 1);

        LibraryChanged?.Invoke(_ownedSetIds.Count);
    }

    public static bool TryExtractSetId(string? entryName, out long beatmapsetId)
    {
        beatmapsetId = 0;
        if (string.IsNullOrWhiteSpace(entryName))
            return false;

        var match = LeadingBeatmapsetIdRegex().Match(entryName.Trim());
        return match.Success && long.TryParse(match.Groups[1].Value, out beatmapsetId) && beatmapsetId > 0;
    }

    public string? GetOsuExecutablePath()
    {
        if (!string.IsNullOrWhiteSpace(_resolvedOsuDir))
        {
            var candidate = Path.Combine(_resolvedOsuDir, "osu!.exe");
            if (File.Exists(candidate))
                return candidate;
        }

        return null;
    }

    public string DetectOsuUsername()
    {
        if (string.IsNullOrWhiteSpace(_resolvedOsuDir) || !Directory.Exists(_resolvedOsuDir))
            return string.Empty;

        try
        {
            var cfgFiles = Directory.EnumerateFiles(_resolvedOsuDir, "osu!.*.cfg")
                .OrderByDescending(File.GetLastWriteTimeUtc);

            foreach (var cfg in cfgFiles)
            {
                foreach (var line in File.ReadLines(cfg))
                {
                    var match = UsernameConfigRegex().Match(line);
                    if (match.Success)
                    {
                        var name = match.Groups[1].Value.Trim();
                        if (!string.IsNullOrWhiteSpace(name))
                            return name;
                    }
                }
            }
        }
        catch
        {
            // Ignore unreadable config file
        }

        return string.Empty;
    }

    private string ResolveOsuDirectory()
    {
        if (IsValidOsuDir(_configuredOsuDir))
            return _configuredOsuDir;

        // If user pointed directly to Songs folder, accept its parent
        if (!string.IsNullOrWhiteSpace(_configuredOsuDir) &&
            Directory.Exists(_configuredOsuDir) &&
            Path.GetFileName(_configuredOsuDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
                .Equals("Songs", StringComparison.OrdinalIgnoreCase))
        {
            var parent = Path.GetDirectoryName(_configuredOsuDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (IsValidOsuDir(parent))
                return parent!;
        }

        if (IsValidOsuDir(_processOsuDir))
            return _processOsuDir;

        var fromRegistry = TryDetectOsuDirectoryFromRegistry();
        if (IsValidOsuDir(fromRegistry))
            return fromRegistry!;

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var commonCandidates = new[]
        {
            Path.Combine(localAppData, "osu!"),
            @"C:\osu!",
            @"D:\osu!",
            @"D:\Games\osu!",
            @"E:\osu!",
        };

        foreach (var candidate in commonCandidates)
        {
            if (IsValidOsuDir(candidate))
                return candidate;
        }

        return string.Empty;
    }

    private static bool IsValidOsuDir(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            return false;

        return File.Exists(Path.Combine(path, "osu!.exe")) ||
               Directory.Exists(Path.Combine(path, "Songs"));
    }

    private static string ResolveSongsDirectory(string osuDir)
    {
        if (string.IsNullOrWhiteSpace(osuDir) || !Directory.Exists(osuDir))
            return string.Empty;

        // Respect custom BeatmapDirectory in osu!.<user>.cfg if present
        try
        {
            var userCfg = Directory.EnumerateFiles(osuDir, "osu!.*.cfg")
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();

            if (userCfg is not null)
            {
                foreach (var line in File.ReadLines(userCfg))
                {
                    var match = BeatmapDirectoryConfigRegex().Match(line);
                    if (!match.Success)
                        continue;

                    var configured = match.Groups[1].Value.Trim();
                    if (string.IsNullOrWhiteSpace(configured))
                        break;

                    var resolved = Path.IsPathRooted(configured)
                        ? configured
                        : Path.Combine(osuDir, configured);

                    if (Directory.Exists(resolved))
                        return resolved;
                    break;
                }
            }
        }
        catch
        {
            // Fall back to default Songs subfolder
        }

        var defaultSongs = Path.Combine(osuDir, "Songs");
        return Directory.Exists(defaultSongs) ? defaultSongs : defaultSongs;
    }

    private static string? TryDetectOsuDirectoryFromRegistry()
    {
        var paths = new (RegistryKey Root, string SubKey)[]
        {
            (Registry.CurrentUser, @"Software\Classes\osu\shell\open\command"),
            (Registry.ClassesRoot, @"osu\shell\open\command"),
            (Registry.LocalMachine, @"SOFTWARE\Classes\osu\shell\open\command"),
        };

        foreach (var (root, subKey) in paths)
        {
            try
            {
                using var key = root.OpenSubKey(subKey);
                var raw = key?.GetValue(null)?.ToString();
                if (string.IsNullOrWhiteSpace(raw))
                    continue;

                var exePath = ExtractExePath(raw);
                if (!string.IsNullOrWhiteSpace(exePath))
                {
                    var dir = Path.GetDirectoryName(exePath);
                    if (!string.IsNullOrWhiteSpace(dir))
                        return dir;
                }
            }
            catch
            {
                // Ignore inaccessible registry hives
            }
        }

        return null;
    }

    private static string? ExtractExePath(string command)
    {
        var trimmed = command.Trim();
        if (trimmed.StartsWith('"'))
        {
            var endQuote = trimmed.IndexOf('"', 1);
            if (endQuote > 1)
                return trimmed[1..endQuote];
        }

        var exeIdx = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exeIdx > 0)
            return trimmed[..(exeIdx + 4)];

        return null;
    }

    private void SetupWatcher(string songsDir)
    {
        lock (_watcherLock)
        {
            _watcher?.Dispose();
            _watcher = null;

            if (string.IsNullOrWhiteSpace(songsDir) || !Directory.Exists(songsDir))
                return;

            try
            {
                _watcher = new FileSystemWatcher(songsDir)
                {
                    IncludeSubdirectories = false,
                    NotifyFilter = NotifyFilters.DirectoryName | NotifyFilters.FileName,
                    EnableRaisingEvents = true,
                };
                _watcher.Created += OnSongsChanged;
                _watcher.Deleted += OnSongsChanged;
                _watcher.Renamed += OnSongsChanged;
            }
            catch
            {
                _watcher?.Dispose();
                _watcher = null;
            }
        }
    }

    private void OnSongsChanged(object sender, FileSystemEventArgs e)
    {
        lock (_watcherLock)
        {
            _rescanDebounceTimer ??= new Timer(_ => RescanNow(), null, Timeout.Infinite, Timeout.Infinite);
            _rescanDebounceTimer.Change(600, Timeout.Infinite);
        }
    }

    public bool DetectOsuFullscreenFromCfg()
    {
        var osuDir = !string.IsNullOrWhiteSpace(_resolvedOsuDir) ? _resolvedOsuDir : ResolveOsuDirectory();
        if (string.IsNullOrWhiteSpace(osuDir) || !Directory.Exists(osuDir))
            return false;

        try
        {
            var userCfg = Directory.EnumerateFiles(osuDir, "osu!.*.cfg")
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();

            if (userCfg is null)
                return false;

            foreach (var line in File.ReadLines(userCfg))
            {
                if (FullscreenConfigRegex().IsMatch(line))
                    return true;
            }
        }
        catch
        {
            // Ignore read failures
        }

        return false;
    }

    public List<LocalRecentPlayItem> ReadRecentLocalScores(int limit = 30) =>
        LocalRecentPlaysService.ReadRecentLocalScores(_resolvedOsuDir, limit);

    public LocalRecentPlayItem? FindBestLocalScoreForBeatmap(
        long beatmapId,
        string? beatmapChecksum,
        int modeInt,
        string? preferredUsername = null) =>
        LocalRecentPlaysService.FindBestLocalScoreForBeatmap(_resolvedOsuDir, beatmapId, beatmapChecksum, modeInt, preferredUsername);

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
