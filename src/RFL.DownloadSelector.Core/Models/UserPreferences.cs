// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using System.Text.Json.Serialization;

namespace RFL.DownloadSelector.Core.Models;

public sealed class UserPreferences
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = 1;

    [JsonPropertyName("preferredDownloader")]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public PreferredDownloader PreferredDownloader { get; set; } = PreferredDownloader.AskEveryTime;

    [JsonPropertyName("askEveryTime")]
    public bool AskEveryTime { get; set; } = true;

    [JsonPropertyName("allowChromeFallbackForNormal")]
    public bool AllowChromeFallbackForNormal { get; set; } = true;

    [JsonPropertyName("videoRoutingMode")]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public VideoRoutingMode VideoRoutingMode { get; set; } = VideoRoutingMode.YtDlpInteractive;

    [JsonPropertyName("defaultYtDlpFormat")]
    public string DefaultYtDlpFormat { get; set; } = "best";

    [JsonPropertyName("preferFfmpegMuxing")]
    public bool PreferFfmpegMuxing { get; set; } = true;

    [JsonPropertyName("ytDlpCookiesFilePath")]
    public string YtDlpCookiesFilePath { get; set; } = string.Empty;

    [JsonPropertyName("defaultDownloadDirectory")]
    public string DefaultDownloadDirectory { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "Downloads");

    [JsonPropertyName("sanitizeFilenames")]
    public bool SanitizeFilenames { get; set; } = true;

    [JsonPropertyName("theme")]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public ThemePreference Theme { get; set; } = ThemePreference.Dark;

    [JsonPropertyName("startWithWindows")]
    public bool StartWithWindows { get; set; } = false;

    [JsonPropertyName("rescanApplicationsOnStartup")]
    public bool RescanApplicationsOnStartup { get; set; } = true;

    [JsonPropertyName("scanPathForTools")]
    public bool ScanPathForTools { get; set; } = true;

    [JsonPropertyName("verboseDiagnostics")]
    public bool VerboseDiagnostics { get; set; } = false;

    [JsonPropertyName("logRetentionDays")]
    public int LogRetentionDays { get; set; } = 14;

    [JsonPropertyName("activeExtensionChannel")]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public ExtensionChannel ActiveExtensionChannel { get; set; } = ExtensionChannel.Development;

    [JsonPropertyName("developmentExtensionId")]
    public string DevelopmentExtensionId { get; set; } = "necpkebhplaolkapnohkkdmncjoegdde";

    [JsonPropertyName("productionExtensionId")]
    public string ProductionExtensionId { get; set; } = string.Empty;

    [JsonPropertyName("manualPaths")]
    public Dictionary<string, string> ManualPaths { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonPropertyName("confirmedDisabledConflicts")]
    public Dictionary<string, DateTimeOffset> ConfirmedDisabledConflicts { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
