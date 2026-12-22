using System.Text.Json;
using Microsoft.Win32;
using OsuBeatOverlay.Core.Models;

namespace OsuBeatOverlay.Core.Services;

public sealed class SettingsService
{
    private const string StartupRunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string DefaultStartupValueName = "OsuBeatOverlay";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string _settingsPath;
    private readonly string _startupValueName;
    private readonly object _lock = new();
    private AppSettings _current;

    public event Action<AppSettings>? SettingsChanged;

    public SettingsService(string? customSettingsPath = null, string? appDataFolderName = null, string? startupValueName = null)
    {
        _startupValueName = string.IsNullOrWhiteSpace(startupValueName) ? DefaultStartupValueName : startupValueName;

        if (!string.IsNullOrWhiteSpace(customSettingsPath))
        {
            _settingsPath = customSettingsPath;
        }
        else
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var folder = string.IsNullOrWhiteSpace(appDataFolderName) ? "OsuBeatOverlay" : appDataFolderName;
            var dir = Path.Combine(appData, folder);
            Directory.CreateDirectory(dir);
            _settingsPath = Path.Combine(dir, "settings.json");
        }

        _current = LoadInternal();
    }

    public AppSettings Current
    {
        get
        {
            lock (_lock)
            {
                return _current.Clone();
            }
        }
    }

    public AppSettings Update(AppSettings updated, bool applyStartupRegistry = true)
    {
        var normalized = updated.Clone();
        lock (_lock)
        {
            _current = normalized;
            SaveInternal(normalized);
        }

        if (applyStartupRegistry)
        {
            TryApplyStartupRegistration(normalized.StartWithWindows, _startupValueName);
        }

        SettingsChanged?.Invoke(normalized.Clone());
        return normalized.Clone();
    }

    public static bool TryApplyStartupRegistration(bool enabled, string? startupValueName = null)
    {
        var valueName = string.IsNullOrWhiteSpace(startupValueName) ? DefaultStartupValueName : startupValueName;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupRunKey, writable: true);
            if (key is null)
                return false;

            if (enabled)
            {
                var exePath = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath))
                    return false;

                key.SetValue(valueName, $"\"{exePath}\" --minimized");
            }
            else
            {
                if (key.GetValue(valueName) is not null)
                    key.DeleteValue(valueName, throwOnMissingValue: false);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    private AppSettings LoadInternal()
    {
        try
        {
            if (File.Exists(_settingsPath))
            {
                var json = File.ReadAllText(_settingsPath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded is not null)
                    return loaded.Clone();
            }
        }
        catch
        {
            // Fall back to defaults if file is corrupt
        }

        return new AppSettings();
    }

    private void SaveInternal(AppSettings settings)
    {
        try
        {
            var dir = Path.GetDirectoryName(_settingsPath);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);

            var json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(_settingsPath, json);
        }
        catch
        {
            // Ignore write failures cleanly
        }
    }
}
