// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using System.Text.Json.Serialization;

namespace RFL.DownloadSelector.Core.Models;

public sealed class ChromeInstallationInfo
{
    public string BrowserName { get; set; } = string.Empty;
    public bool Installed { get; set; }
    public string? ExecutablePath { get; set; }
    public string? Version { get; set; }
    public List<string> DiscoveredProfiles { get; set; } = [];
}

public sealed class NativeHostRegistrationStatus
{
    public bool RegistryKeyExists { get; set; }
    public bool ChromeRegistered { get; set; }
    public bool EdgeRegistered { get; set; }
    public string? ChromeRegisteredManifestPath { get; set; }
    public string? EdgeRegisteredManifestPath { get; set; }
    public string RegistryKeyPath { get; set; } = string.Empty;
    public string? RegisteredManifestPath { get; set; }
    public bool ManifestFileExists { get; set; }
    public bool HostExecutableExists { get; set; }
    public string? HostExecutablePath { get; set; }
    public List<string> AllowedOrigins { get; set; } = [];
    public bool MatchesActiveChannelOrigin { get; set; }
    public bool HasWildcardOrigin { get; set; }
    public bool IsHealthy => RegistryKeyExists && ManifestFileExists && HostExecutableExists && MatchesActiveChannelOrigin && !HasWildcardOrigin;
}

public sealed class RflExtensionStatus
{
    public bool InstalledInChrome { get; set; }
    public bool InstalledInEdge { get; set; }
    public bool InstalledInAnyBrowser => InstalledInChrome || InstalledInEdge;
    public string? ActiveChannelId { get; set; }
    public string? InstalledVersion { get; set; }
    public string? EdgeInstalledVersion { get; set; }
    public bool EnabledInDefaultProfile { get; set; }
    public bool EnabledInEdgeDefaultProfile { get; set; }
    public string? InstallLocationPath { get; set; }
    public string? EdgeInstallLocationPath { get; set; }
    public string ChromeStatusSummary { get; set; } = "Not detected";
    public string EdgeStatusSummary { get; set; } = "Not detected";
    public string StatusSummary { get; set; } = "Not detected";
}

public sealed class ConflictExtensionInfo
{
    [JsonPropertyName("key")]
    public string Key { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("extensionId")]
    public string ExtensionId { get; set; } = string.Empty;

    [JsonPropertyName("detected")]
    public bool Detected { get; set; }

    [JsonPropertyName("detectedInChrome")]
    public bool DetectedInChrome { get; set; }

    [JsonPropertyName("detectedInEdge")]
    public bool DetectedInEdge { get; set; }

    [JsonPropertyName("enabledInProfiles")]
    public List<string> EnabledInProfiles { get; set; } = [];

    [JsonPropertyName("chromeEnabledProfiles")]
    public List<string> ChromeEnabledProfiles { get; set; } = [];

    [JsonPropertyName("edgeEnabledProfiles")]
    public List<string> EdgeEnabledProfiles { get; set; } = [];

    [JsonPropertyName("disabledInProfiles")]
    public List<string> DisabledInProfiles { get; set; } = [];

    [JsonPropertyName("registryRegistered")]
    public bool RegistryRegistered { get; set; }

    [JsonPropertyName("detectedVersion")]
    public string? DetectedVersion { get; set; }

    [JsonPropertyName("userConfirmedDisabled")]
    public bool UserConfirmedDisabled { get; set; }

    [JsonPropertyName("detectionMethod")]
    public string DetectionMethod { get; set; } = string.Empty;

    [JsonPropertyName("isActiveConflict")]
    public bool IsActiveConflict =>
        Detected && (EnabledInProfiles.Count > 0 || (DisabledInProfiles.Count == 0 && RegistryRegistered && !UserConfirmedDisabled));

    [JsonPropertyName("guidance")]
    public string Guidance { get; set; } = string.Empty;
}

public sealed class ChromeIntegrationSnapshot
{
    public List<string> SupportedBrowsers { get; set; } = ["Google Chrome (Tested)", "Microsoft Edge (Tested)"];
    public ChromeInstallationInfo Chrome { get; set; } = new() { BrowserName = "Google Chrome" };
    public ChromeInstallationInfo Edge { get; set; } = new() { BrowserName = "Microsoft Edge" };
    public NativeHostRegistrationStatus NativeHost { get; set; } = new();
    public RflExtensionStatus RflExtension { get; set; } = new();
    public List<ConflictExtensionInfo> Conflicts { get; set; } = [];
    public bool HasActiveConflicts => Conflicts.Any(c => c.IsActiveConflict);
}
