// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using System.Text.Json;
using Microsoft.Win32;
using RFL.DownloadSelector.Core.Models;

namespace RFL.DownloadSelector.Core.Services;

public interface ISettingsService
{
    string DataDirectory { get; }
    string SettingsFilePath { get; }
    UserPreferences Load();
    void Save(UserPreferences preferences);
    UserPreferences ResetToDefaults();
    bool ApplyWindowsStartupSetting(bool enabled, string? executablePath);
}

public class SettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly object _lock = new();

    public string DataDirectory { get; }
    public string SettingsFilePath { get; }

    public SettingsService(string? customDataDirectory = null)
    {
        DataDirectory = !string.IsNullOrWhiteSpace(customDataDirectory)
            ? customDataDirectory
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "RADIANFORGELABS",
                "RFLDownloadSelector");

        SettingsFilePath = Path.Combine(DataDirectory, "settings.json");
    }

    public UserPreferences Load()
    {
        lock (_lock)
        {
            try
            {
                if (!File.Exists(SettingsFilePath))
                {
                    var defaults = new UserPreferences();
                    SaveInternal(defaults);
                    return defaults;
                }

                string json = File.ReadAllText(SettingsFilePath);
                if (string.IsNullOrWhiteSpace(json))
                {
                    return new UserPreferences();
                }

                var loaded = JsonSerializer.Deserialize<UserPreferences>(json, JsonOptions);
                if (loaded == null)
                {
                    return new UserPreferences();
                }

                NormalizeLoadedPreferences(loaded);
                return loaded;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[RFL.Settings] Failed reading settings ({ex.Message}). Backing up corrupted file and restoring defaults.");
                try
                {
                    if (File.Exists(SettingsFilePath))
                    {
                        string backup = SettingsFilePath + $".corrupt-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}";
                        File.Copy(SettingsFilePath, backup, overwrite: true);
                    }
                }
                catch { }

                var defaults = new UserPreferences();
                SaveInternal(defaults);
                return defaults;
            }
        }
    }

    public void Save(UserPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        lock (_lock)
        {
            NormalizeLoadedPreferences(preferences);
            SaveInternal(preferences);
        }
    }

    public UserPreferences ResetToDefaults()
    {
        lock (_lock)
        {
            var defaults = new UserPreferences();
            SaveInternal(defaults);
            return defaults;
        }
    }

    public bool ApplyWindowsStartupSetting(bool enabled, string? executablePath)
    {
        if (!OperatingSystem.IsWindows())
            return false;

        const string runKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string valueName = "RFLDownloadSelector";

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(runKeyPath, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(runKeyPath, writable: true);
            if (key == null) return false;

            if (enabled)
            {
                if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
                    return false;

                key.SetValue(valueName, $"\"{executablePath}\" --minimized");
            }
            else
            {
                key.DeleteValue(valueName, throwOnMissingValue: false);
            }

            return true;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[RFL.Settings] Failed updating startup registry entry: {ex.Message}");
            return false;
        }
    }

    private void SaveInternal(UserPreferences preferences)
    {
        Directory.CreateDirectory(DataDirectory);
        string json = JsonSerializer.Serialize(preferences, JsonOptions);
        string tempPath = SettingsFilePath + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, SettingsFilePath, overwrite: true);
    }

    private static void NormalizeLoadedPreferences(UserPreferences prefs)
    {
        prefs.ManualPaths ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        prefs.ConfirmedDisabledConflicts ??= new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(prefs.DefaultDownloadDirectory))
        {
            prefs.DefaultDownloadDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Downloads");
        }

        if (prefs.LogRetentionDays < 1 || prefs.LogRetentionDays > 365)
        {
            prefs.LogRetentionDays = 14;
        }

        if (string.IsNullOrWhiteSpace(prefs.DefaultYtDlpFormat))
        {
            prefs.DefaultYtDlpFormat = "best";
        }
    }
}
