// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using System.Text.Json.Serialization;

namespace RFL.DownloadSelector.Core.Models;

public enum DownloadRequestType
{
    Normal = 0,
    Torrent = 1,
    Magnet = 2,
    VideoMedia = 3,
    Unsupported = 4
}

public enum RouteActionType
{
    Handoff = 0,
    PromptUser = 1,
    RequireFdmForTorrent = 2,
    ChromeFallback = 3,
    YtDlpSetupRequired = 4,
    Rejected = 5
}

public sealed class DownloadRouteRequest
{
    public string Url { get; set; } = string.Empty;
    public string? Filename { get; set; }
    public string? Referer { get; set; }
    public string? MimeType { get; set; }
    public string? LocalPath { get; set; }
    public string? OutputDir { get; set; }
    public string? UserAgent { get; set; }
    public string? RequestedManager { get; set; }
    public string? YtDlpFormat { get; set; }
    public bool? Interactive { get; set; }
    public bool AllowPrompt { get; set; } = true;
}

public sealed class DownloadRouteDecision
{
    [JsonPropertyName("ok")]
    public bool Ok { get; set; }

    [JsonPropertyName("launched")]
    public bool Launched { get; set; }

    [JsonPropertyName("requestType")]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public DownloadRequestType RequestType { get; set; }

    [JsonPropertyName("routeAction")]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public RouteActionType RouteAction { get; set; }

    [JsonPropertyName("selectedManager")]
    public string SelectedManager { get; set; } = string.Empty;

    [JsonPropertyName("mechanism")]
    public string? Mechanism { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;

    [JsonPropertyName("recoveryAction")]
    public string? RecoveryAction { get; set; }

    [JsonPropertyName("officialDownloadUrl")]
    public string? OfficialDownloadUrl { get; set; }

    [JsonPropertyName("allowChromeFallback")]
    public bool AllowChromeFallback { get; set; }

    [JsonPropertyName("ffmpegAvailable")]
    public bool FfmpegAvailable { get; set; }

    [JsonPropertyName("warning")]
    public string? Warning { get; set; }

    [JsonPropertyName("deduplicated")]
    public bool Deduplicated { get; set; }
}
