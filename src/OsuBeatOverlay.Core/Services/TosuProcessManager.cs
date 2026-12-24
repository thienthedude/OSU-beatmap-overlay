using System.Diagnostics;
using System.Text.RegularExpressions;
using OsuBeatOverlay.Core.Models;

namespace OsuBeatOverlay.Core.Services;

public sealed partial class TosuProcessManager : IDisposable
{
    [GeneratedRegex(@"^\s*([A-Z0-9_]+)\s*=", RegexOptions.IgnoreCase)]
    private static partial Regex EnvKeyRegex();

    [GeneratedRegex(@"\x1B\[[0-9;]*[mK]")]
    private static partial Regex AnsiEscapeRegex();

    [GeneratedRegex(@"\b(v?\d+\.\d+\.\d+)\b", RegexOptions.IgnoreCase)]
    private static partial Regex TosuVersionRegex();

    private readonly object _lock = new();
    private readonly string _appDataFolderName;
    private Process? _managedProcess;
    private string _managedSourcePath = string.Empty;
    private string _managedRuntimePath = string.Empty;
    private int _managedPort;
    private bool _managedIngameOverlay;
    private string _lastResolvedPath = string.Empty;
    private string _lastError = string.Empty;
    private string _detectedVersion = string.Empty;
    private bool _disposed;

    public event Action? StateChanged;

    public TosuProcessManager(string? appDataFolderName = null)
    {
        _appDataFolderName = string.IsNullOrWhiteSpace(appDataFolderName) ? "OsuBeatOverlay" : appDataFolderName;
    }

    public string ManagedTosuStagingDirectory =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            _appDataFolderName,
            "tosu");

    public string DetectedTosuVersion
    {
        get
        {
            lock (_lock)
            {
                if (!string.IsNullOrWhiteSpace(_detectedVersion))
                    return _detectedVersion;
            }
            return ReadSavedVersionTag(ManagedTosuStagingDirectory);
        }
    }

    public bool IsManagedRunning
    {
        get
        {
            lock (_lock)
            {
                return _managedProcess is not null && !_managedProcess.HasExited;
            }
        }
    }

    public bool IsIngameOverlayActive
    {
        get
        {
            lock (_lock)
            {
                return _managedProcess is not null && !_managedProcess.HasExited && _managedIngameOverlay;
            }
        }
    }

    public string GetIngameHudUrl(string telemetryEndpoint)
    {
        var port = ExtractPort(telemetryEndpoint, 24050);
        return $"http://127.0.0.1:{port}/{TosuIngameHudExporter.FolderName}/index.html";
    }

    public bool IsAnyTosuRunning()
    {
        if (IsManagedRunning)
            return true;

        try
        {
            var procs = Process.GetProcessesByName("tosu");
            var any = procs.Length > 0;
            foreach (var p in procs) p.Dispose();
            return any;
        }
        catch
        {
            return false;
        }
    }

    public string ResolvedTosuPath =>
        !string.IsNullOrWhiteSpace(_managedRuntimePath) ? _managedRuntimePath : _lastResolvedPath;
    public string LastError => _lastError;

    /// <summary>
    /// tosu v4+ refuses to start its HTTP/WebSocket server if executed from a OneDrive folder
    /// or a Temp/archive folder. Detect those paths so we can stage tosu.exe into %LOCALAPPDATA%.
    /// </summary>
    public static bool IsBlockedRuntimePath(string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath))
            return false;

        var full = exePath.Replace('/', '\\');

        if (full.Contains(@"\OneDrive", StringComparison.OrdinalIgnoreCase))
            return true;

        foreach (var envVar in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
        {
            var od = Environment.GetEnvironmentVariable(envVar);
            if (!string.IsNullOrWhiteSpace(od) &&
                full.StartsWith(od.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        try
        {
            var tempRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\') + "\\";
            if (full.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        catch
        {
            // Ignore malformed path
        }

        return full.Contains(@"\Temp\", StringComparison.OrdinalIgnoreCase);
    }

    public static string PrepareRuntimeExecutablePath(string sourceExePath, string? stagingDirOverride = null)
    {
        if (!IsBlockedRuntimePath(sourceExePath))
            return sourceExePath;

        var stagingDir = !string.IsNullOrWhiteSpace(stagingDirOverride)
            ? stagingDirOverride
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "OsuBeatOverlay",
                "tosu");

        Directory.CreateDirectory(stagingDir);
        var targetExePath = Path.Combine(stagingDir, "tosu.exe");

        var needsCopy = true;
        if (File.Exists(targetExePath))
        {
            try
            {
                var srcInfo = new FileInfo(sourceExePath);
                var dstInfo = new FileInfo(targetExePath);
                if (srcInfo.Length == dstInfo.Length &&
                    Math.Abs((srcInfo.LastWriteTimeUtc - dstInfo.LastWriteTimeUtc).TotalSeconds) <= 2)
                {
                    needsCopy = false;
                }
            }
            catch
            {
                // At Windows boot, OneDrive Files-On-Demand may temporarily block metadata reads;
                // prefer our already-staged local copy if present instead of failing startup.
                needsCopy = false;
            }
        }

        if (needsCopy)
        {
            try
            {
                File.Copy(sourceExePath, targetExePath, overwrite: true);
            }
            catch
            {
                // If an existing copy is locked/in-use or OneDrive isn't ready yet, still prefer it over the blocked path
                if (!File.Exists(targetExePath))
                    throw;
            }
        }

        return targetExePath;
    }

    public static string ReadSavedVersionTag(string? tosuDir)
    {
        if (string.IsNullOrWhiteSpace(tosuDir))
            return string.Empty;
        try
        {
            var path = Path.Combine(tosuDir, "version.txt");
            if (File.Exists(path))
                return File.ReadAllText(path).Trim();
        }
        catch
        {
            // Ignore unreadable tag file
        }
        return string.Empty;
    }

    public static string ResolveTosuExecutablePath(string? configuredPath, string? appBaseDir = null, string? appDataFolderName = null)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            var trimmed = configuredPath.Trim().Trim('"');
            if (File.Exists(trimmed))
                return trimmed;

            var inDir = Path.Combine(trimmed, "tosu.exe");
            if (File.Exists(inDir))
                return inDir;
        }

        var baseDir = !string.IsNullOrWhiteSpace(appBaseDir) ? appBaseDir : AppContext.BaseDirectory;
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var folder = string.IsNullOrWhiteSpace(appDataFolderName) ? "OsuBeatOverlay" : appDataFolderName;

        var candidates = new List<string>();

        // If the user previously auto-updated tosu via GitHub Updater, prefer that newer managed binary first
        var managedDir = Path.Combine(localAppData, folder, "tosu");
        var managedExe = Path.Combine(managedDir, "tosu.exe");
        if (File.Exists(managedExe) && File.Exists(Path.Combine(managedDir, "version.txt")))
        {
            candidates.Add(managedExe);
        }

        candidates.Add(Path.Combine(baseDir, "tools", "tosu", "tosu.exe"));
        candidates.Add(Path.Combine(baseDir, "tosu", "tosu.exe"));
        candidates.Add(Path.Combine(baseDir, "tosu.exe"));
        candidates.Add(managedExe);
        if (!string.Equals(folder, "OsuBeatOverlay", StringComparison.OrdinalIgnoreCase))
        {
            candidates.Add(Path.Combine(localAppData, "OsuBeatOverlay", "tosu", "tosu.exe"));
        }

        // Dev-mode walk up to repo root tools/tosu/tosu.exe
        try
        {
            var dir = new DirectoryInfo(baseDir);
            for (var i = 0; i < 6 && dir is not null; i++)
            {
                candidates.Add(Path.Combine(dir.FullName, "tools", "tosu", "tosu.exe"));
                dir = dir.Parent;
            }
        }
        catch
        {
            // Ignore directory walk failures
        }

        foreach (var path in candidates)
        {
            if (File.Exists(path))
                return Path.GetFullPath(path);
        }

        return string.Empty;
    }

    public void ApplySettings(
        bool liveHudEnabled,
        bool autoManageTosu,
        string? configuredTosuPath,
        string telemetryEndpoint,
        bool enableIngameOverlay = false,
        AppSettings? hudSettings = null,
        bool allowStartProcess = true)
    {
        Process? processToKill = null;
        var shouldNotify = false;

        lock (_lock)
        {
            if (_disposed) return;

            _lastResolvedPath = ResolveTosuExecutablePath(configuredTosuPath, appDataFolderName: _appDataFolderName);
            _lastError = string.Empty;

            if (!liveHudEnabled || !autoManageTosu)
            {
                processToKill = DetachManagedLocked();
                shouldNotify = true;
            }
            else if (string.IsNullOrWhiteSpace(_lastResolvedPath))
            {
                processToKill = DetachManagedLocked();
                _lastError = "Không tìm thấy tosu.exe (chọn đường dẫn trong Cài đặt hoặc đặt vào tools/tosu/tosu.exe).";
                shouldNotify = true;
            }
            else if (!allowStartProcess)
            {
                processToKill = DetachManagedLocked();
                shouldNotify = true;
            }
            else
            {
                // Already running our managed process for the same path, port & ingame overlay flag?
                var desiredPort = ExtractPort(telemetryEndpoint, 24050);
                if (_managedProcess is not null && !_managedProcess.HasExited)
                {
                    if (string.Equals(_managedSourcePath, _lastResolvedPath, StringComparison.OrdinalIgnoreCase) &&
                        _managedPort == desiredPort &&
                        _managedIngameOverlay == enableIngameOverlay)
                    {
                        if (!string.IsNullOrWhiteSpace(_managedRuntimePath))
                        {
                            TosuIngameHudExporter.EnsureIngameHudAssets(_managedRuntimePath, hudSettings);
                        }
                        shouldNotify = true;
                    }
                    else
                    {
                        processToKill = DetachManagedLocked();
                    }
                }
            }
        }

        // Kill & dispose previous process OUTSIDE _lock to prevent ABBA deadlock with Process.Exited / OutputDataReceived!
        if (processToKill is not null)
        {
            KillAndDisposeDetachedProcess(processToKill);
        }

        if (shouldNotify)
        {
            StateChanged?.Invoke();
            return;
        }

        lock (_lock)
        {
            if (_disposed || !liveHudEnabled || !autoManageTosu || !allowStartProcess || string.IsNullOrWhiteSpace(_lastResolvedPath))
                return;

            // Don't spawn a duplicate if user already launched tosu externally
            if (IsAnyTosuRunning())
            {
                shouldNotify = true;
            }
            else
            {
                StartManagedLocked(_lastResolvedPath, telemetryEndpoint, enableIngameOverlay, hudSettings);
                shouldNotify = true;
            }
        }

        if (shouldNotify)
            StateChanged?.Invoke();
    }

    public void Restart(
        string? configuredTosuPath,
        string telemetryEndpoint,
        bool enableIngameOverlay = false,
        AppSettings? hudSettings = null)
    {
        Process? oldProc;
        lock (_lock)
        {
            if (_disposed) return;
            oldProc = DetachManagedLocked();
        }

        if (oldProc is not null)
        {
            KillAndDisposeDetachedProcess(oldProc);
        }

        lock (_lock)
        {
            if (_disposed) return;
            _lastResolvedPath = ResolveTosuExecutablePath(configuredTosuPath, appDataFolderName: _appDataFolderName);
            _lastError = string.Empty;

            if (string.IsNullOrWhiteSpace(_lastResolvedPath))
            {
                _lastError = "Không tìm thấy tosu.exe.";
            }
            else
            {
                StartManagedLocked(_lastResolvedPath, telemetryEndpoint, enableIngameOverlay, hudSettings);
            }
        }

        StateChanged?.Invoke();
    }

    public static void EnsureSilentSafeTosuEnv(
        string tosuExePath,
        string telemetryEndpoint,
        bool enableIngameOverlay = false)
    {
        var dir = Path.GetDirectoryName(tosuExePath);
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            return;

        var envPath = Path.Combine(dir, "tosu.env");
        var port = ExtractPort(telemetryEndpoint, 24050);

        var enforced = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["OPEN_DASHBOARD_ON_STARTUP"] = "false",
            // Default false keeps 100% zero DLL injection into osu!.exe; true only when explicitly opted-in for Exclusive Fullscreen
            ["ENABLE_INGAME_OVERLAY"] = enableIngameOverlay ? "true" : "false",
            ["SERVER_IP"] = "127.0.0.1",
            ["SERVER_PORT"] = port.ToString(),
        };

        var lines = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (File.Exists(envPath))
        {
            try
            {
                foreach (var rawLine in File.ReadAllLines(envPath))
                {
                    var match = EnvKeyRegex().Match(rawLine);
                    if (match.Success && enforced.TryGetValue(match.Groups[1].Value, out var forcedVal))
                    {
                        var key = match.Groups[1].Value.ToUpperInvariant();
                        lines.Add($"{key}={forcedVal}");
                        seen.Add(key);
                    }
                    else
                    {
                        lines.Add(rawLine);
                    }
                }
            }
            catch
            {
                lines.Clear();
                seen.Clear();
            }
        }
        else
        {
            lines.Add("DEBUG_LOG=false");
            lines.Add("ENABLE_AUTOUPDATE=false");
        }

        foreach (var (key, val) in enforced)
        {
            if (!seen.Contains(key))
                lines.Add($"{key}={val}");
        }

        try
        {
            File.WriteAllLines(envPath, lines);
        }
        catch
        {
            // Continue even if directory is read-only; env vars are also passed via ProcessStartInfo
        }
    }

    private void StartManagedLocked(
        string sourceExePath,
        string telemetryEndpoint,
        bool enableIngameOverlay,
        AppSettings? hudSettings)
    {
        try
        {
            var runtimeExePath = PrepareRuntimeExecutablePath(sourceExePath, ManagedTosuStagingDirectory);
            EnsureSilentSafeTosuEnv(runtimeExePath, telemetryEndpoint, enableIngameOverlay);
            TosuIngameHudExporter.EnsureIngameHudAssets(runtimeExePath, hudSettings);

            var workDir = Path.GetDirectoryName(runtimeExePath) ?? AppContext.BaseDirectory;
            var port = ExtractPort(telemetryEndpoint, 24050);

            var psi = new ProcessStartInfo
            {
                FileName = runtimeExePath,
                WorkingDirectory = workDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            psi.Environment["OPEN_DASHBOARD_ON_STARTUP"] = "false";
            psi.Environment["ENABLE_INGAME_OVERLAY"] = enableIngameOverlay ? "true" : "false";
            psi.Environment["SERVER_IP"] = "127.0.0.1";
            psi.Environment["SERVER_PORT"] = port.ToString();

            var proc = new Process
            {
                StartInfo = psi,
                EnableRaisingEvents = true,
            };

            // Drain stdout/stderr asynchronously and surface fatal startup errors (e.g., OneDrive/port bind)
            proc.OutputDataReceived += (_, e) => InspectTosuLogLine(proc, e.Data);
            proc.ErrorDataReceived += (_, e) => InspectTosuLogLine(proc, e.Data);
            proc.Exited += (_, _) =>
            {
                lock (_lock)
                {
                    if (ReferenceEquals(_managedProcess, proc))
                    {
                        _managedProcess = null;
                        _managedSourcePath = string.Empty;
                        _managedRuntimePath = string.Empty;
                        _managedPort = 0;
                        _managedIngameOverlay = false;
                    }
                }
                StateChanged?.Invoke();
            };

            if (!proc.Start())
            {
                _lastError = "Không thể khởi chạy tosu.exe.";
                proc.Dispose();
                return;
            }

            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
            _managedProcess = proc;
            _managedSourcePath = sourceExePath;
            _managedRuntimePath = runtimeExePath;
            _managedPort = port;
            _managedIngameOverlay = enableIngameOverlay;
            _lastError = string.Empty;
        }
        catch (Exception ex)
        {
            _lastError = $"Lỗi khởi chạy tosu.exe: {ex.Message}";
        }
    }

    private void InspectTosuLogLine(Process sourceProc, string? rawLine)
    {
        if (string.IsNullOrWhiteSpace(rawLine))
            return;

        var line = AnsiEscapeRegex().Replace(rawLine, string.Empty).Trim();
        if (line.Length == 0)
            return;

        // Capture live tosu version printed at startup (e.g. "4.27.0 00:00:00.164 Starting tosu")
        if (string.IsNullOrEmpty(_detectedVersion))
        {
            var vm = TosuVersionRegex().Match(line);
            if (vm.Success && (line.Contains("Starting tosu", StringComparison.OrdinalIgnoreCase) || line.Contains("latest version", StringComparison.OrdinalIgnoreCase)))
            {
                var ver = vm.Groups[1].Value;
                if (!ver.StartsWith('v')) ver = "v" + ver;
                lock (_lock)
                {
                    if (ReferenceEquals(_managedProcess, sourceProc))
                        _detectedVersion = ver;
                }
                StateChanged?.Invoke();
            }
        }

        if (line.Contains("Dashboard server started", StringComparison.OrdinalIgnoreCase))
        {
            var notify = false;
            lock (_lock)
            {
                if (ReferenceEquals(_managedProcess, sourceProc) && !string.IsNullOrEmpty(_lastError))
                {
                    _lastError = string.Empty;
                    notify = true;
                }
            }
            if (notify) StateChanged?.Invoke();
            return;
        }

        if (line.Contains("cannot run from", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("running tosu from an archive", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("EADDRINUSE", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("already in use", StringComparison.OrdinalIgnoreCase))
        {
            lock (_lock)
            {
                if (ReferenceEquals(_managedProcess, sourceProc))
                {
                    _lastError = line;
                }
            }
            StateChanged?.Invoke();
        }
    }

    private static int ExtractPort(string endpoint, int fallback)
    {
        try
        {
            var url = endpoint.Contains("://") ? endpoint : "http://" + endpoint;
            if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Port > 0)
                return uri.Port;
        }
        catch
        {
            // Use fallback
        }
        return fallback;
    }

    public void StopManaged()
    {
        Process? proc;
        lock (_lock)
        {
            proc = DetachManagedLocked();
        }

        // Kill & dispose OUTSIDE _lock so Process.Exited / OutputDataReceived callbacks never deadlock on _lock!
        if (proc is not null)
        {
            KillAndDisposeDetachedProcess(proc);
        }

        StateChanged?.Invoke();
    }

    private Process? DetachManagedLocked()
    {
        var proc = _managedProcess;
        _managedProcess = null;
        _managedSourcePath = string.Empty;
        _managedRuntimePath = string.Empty;
        _managedPort = 0;
        _managedIngameOverlay = false;
        return proc;
    }

    private static void KillAndDisposeDetachedProcess(Process proc)
    {
        try
        {
            proc.CancelOutputRead();
        }
        catch { }

        try
        {
            proc.CancelErrorRead();
        }
        catch { }

        try
        {
            if (!proc.HasExited)
                proc.Kill(entireProcessTree: true);
        }
        catch
        {
            // Process may have exited concurrently
        }
        finally
        {
            try { proc.Dispose(); } catch { }
        }
    }

    public void Dispose()
    {
        Process? proc;
        lock (_lock)
        {
            _disposed = true;
            proc = DetachManagedLocked();
        }

        if (proc is not null)
        {
            KillAndDisposeDetachedProcess(proc);
        }
    }
}
