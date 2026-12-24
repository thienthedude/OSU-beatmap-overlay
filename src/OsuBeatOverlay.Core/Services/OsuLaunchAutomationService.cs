using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Xml.Linq;

namespace OsuBeatOverlay.Core.Services;

public sealed record LaunchAutomationStatus(
    string ResolvedOsuExecutablePath,
    bool LaunchShortcutExists,
    string LaunchShortcutPath,
    bool TaskTriggerInstalled,
    string TaskTriggerName);

public sealed record LaunchAutomationActionResult(
    bool Success,
    string Message,
    LaunchAutomationStatus Status);

/// <summary>
/// Manages zero-startup, anti-cheat-safe auto-launch mechanisms for both osu! stable and osu!lazer:
/// 1) Desktop launcher shortcut ("osu! (with OsuBeatOverlay).lnk") invoking `--launch-osu` (0% background RAM, no Admin).
/// 2) Windows Task Scheduler Event ID 4688 trigger watching `osu!.exe` creation (1-time UAC setup, works with stock osu! icon).
/// Never modifies osu!.exe, osu! config, or IFEO registry keys.
/// </summary>
public sealed class OsuLaunchAutomationService
{
    /// <summary>
    /// Canonical locale-independent Windows Audit Policy subcategory GUID for "Process Creation" (Event ID 4688).
    /// Using the GUID ensures `auditpol` works on every Windows display language (EN, VI, JP, etc.).
    /// </summary>
    public const string ProcessCreationSubcategoryGuid = "{0cce922b-69ae-11d9-bed3-505054503030}";

    private readonly bool _isLazerEdition;
    private readonly string _appDataFolderName;
    private readonly string _desktopDirOverride;
    private readonly object _cacheLock = new();
    private bool? _cachedTaskInstalled;
    private DateTimeOffset _cachedTaskCheckedAtUtc = DateTimeOffset.MinValue;

    public bool IsLazerEdition => _isLazerEdition;
    public string TaskName => _isLazerEdition
        ? @"\OsuBeatOverlay_AutoLaunch_Lazer"
        : @"\OsuBeatOverlay_AutoLaunch_Stable";

    public string ShortcutFileName => _isLazerEdition
        ? "osu!lazer (with OsuBeatOverlay).lnk"
        : "osu! (with OsuBeatOverlay).lnk";

    public string DesktopShortcutPath => Path.Combine(
        string.IsNullOrWhiteSpace(_desktopDirOverride)
            ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
            : _desktopDirOverride,
        ShortcutFileName);

    public OsuLaunchAutomationService(
        bool isLazerEdition,
        string? appDataFolderName = null,
        string? desktopDirOverride = null)
    {
        _isLazerEdition = isLazerEdition;
        _appDataFolderName = string.IsNullOrWhiteSpace(appDataFolderName)
            ? (isLazerEdition ? "OsuBeatOverlay-Lazer" : "OsuBeatOverlay")
            : appDataFolderName;
        _desktopDirOverride = desktopDirOverride ?? string.Empty;
    }

    public LaunchAutomationStatus GetStatus(string? resolvedOsuExePath, bool forceRefreshTaskQuery = false)
    {
        var osuPath = NormalizeFullPath(resolvedOsuExePath);
        var shortcutPath = DesktopShortcutPath;
        var shortcutExists = File.Exists(shortcutPath);
        bool taskInstalled;
        lock (_cacheLock)
        {
            var expired = (DateTimeOffset.UtcNow - _cachedTaskCheckedAtUtc).TotalSeconds > 30;
            if (forceRefreshTaskQuery || !_cachedTaskInstalled.HasValue || expired)
            {
                _cachedTaskInstalled = QueryTaskExists(TaskName);
                _cachedTaskCheckedAtUtc = DateTimeOffset.UtcNow;
            }
            taskInstalled = _cachedTaskInstalled.Value;
        }
        return new LaunchAutomationStatus(osuPath, shortcutExists, shortcutPath, taskInstalled, TaskName);
    }

    public LaunchAutomationActionResult CreateDesktopShortcut(string? resolvedOsuExePath, string? overlayExeOverride = null)
    {
        var overlayExe = ResolveCurrentOverlayExecutable(overlayExeOverride);
        if (string.IsNullOrWhiteSpace(overlayExe) || !File.Exists(overlayExe))
        {
            return new LaunchAutomationActionResult(
                false,
                "Không xác định được đường dẫn file OsuBeatOverlay.exe hiện tại.",
                GetStatus(resolvedOsuExePath));
        }

        var osuExe = NormalizeFullPath(resolvedOsuExePath);
        var shortcutPath = DesktopShortcutPath;
        var iconLocation = !string.IsNullOrWhiteSpace(osuExe) && File.Exists(osuExe)
            ? $"{osuExe},0"
            : $"{overlayExe},0";

        var description = _isLazerEdition
            ? "Mở osu!lazer kèm OsuBeatOverlay (tự thoát khi đóng game)"
            : "Mở osu! kèm OsuBeatOverlay (tự thoát khi đóng game)";

        try
        {
            var dir = Path.GetDirectoryName(shortcutPath);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);

            CreateWindowsShortcutCom(
                shortcutPath: shortcutPath,
                targetPath: overlayExe,
                arguments: "--launch-osu",
                workingDirectory: Path.GetDirectoryName(overlayExe) ?? string.Empty,
                iconLocation: iconLocation,
                description: description);

            return new LaunchAutomationActionResult(
                true,
                $"Đã tạo shortcut ngoài Desktop: {ShortcutFileName}",
                GetStatus(osuExe));
        }
        catch (Exception ex)
        {
            return new LaunchAutomationActionResult(
                false,
                $"Không thể tạo shortcut Desktop: {ex.Message}",
                GetStatus(osuExe));
        }
    }

    public LaunchAutomationActionResult RemoveDesktopShortcut(string? resolvedOsuExePath)
    {
        try
        {
            if (File.Exists(DesktopShortcutPath))
                File.Delete(DesktopShortcutPath);

            return new LaunchAutomationActionResult(
                true,
                "Đã xóa shortcut ngoài Desktop.",
                GetStatus(resolvedOsuExePath));
        }
        catch (Exception ex)
        {
            return new LaunchAutomationActionResult(
                false,
                $"Không thể xóa shortcut: {ex.Message}",
                GetStatus(resolvedOsuExePath));
        }
    }

    public async Task<LaunchAutomationActionResult> EnableTaskTriggerAsync(
        string? resolvedOsuExePath,
        string? overlayExeOverride = null,
        CancellationToken ct = default)
    {
        var osuExe = NormalizeFullPath(resolvedOsuExePath);
        if (string.IsNullOrWhiteSpace(osuExe) || !File.Exists(osuExe))
        {
            var hint = _isLazerEdition
                ? "Không tìm thấy file osu!.exe của osu!lazer. Hãy chọn đường dẫn osu!.exe ở mục bên trên trước."
                : "Không tìm thấy file osu!.exe trong thư mục osu!. Hãy chọn đúng thư mục cài osu! trước.";
            return new LaunchAutomationActionResult(false, hint, GetStatus(osuExe));
        }

        var overlayExe = ResolveCurrentOverlayExecutable(overlayExeOverride);
        if (string.IsNullOrWhiteSpace(overlayExe) || !File.Exists(overlayExe))
        {
            return new LaunchAutomationActionResult(
                false,
                "Không xác định được đường dẫn file thực thi OsuBeatOverlay hiện tại.",
                GetStatus(osuExe));
        }

        var userAccount = GetCurrentWindowsUserAccount();
        var taskXml = BuildTaskSchedulerXml(overlayExe, osuExe, userAccount);

        var workDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            _appDataFolderName,
            "automation");
        Directory.CreateDirectory(workDir);

        var xmlPath = Path.Combine(workDir, "auto-launch-task.xml");
        var scriptPath = Path.Combine(workDir, "enable-auto-launch.ps1");

        // Windows Task Scheduler schtasks /XML expects UTF-16 LE BOM XML
        await File.WriteAllTextAsync(xmlPath, taskXml, Encoding.Unicode, ct);
        var script = BuildEnableTaskPowerShellScript(TaskName, xmlPath);
        await File.WriteAllTextAsync(scriptPath, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), ct);

        var (exitCode, errorMsg) = await RunElevatedPowerShellScriptAsync(scriptPath, ct);
        if (exitCode != 0)
        {
            return new LaunchAutomationActionResult(false, errorMsg, GetStatus(osuExe));
        }

        var status = GetStatus(osuExe, forceRefreshTaskQuery: true);
        if (!status.TaskTriggerInstalled)
        {
            return new LaunchAutomationActionResult(
                false,
                "Lệnh đăng ký hoàn tất nhưng chưa thấy tác vụ trong Windows Task Scheduler. Vui lòng thử lại.",
                status);
        }

        return new LaunchAutomationActionResult(
            true,
            $"Đã kích hoạt tự động mở Overlay khi chạy {Path.GetFileName(osuExe)} (Windows Task Scheduler Event 4688).",
            status);
    }

    public async Task<LaunchAutomationActionResult> DisableTaskTriggerAsync(
        string? resolvedOsuExePath,
        CancellationToken ct = default)
    {
        if (!QueryTaskExists(TaskName))
        {
            return new LaunchAutomationActionResult(
                true,
                "Tác vụ tự khởi chạy đã được tắt.",
                GetStatus(resolvedOsuExePath));
        }

        var workDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            _appDataFolderName,
            "automation");
        Directory.CreateDirectory(workDir);

        var scriptPath = Path.Combine(workDir, "disable-auto-launch.ps1");
        var script = BuildDisableTaskPowerShellScript(TaskName);
        await File.WriteAllTextAsync(scriptPath, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), ct);

        var (exitCode, errorMsg) = await RunElevatedPowerShellScriptAsync(scriptPath, ct);
        if (exitCode != 0)
        {
            return new LaunchAutomationActionResult(false, errorMsg, GetStatus(resolvedOsuExePath));
        }

        return new LaunchAutomationActionResult(
            true,
            "Đã gỡ bỏ tác vụ tự khởi chạy theo osu!.exe khỏi Windows Task Scheduler.",
            GetStatus(resolvedOsuExePath, forceRefreshTaskQuery: true));
    }

    public static bool LaunchOsuProcess(string? osuExePath)
    {
        var full = NormalizeFullPath(osuExePath);
        if (string.IsNullOrWhiteSpace(full) || !File.Exists(full))
            return false;

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = full,
                WorkingDirectory = Path.GetDirectoryName(full) ?? string.Empty,
                UseShellExecute = true,
            });
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Pure, deterministic auto-exit evaluation used by the continuous 2s host watchdog.
    /// Ensures the overlay always exits cleanly after osu! closes—even if a Standalone window
    /// was temporarily visible at the 6s mark and closed later, or if osu! aborted during startup.
    /// </summary>
    public static bool ShouldAutoExitNow(
        bool autoExitEnabled,
        bool launchedForOsuSession,
        bool osuCurrentlyAlive,
        bool everSawOsuAlive,
        bool standaloneWindowVisible,
        TimeSpan timeSinceOsuLastSeen,
        TimeSpan timeSinceAppStart,
        double closedGraceSeconds = 5.0,
        double startupAbortGraceSeconds = 30.0)
    {
        if (!autoExitEnabled || osuCurrentlyAlive || standaloneWindowVisible)
            return false;

        if (everSawOsuAlive)
            return timeSinceOsuLastSeen.TotalSeconds >= closedGraceSeconds;

        // If launched specifically for an osu! session (--launch-osu / --auto-exit via Task Scheduler)
        // and osu! exited before showing a window (e.g. user cancelled osu! updater), clean up after grace window.
        return launchedForOsuSession && timeSinceAppStart.TotalSeconds >= startupAbortGraceSeconds;
    }

    /// <summary>
    /// Builds a valid Windows Task Scheduler 1.2 XML definition that listens for Security Event ID 4688
    /// matching the exact `osu!.exe` path and launches OsuBeatOverlay in the interactive user session
    /// with `--minimized --auto-exit` (LeastPrivilege — never elevated!).
    /// </summary>
    public static string BuildTaskSchedulerXml(string overlayExePath, string osuExePath, string userAccount)
    {
        var fullOverlay = Path.GetFullPath(overlayExePath);
        var overlayDir = Path.GetDirectoryName(fullOverlay) ?? string.Empty;
        var fullOsu = Path.GetFullPath(osuExePath);

        // Build XPath predicate safely even if the user folder contains apostrophes
        var xpathLiteral = BuildXPathStringLiteral(fullOsu);
        var xpathSelect =
            $"*[System[Provider[@Name='Microsoft-Windows-Security-Auditing'] and EventID=4688] " +
            $"and EventData[Data[@Name='NewProcessName'] and (Data={xpathLiteral})]]";

        var queryList = new XElement("QueryList",
            new XElement("Query",
                new XAttribute("Id", "0"),
                new XAttribute("Path", "Security"),
                new XElement("Select",
                    new XAttribute("Path", "Security"),
                    xpathSelect)));

        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        var doc = new XDocument(
            new XDeclaration("1.0", "UTF-16", null),
            new XElement(ns + "Task",
                new XAttribute("version", "1.2"),
                new XElement(ns + "RegistrationInfo",
                    new XElement(ns + "Author", userAccount),
                    new XElement(ns + "Description", "Automatically starts OsuBeatOverlay minimized when osu!.exe launches (zero background startup, anti-cheat safe).")),
                new XElement(ns + "Triggers",
                    new XElement(ns + "EventTrigger",
                        new XElement(ns + "Enabled", "true"),
                        new XElement(ns + "Subscription", queryList.ToString(SaveOptions.DisableFormatting)))),
                new XElement(ns + "Principals",
                    new XElement(ns + "Principal",
                        new XAttribute("id", "Author"),
                        new XElement(ns + "UserId", userAccount),
                        new XElement(ns + "LogonType", "InteractiveToken"),
                        new XElement(ns + "RunLevel", "LeastPrivilege"))),
                new XElement(ns + "Settings",
                    new XElement(ns + "MultipleInstancesPolicy", "IgnoreNew"),
                    new XElement(ns + "DisallowStartIfOnBatteries", "false"),
                    new XElement(ns + "StopIfGoingOnBatteries", "false"),
                    new XElement(ns + "AllowHardTerminate", "true"),
                    new XElement(ns + "StartWhenAvailable", "false"),
                    new XElement(ns + "RunOnlyIfNetworkAvailable", "false"),
                    new XElement(ns + "IdleSettings",
                        new XElement(ns + "StopOnIdleEnd", "false"),
                        new XElement(ns + "RestartOnIdle", "false")),
                    new XElement(ns + "AllowStartOnDemand", "true"),
                    new XElement(ns + "Enabled", "true"),
                    new XElement(ns + "Hidden", "false"),
                    new XElement(ns + "RunOnlyIfIdle", "false"),
                    new XElement(ns + "WakeToRun", "false"),
                    new XElement(ns + "ExecutionTimeLimit", "PT0S"),
                    new XElement(ns + "Priority", "7")),
                new XElement(ns + "Actions",
                    new XAttribute("Context", "Author"),
                    new XElement(ns + "Exec",
                        new XElement(ns + "Command", fullOverlay),
                        new XElement(ns + "Arguments", "--minimized --auto-exit"),
                        new XElement(ns + "WorkingDirectory", overlayDir)))));

        using var sw = new StringWriter();
        doc.Save(sw);
        return sw.ToString();
    }

    public static string BuildXPathStringLiteral(string value)
    {
        if (!value.Contains('\''))
            return $"'{value}'";
        if (!value.Contains('"'))
            return $"\"{value}\"";

        var parts = value.Split('\'');
        var sb = new StringBuilder("concat(");
        for (var i = 0; i < parts.Length; i++)
        {
            if (i > 0) sb.Append(", \"'\", ");
            sb.Append('\'').Append(parts[i]).Append('\'');
        }
        sb.Append(')');
        return sb.ToString();
    }

    public static string BuildEnableTaskPowerShellScript(string taskName, string xmlPath)
    {
        var safeTask = EscapePsSingleQuoted(taskName);
        var safeXml = EscapePsSingleQuoted(xmlPath);
        return $$"""
            $ErrorActionPreference = 'Stop'
            & "$env:SystemRoot\System32\auditpol.exe" /set /subcategory:"{{ProcessCreationSubcategoryGuid}}" /success:enable | Out-Null
            if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
            & "$env:SystemRoot\System32\schtasks.exe" /Create /TN '{{safeTask}}' /XML '{{safeXml}}' /F | Out-Null
            exit $LASTEXITCODE
            """;
    }

    public static string BuildDisableTaskPowerShellScript(string taskName)
    {
        var safeTask = EscapePsSingleQuoted(taskName);
        return $"""
            $ErrorActionPreference = 'SilentlyContinue'
            & "$env:SystemRoot\System32\schtasks.exe" /Delete /TN '{safeTask}' /F | Out-Null
            exit 0
            """;
    }

    private static bool QueryTaskExists(string taskName)
    {
        try
        {
            var schtasks = Path.Combine(Environment.SystemDirectory, "schtasks.exe");
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = schtasks,
                Arguments = $"/Query /TN \"{taskName}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            if (proc is null) return false;
            proc.WaitForExit(3000);
            return proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<(int ExitCode, string ErrorMessage)> RunElevatedPowerShellScriptAsync(
        string scriptPath,
        CancellationToken ct)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
                Verb = "runas",
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            };

            using var proc = Process.Start(psi);
            if (proc is null)
                return (-1, "Không thể khởi chạy trình cấu hình Windows Task Scheduler.");

            await proc.WaitForExitAsync(ct);
            if (proc.ExitCode != 0)
                return (proc.ExitCode, $"Windows trả về mã lỗi {proc.ExitCode} khi đăng ký Task Scheduler.");

            return (0, string.Empty);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return (1223, "Bạn đã hủy hộp thoại xác nhận quyền Admin (UAC).");
        }
        catch (Exception ex)
        {
            return (-1, $"Lỗi khi cấu hình Windows Task Scheduler: {ex.Message}");
        }
    }

    private static void CreateWindowsShortcutCom(
        string shortcutPath,
        string targetPath,
        string arguments,
        string workingDirectory,
        string iconLocation,
        string description)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("WScript.Shell COM không khả dụng trên hệ thống này.");

        var shell = Activator.CreateInstance(shellType)
            ?? throw new InvalidOperationException("Không thể khởi tạo WScript.Shell.");

        var shortcut = shellType.InvokeMember(
            "CreateShortcut",
            BindingFlags.InvokeMethod,
            null,
            shell,
            new object[] { shortcutPath })
            ?? throw new InvalidOperationException("CreateShortcut trả về null.");

        var scType = shortcut.GetType();
        scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath });
        scType.InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, new object[] { arguments });
        scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workingDirectory });
        scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { iconLocation });
        scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { description });
        scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
    }

    private static string ResolveCurrentOverlayExecutable(string? overridePath)
    {
        if (!string.IsNullOrWhiteSpace(overridePath))
            return Path.GetFullPath(overridePath);

        var processPath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(processPath) &&
            !processPath.EndsWith("dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            return Path.GetFullPath(processPath);
        }

        return processPath ?? string.Empty;
    }

    private static string GetCurrentWindowsUserAccount()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            if (!string.IsNullOrWhiteSpace(identity?.Name))
                return identity.Name;
        }
        catch
        {
            // Fallback to domain\user
        }

        return string.IsNullOrWhiteSpace(Environment.UserDomainName)
            ? Environment.UserName
            : $"{Environment.UserDomainName}\\{Environment.UserName}";
    }

    private static string NormalizeFullPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return string.Empty;
        try
        {
            return Path.GetFullPath(path.Trim().Trim('"'));
        }
        catch
        {
            return path.Trim().Trim('"');
        }
    }

    private static string EscapePsSingleQuoted(string value) => value.Replace("'", "''");
}
