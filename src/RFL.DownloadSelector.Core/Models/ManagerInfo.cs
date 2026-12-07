// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using System.Text.Json.Serialization;

namespace RFL.DownloadSelector.Core.Models;

public sealed class ManagerInfo
{
    [JsonPropertyName("appKey")]
    public string AppKey { get; set; } = string.Empty;

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = string.Empty;

    [JsonPropertyName("installed")]
    public bool Installed { get; set; }

    [JsonPropertyName("version")]
    public string? Version { get; set; }

    [JsonPropertyName("executablePath")]
    public string? ExecutablePath { get; set; }

    [JsonPropertyName("supported")]
    public bool Supported { get; set; }

    [JsonPropertyName("exists")]
    public bool Exists { get; set; }

    [JsonPropertyName("passesValidation")]
    public bool PassesValidation { get; set; }

    [JsonPropertyName("isManualOverride")]
    public bool IsManualOverride { get; set; }

    [JsonPropertyName("detectionStatus")]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public ApplicationDetectionStatus DetectionStatus { get; set; } = ApplicationDetectionStatus.NotDetected;

    [JsonPropertyName("detectionMethod")]
    public string DetectionMethod { get; set; } = "None";

    [JsonPropertyName("statusMessage")]
    public string? StatusMessage { get; set; }

    [JsonPropertyName("mechanism")]
    public string? Mechanism { get; set; }

    [JsonPropertyName("guidance")]
    public string? Guidance { get; set; }

    [JsonPropertyName("officialUrl")]
    public string? OfficialUrl { get; set; }
}
