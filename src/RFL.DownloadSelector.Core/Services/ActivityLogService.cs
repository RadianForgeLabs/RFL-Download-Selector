// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using System.Text.Json;
using RFL.DownloadSelector.Core.Models;

namespace RFL.DownloadSelector.Core.Services;

public interface IActivityLogService
{
    string LogsDirectory { get; }
    IReadOnlyList<RoutingActivityEntry> GetRecentEntries(int maxCount = 100);
    void RecordRoutingEvent(
        DownloadRequestType requestType,
        string rawUrl,
        string? filename,
        string selectedManager,
        bool success,
        string outcome,
        string? mechanism = null,
        string? errorDetails = null);
    void WriteDiagnosticLog(string component, string message, bool isError = false);
    void ClearActivity();
    void PurgeOldLogs(int retentionDays);
}

public class ActivityLogService : IActivityLogService
{
    private const int MaxStoredEntries = 250;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly object _lock = new();
    private readonly string _activityFilePath;

    public string LogsDirectory { get; }

    public ActivityLogService(string? customDataDirectory = null)
    {
        string baseDir = !string.IsNullOrWhiteSpace(customDataDirectory)
            ? customDataDirectory
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "RADIANFORGELABS",
                "RFLDownloadSelector");

        LogsDirectory = Path.Combine(baseDir, "logs");
        _activityFilePath = Path.Combine(baseDir, "activity.json");
    }

    public IReadOnlyList<RoutingActivityEntry> GetRecentEntries(int maxCount = 100)
    {
        lock (_lock)
        {
            var entries = LoadInternal();
            return entries.Take(Math.Max(1, maxCount)).ToList();
        }
    }

    public void RecordRoutingEvent(
        DownloadRequestType requestType,
        string rawUrl,
        string? filename,
        string selectedManager,
        bool success,
        string outcome,
        string? mechanism = null,
        string? errorDetails = null)
    {
        string redactedUrl = SecurityValidator.RedactUrl(rawUrl);
        string host = ExtractSafeHost(rawUrl);
        string? safeFile = string.IsNullOrWhiteSpace(filename) ? null : SecurityValidator.SanitizeFilename(filename);

        var entry = new RoutingActivityEntry
        {
            TimestampUtc = DateTimeOffset.UtcNow,
            RequestType = requestType,
            SelectedManager = selectedManager,
            Host = host,
            RedactedUrl = redactedUrl,
            Filename = string.IsNullOrWhiteSpace(safeFile) ? null : safeFile,
            Success = success,
            Outcome = outcome,
            Mechanism = mechanism,
            ErrorDetails = errorDetails
        };

        lock (_lock)
        {
            try
            {
                var list = LoadInternal();
                list.Insert(0, entry);
                if (list.Count > MaxStoredEntries)
                {
                    list.RemoveRange(MaxStoredEntries, list.Count - MaxStoredEntries);
                }
                SaveInternal(list);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[RFL.Activity] Failed to store routing event: {ex.Message}");
            }
        }

        WriteDiagnosticLog(
            "Router",
            $"type={requestType} manager={selectedManager} host={host} url={redactedUrl} outcome={outcome}{(errorDetails != null ? $" error={errorDetails}" : string.Empty)}",
            isError: !success);
    }

    public void WriteDiagnosticLog(string component, string message, bool isError = false)
    {
        lock (_lock)
        {
            try
            {
                Directory.CreateDirectory(LogsDirectory);
                string fileName = $"rfl-selector-{DateTime.Now:yyyy-MM-dd}.log";
                string fullPath = Path.Combine(LogsDirectory, fileName);
                string level = isError ? "ERROR" : "INFO";
                string line = $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff}] [{level}] [{component}] {message}{Environment.NewLine}";
                File.AppendAllText(fullPath, line);
            }
            catch
            {
                // Never throw from logging
            }
        }
    }

    public void ClearActivity()
    {
        lock (_lock)
        {
            try
            {
                if (File.Exists(_activityFilePath))
                {
                    File.Delete(_activityFilePath);
                }
            }
            catch { }
        }
    }

    public void PurgeOldLogs(int retentionDays)
    {
        if (retentionDays < 1) retentionDays = 1;
        lock (_lock)
        {
            try
            {
                if (!Directory.Exists(LogsDirectory)) return;
                DateTime cutoff = DateTime.Now.AddDays(-retentionDays);
                foreach (var file in Directory.GetFiles(LogsDirectory, "rfl-selector-*.log"))
                {
                    if (File.GetLastWriteTime(file) < cutoff)
                    {
                        File.Delete(file);
                    }
                }
            }
            catch { }
        }
    }

    private List<RoutingActivityEntry> LoadInternal()
    {
        try
        {
            if (!File.Exists(_activityFilePath))
                return [];

            string json = File.ReadAllText(_activityFilePath);
            return JsonSerializer.Deserialize<List<RoutingActivityEntry>>(json, JsonOptions) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private void SaveInternal(List<RoutingActivityEntry> entries)
    {
        string? dir = Path.GetDirectoryName(_activityFilePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string json = JsonSerializer.Serialize(entries, JsonOptions);
        string temp = _activityFilePath + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, _activityFilePath, overwrite: true);
    }

    private static string ExtractSafeHost(string rawUrl)
    {
        if (Uri.TryCreate(rawUrl?.Trim(), UriKind.Absolute, out var uri))
        {
            if (uri.Scheme.Equals("magnet", StringComparison.OrdinalIgnoreCase))
                return "magnet-uri";
            return string.IsNullOrWhiteSpace(uri.Host) ? uri.Scheme : uri.Host;
        }
        return "invalid";
    }
}
