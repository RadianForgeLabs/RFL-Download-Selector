// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using System.Text.Json.Serialization;

namespace RFL.DownloadSelector.Core.Models;

public sealed class NativeMessageRequest
{
    [JsonPropertyName("version")]
    public int Version { get; set; } = 1;

    [JsonPropertyName("requestId")]
    public string? RequestId { get; set; }

    [JsonPropertyName("action")]
    public string? Action { get; set; }

    [JsonPropertyName("manager")]
    public string? Manager { get; set; }

    [JsonPropertyName("url")]
    public string? Url { get; set; }

    [JsonPropertyName("filename")]
    public string? Filename { get; set; }

    [JsonPropertyName("referer")]
    public string? Referer { get; set; }

    [JsonPropertyName("mimeType")]
    public string? MimeType { get; set; }

    [JsonPropertyName("localPath")]
    public string? LocalPath { get; set; }

    [JsonPropertyName("userAgent")]
    public string? UserAgent { get; set; }

    [JsonPropertyName("format")]
    public string? Format { get; set; }

    [JsonPropertyName("interactive")]
    public bool? Interactive { get; set; }

    [JsonPropertyName("outputDir")]
    public string? OutputDir { get; set; }

    [JsonPropertyName("section")]
    public string? Section { get; set; }
}

public sealed class NativeMessageResponse
{
    [JsonPropertyName("ok")]
    public bool Ok { get; set; }

    [JsonPropertyName("success")]
    public bool Success => Ok;

    [JsonPropertyName("launched")]
    public bool Launched { get; set; }

    [JsonPropertyName("requestId")]
    public string? RequestId { get; set; }

    [JsonPropertyName("action")]
    public string? Action { get; set; }

    [JsonPropertyName("manager")]
    public string? Manager { get; set; }

    [JsonPropertyName("message")]
    public string? Message { get; set; }

    [JsonPropertyName("mechanism")]
    public string? Mechanism { get; set; }

    [JsonPropertyName("managers")]
    public Dictionary<string, ManagerInfo>? Managers { get; set; }

    [JsonPropertyName("idm")]
    public ManagerInfo? Idm => Managers != null && Managers.TryGetValue(AppKeys.Idm, out var m) ? m : null;

    [JsonPropertyName("fdm")]
    public ManagerInfo? Fdm => Managers != null && Managers.TryGetValue(AppKeys.Fdm, out var m) ? m : null;

    [JsonPropertyName("ytdlp")]
    public ManagerInfo? YtDlp => Managers != null && Managers.TryGetValue(AppKeys.YtDlp, out var m) ? m : null;

    [JsonPropertyName("ffmpeg")]
    public ManagerInfo? Ffmpeg => Managers != null && Managers.TryGetValue(AppKeys.Ffmpeg, out var m) ? m : null;

    [JsonPropertyName("decision")]
    public DownloadRouteDecision? Decision { get; set; }

    [JsonPropertyName("settings")]
    public PublicExtensionSettings? Settings { get; set; }

    [JsonPropertyName("conflicts")]
    public List<ConflictExtensionInfo>? Conflicts { get; set; }

    [JsonPropertyName("data")]
    public object? Data { get; set; }

    [JsonPropertyName("hostVersion")]
    public string? HostVersion { get; set; }

    [JsonPropertyName("protocolVersion")]
    public int ProtocolVersion { get; set; } = 2;

    [JsonPropertyName("os")]
    public string? Os { get; set; }

    [JsonPropertyName("runtime")]
    public string? Runtime { get; set; }

    [JsonPropertyName("status")]
    public string? Status { get; set; }
}

public sealed class PublicExtensionSettings
{
    [JsonPropertyName("preferredDownloader")]
    public string PreferredDownloader { get; set; } = "AskEveryTime";

    [JsonPropertyName("askEveryTime")]
    public bool AskEveryTime { get; set; } = true;

    [JsonPropertyName("allowChromeFallbackForNormal")]
    public bool AllowChromeFallbackForNormal { get; set; } = true;

    [JsonPropertyName("videoRoutingMode")]
    public string VideoRoutingMode { get; set; } = "YtDlpInteractive";

    [JsonPropertyName("defaultYtDlpFormat")]
    public string DefaultYtDlpFormat { get; set; } = "best";

    [JsonPropertyName("theme")]
    public string Theme { get; set; } = "Dark";
}
