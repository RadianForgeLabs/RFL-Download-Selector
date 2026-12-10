// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using RFL.DownloadSelector.Core.Models;

namespace RFL.DownloadSelector.Core.Services;

public interface IChromeRegistryStore
{
    string? GetNativeHostManifestPath(string hostName);
    void SetNativeHostManifestPath(string hostName, string manifestPath);
    bool DeleteNativeHostKey(string hostName);
    bool HasChromeExtensionRegistryKey(string extensionId);
    bool HasNativeMessagingHostKey(string hostName);
    string? GetChromeNativeHostManifestPath(string hostName) => GetNativeHostManifestPath(hostName);
    string? GetEdgeNativeHostManifestPath(string hostName) => GetNativeHostManifestPath(hostName);
}

public sealed class WindowsChromeRegistryStore : IChromeRegistryStore
{
    private const string NativeHostsBase = @"Software\Google\Chrome\NativeMessagingHosts";
    private const string EdgeNativeHostsBase = @"Software\Microsoft\Edge\NativeMessagingHosts";
    private const string ChromeExtBase = @"Software\Google\Chrome\Extensions";
    private const string EdgeExtBase = @"Software\Microsoft\Edge\Extensions";

    public string? GetNativeHostManifestPath(string hostName)
        => GetChromeNativeHostManifestPath(hostName) ?? GetEdgeNativeHostManifestPath(hostName);

    public string? GetChromeNativeHostManifestPath(string hostName)
        => GetHostManifestFromBase(NativeHostsBase, hostName);

    public string? GetEdgeNativeHostManifestPath(string hostName)
        => GetHostManifestFromBase(EdgeNativeHostsBase, hostName);

    private static string? GetHostManifestFromBase(string basePath, string hostName)
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            using var hkcu = Registry.CurrentUser.OpenSubKey($@"{basePath}\{hostName}");
            var v = hkcu?.GetValue(null)?.ToString();
            if (!string.IsNullOrWhiteSpace(v)) return v;

            using var hklm = Registry.LocalMachine.OpenSubKey($@"{basePath}\{hostName}");
            v = hklm?.GetValue(null)?.ToString();
            if (!string.IsNullOrWhiteSpace(v)) return v;

            return null;
        }
        catch
        {
            return null;
        }
    }

    public void SetNativeHostManifestPath(string hostName, string manifestPath)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Windows Registry is only supported on Windows.");

        using var chromeKey = Registry.CurrentUser.CreateSubKey($@"{NativeHostsBase}\{hostName}", writable: true)
                              ?? throw new InvalidOperationException("Unable to open HKCU Chrome NativeMessagingHosts registry key.");
        chromeKey.SetValue(null, manifestPath, RegistryValueKind.String);

        // Also register for Microsoft Edge Native Messaging support
        using var edgeKey = Registry.CurrentUser.CreateSubKey($@"{EdgeNativeHostsBase}\{hostName}", writable: true);
        edgeKey?.SetValue(null, manifestPath, RegistryValueKind.String);
    }

    public bool DeleteNativeHostKey(string hostName)
    {
        if (!OperatingSystem.IsWindows()) return false;
        bool removed = false;
        foreach (string basePath in new[] { NativeHostsBase, EdgeNativeHostsBase })
        {
            try
            {
                using var parent = Registry.CurrentUser.OpenSubKey(basePath, writable: true);
                if (parent?.OpenSubKey(hostName) != null)
                {
                    parent.DeleteSubKeyTree(hostName, throwOnMissingSubKey: false);
                    removed = true;
                }
            }
            catch { }
        }
        return removed;
    }

    public bool HasChromeExtensionRegistryKey(string extensionId)
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            foreach (string basePath in new[] { ChromeExtBase, EdgeExtBase })
            {
                using var hkcu = Registry.CurrentUser.OpenSubKey($@"{basePath}\{extensionId}");
                if (hkcu != null) return true;
                using var hklm = Registry.LocalMachine.OpenSubKey($@"{basePath}\{extensionId}");
                if (hklm != null) return true;
                using var hklmWow = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32)
                    .OpenSubKey($@"{basePath}\{extensionId}");
                if (hklmWow != null) return true;
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    public bool HasNativeMessagingHostKey(string hostName)
        => !string.IsNullOrWhiteSpace(GetNativeHostManifestPath(hostName));
}

public class ChromeIntegrationService
{
    public const string FdmPrimaryExtensionId = "ahmpjcflkgiildlgicmcieglgoilbfdp";
    public const string FdmSecondaryExtensionId = "mdfcjfioplkdchnhcpcobaheocanedjg";
    public const string IdmExtensionId = "ngpampappnmepgilojfohadhhmbhlaek";
    public const string IdmEdgeExtensionId = "llbjbkhnmlidjebalopleeepgdfgcpec";

    private static readonly JsonSerializerOptions JsonIndented = new() { WriteIndented = true };

    private readonly ISystemProbe _probe;
    private readonly IChromeRegistryStore _registry;
    private readonly string _chromeUserDataDir;
    private readonly string _edgeUserDataDir;

    public ChromeIntegrationService(
        ISystemProbe? probe = null,
        IChromeRegistryStore? registryStore = null,
        string? customChromeUserDataDir = null,
        string? customEdgeUserDataDir = null)
    {
        _probe = probe ?? new WindowsSystemProbe();
        _registry = registryStore ?? new WindowsChromeRegistryStore();
        _chromeUserDataDir = !string.IsNullOrWhiteSpace(customChromeUserDataDir)
            ? customChromeUserDataDir
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Google",
                "Chrome",
                "User Data");
        _edgeUserDataDir = !string.IsNullOrWhiteSpace(customEdgeUserDataDir)
            ? customEdgeUserDataDir
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Microsoft",
                "Edge",
                "User Data");
    }

    public ChromeIntegrationSnapshot GetIntegrationSnapshot(UserPreferences prefs, string? expectedHostExecutablePath = null)
    {
        var chrome = DetectChrome();
        var edge = DetectEdge();
        var nativeHost = InspectNativeHostRegistration(prefs, expectedHostExecutablePath);
        var conflicts = DetectConflicts(prefs, chrome.DiscoveredProfiles, edge.DiscoveredProfiles);
        var rflStatus = InspectRflExtension(prefs, chrome.DiscoveredProfiles, edge.DiscoveredProfiles);

        return new ChromeIntegrationSnapshot
        {
            Chrome = chrome,
            Edge = edge,
            NativeHost = nativeHost,
            RflExtension = rflStatus,
            Conflicts = conflicts
        };
    }

    public ChromeInstallationInfo DetectChrome()
        => DetectChromiumBrowser("Google Chrome", FindChromeExecutable(), _chromeUserDataDir);

    public ChromeInstallationInfo DetectEdge()
        => DetectChromiumBrowser("Microsoft Edge", FindEdgeExecutable(), _edgeUserDataDir);

    private ChromeInstallationInfo DetectChromiumBrowser(string browserName, string? executablePath, string userDataDir)
    {
        var info = new ChromeInstallationInfo { BrowserName = browserName };

        if (!string.IsNullOrEmpty(executablePath) && _probe.FileExists(executablePath))
        {
            info.Installed = true;
            info.ExecutablePath = executablePath;
            var meta = _probe.GetFileMetadata(executablePath);
            info.Version = meta.ProductVersion ?? meta.FileVersion;
        }

        if (Directory.Exists(userDataDir))
        {
            foreach (var dir in Directory.GetDirectories(userDataDir))
            {
                string name = Path.GetFileName(dir);
                if (name.Equals("Default", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase))
                {
                    info.DiscoveredProfiles.Add(name);
                }
            }
        }

        return info;
    }

    public NativeHostRegistrationStatus InspectNativeHostRegistration(UserPreferences prefs, string? expectedHostExe = null)
    {
        string? expectedId = GetActiveExtensionId(prefs);
        string? expectedOrigin = !string.IsNullOrWhiteSpace(expectedId)
            ? $"chrome-extension://{expectedId}/"
            : null;

        string? chromeManifestPath = _registry.GetChromeNativeHostManifestPath(ProductMetadata.NativeHostName);
        string? edgeManifestPath = _registry.GetEdgeNativeHostManifestPath(ProductMetadata.NativeHostName);
        string? manifestPath = chromeManifestPath ?? edgeManifestPath ?? _registry.GetNativeHostManifestPath(ProductMetadata.NativeHostName);

        var status = new NativeHostRegistrationStatus
        {
            ChromeRegistered = !string.IsNullOrWhiteSpace(chromeManifestPath),
            EdgeRegistered = !string.IsNullOrWhiteSpace(edgeManifestPath),
            ChromeRegisteredManifestPath = chromeManifestPath,
            EdgeRegisteredManifestPath = edgeManifestPath,
            RegistryKeyExists = !string.IsNullOrWhiteSpace(manifestPath),
            RegistryKeyPath = $@"HKCU\Software\{{Google\Chrome, Microsoft\Edge}}\NativeMessagingHosts\{ProductMetadata.NativeHostName}",
            RegisteredManifestPath = manifestPath
        };

        if (!string.IsNullOrWhiteSpace(manifestPath) && File.Exists(manifestPath))
        {
            status.ManifestFileExists = true;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
                var root = doc.RootElement;

                if (root.TryGetProperty("path", out var pathProp) && pathProp.ValueKind == JsonValueKind.String)
                {
                    string? exe = pathProp.GetString();
                    status.HostExecutablePath = exe;
                    status.HostExecutableExists = !string.IsNullOrWhiteSpace(exe) &&
                                                  File.Exists(exe) &&
                                                  (string.IsNullOrWhiteSpace(expectedHostExe) ||
                                                   string.Equals(Path.GetFullPath(exe), Path.GetFullPath(expectedHostExe), StringComparison.OrdinalIgnoreCase));
                }

                if (root.TryGetProperty("allowed_origins", out var originsProp) && originsProp.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in originsProp.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.String)
                        {
                            string origin = item.GetString() ?? string.Empty;
                            status.AllowedOrigins.Add(origin);
                            if (origin.Contains('*'))
                            {
                                status.HasWildcardOrigin = true;
                            }
                        }
                    }
                }

                if (!string.IsNullOrWhiteSpace(expectedOrigin))
                {
                    status.MatchesActiveChannelOrigin = status.AllowedOrigins.Any(
                        o => string.Equals(o, expectedOrigin, StringComparison.OrdinalIgnoreCase));
                }
            }
            catch
            {
                status.ManifestFileExists = false;
            }
        }

        return status;
    }

    public (bool Success, string Message) RegisterOrRepairNativeHost(
        UserPreferences prefs,
        string hostExecutablePath,
        string manifestDirectory)
    {
        string? extId = GetActiveExtensionId(prefs);
        if (!SecurityValidator.IsValidExtensionId(extId))
        {
            string channelName = prefs.ActiveExtensionChannel == ExtensionChannel.Production
                ? "Production Store Extension ID"
                : "Development Extension ID";
            return (false, $"A valid 32-character Extension ID (lowercase a-p) is required for the active {channelName}.");
        }

        string? peErr = null;
        if (string.IsNullOrWhiteSpace(hostExecutablePath) ||
            !SecurityValidator.IsValidWindowsExecutableFile(hostExecutablePath, out peErr))
        {
            return (false, peErr ?? $"Native host executable was not found at '{hostExecutablePath}'.");
        }

        try
        {
            Directory.CreateDirectory(manifestDirectory);
            string manifestPath = Path.Combine(manifestDirectory, $"{ProductMetadata.NativeHostName}.json");
            string fullExe = Path.GetFullPath(hostExecutablePath);
            string exactOrigin = $"chrome-extension://{extId!.Trim().ToLowerInvariant()}/";

            var manifestPayload = new Dictionary<string, object>
            {
                ["name"] = ProductMetadata.NativeHostName,
                ["description"] = "RFL Download Selector Windows Native Messaging Host (RadianForgeLabs / RFL Studios)",
                ["path"] = fullExe,
                ["type"] = "stdio",
                ["allowed_origins"] = new[] { exactOrigin }
            };

            string json = JsonSerializer.Serialize(manifestPayload, JsonIndented);
            File.WriteAllText(manifestPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            _registry.SetNativeHostManifestPath(ProductMetadata.NativeHostName, Path.GetFullPath(manifestPath));

            return (true, $"Native Messaging host registered for Chrome & Edge ({prefs.ActiveExtensionChannel} channel: {exactOrigin}).");
        }
        catch (Exception ex)
        {
            return (false, $"Failed registering Native Messaging host: {ex.Message}");
        }
    }

    public (bool Success, string Message) UninstallNativeHostRegistration(string? manifestDirectory = null)
    {
        try
        {
            string? regManifest = _registry.GetNativeHostManifestPath(ProductMetadata.NativeHostName);
            bool removedReg = _registry.DeleteNativeHostKey(ProductMetadata.NativeHostName);

            bool removedFile = false;
            if (!string.IsNullOrWhiteSpace(regManifest) && File.Exists(regManifest))
            {
                File.Delete(regManifest);
                removedFile = true;
            }

            if (!string.IsNullOrWhiteSpace(manifestDirectory))
            {
                string localManifest = Path.Combine(manifestDirectory, $"{ProductMetadata.NativeHostName}.json");
                if (File.Exists(localManifest))
                {
                    File.Delete(localManifest);
                    removedFile = true;
                }
            }

            return (true, removedReg || removedFile
                ? "Removed RFL Native Messaging registration cleanly."
                : "No active RFL Native Messaging registration was present.");
        }
        catch (Exception ex)
        {
            return (false, $"Error removing Native Messaging registration: {ex.Message}");
        }
    }

    public async Task<(bool Success, string Message, NativeMessageResponse? HealthResponse)> TestNativeHostConnectionAsync(
        string hostExecutablePath,
        CancellationToken cancellationToken = default)
    {
        string? peErr = null;
        if (string.IsNullOrWhiteSpace(hostExecutablePath) ||
            !SecurityValidator.IsValidWindowsExecutableFile(hostExecutablePath, out peErr))
        {
            return (false, peErr ?? "Native Messaging host executable not found.", null);
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = hostExecutablePath,
                WorkingDirectory = Path.GetDirectoryName(hostExecutablePath) ?? AppContext.BaseDirectory,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc == null)
                return (false, "Unable to spawn RFL.DownloadSelector.Host.exe.", null);

            var protocol = new NativeMessageProtocol();
            await protocol.WriteMessageAsync(proc.StandardInput.BaseStream, "{\"version\":2,\"action\":\"health\"}", cancellationToken);

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(5));

            string? rawJson = await protocol.ReadMessageAsync(proc.StandardOutput.BaseStream, cts.Token);
            try { proc.StandardInput.Close(); } catch { }
            try { if (!proc.WaitForExit(1000)) proc.Kill(entireProcessTree: true); } catch { }

            if (string.IsNullOrWhiteSpace(rawJson))
                return (false, "Native host exited without sending a response.", null);

            var resp = JsonSerializer.Deserialize<NativeMessageResponse>(rawJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (resp != null && resp.Ok)
            {
                return (true, $"Connected cleanly · Host v{resp.HostVersion ?? ProductMetadata.Version} (Protocol v{resp.ProtocolVersion})", resp);
            }

            return (false, resp?.Message ?? "Native host reported unhealthy state.", resp);
        }
        catch (Exception ex)
        {
            return (false, $"Native Messaging connection test failed: {ex.Message}", null);
        }
    }

    public List<ConflictExtensionInfo> DetectConflicts(UserPreferences prefs, IEnumerable<string> profiles)
        => DetectConflictsCore(prefs, profiles, [], includeBrowserPrefix: false);

    public List<ConflictExtensionInfo> DetectConflicts(UserPreferences prefs, IEnumerable<string> chromeProfiles, IEnumerable<string> edgeProfiles)
        => DetectConflictsCore(prefs, chromeProfiles, edgeProfiles, includeBrowserPrefix: true);

    private List<ConflictExtensionInfo> DetectConflictsCore(
        UserPreferences prefs,
        IEnumerable<string> chromeProfiles,
        IEnumerable<string> edgeProfiles,
        bool includeBrowserPrefix)
    {
        var list = new List<ConflictExtensionInfo>();
        var chromeList = chromeProfiles.ToList();
        var edgeList = edgeProfiles.ToList();

        // 1. Free Download Manager Browser Integration (Chrome & Edge)
        var fdmConflict = BuildConflictEntry(
            key: AppKeys.Fdm,
            name: "Free Download Manager Browser Extension",
            extensionIds: [FdmPrimaryExtensionId, FdmSecondaryExtensionId],
            nativeHostName: "org.freedownloadmanager.fdm5.cnh",
            chromeProfiles: chromeList,
            edgeProfiles: edgeList,
            includeBrowserPrefix: includeBrowserPrefix,
            prefs: prefs,
            guidance: "Open chrome://extensions or edge://extensions, locate 'Free Download Manager', and toggle it OFF (do not uninstall FDM desktop app). RFL will continue routing downloads and torrents to FDM safely.");
        list.Add(fdmConflict);

        // 2. Internet Download Manager Integration Module (Chrome & Edge)
        var idmConflict = BuildConflictEntry(
            key: AppKeys.Idm,
            name: "IDM Integration Module",
            extensionIds: [IdmExtensionId, IdmEdgeExtensionId],
            nativeHostName: "com.tonec.idm",
            chromeProfiles: chromeList,
            edgeProfiles: edgeList,
            includeBrowserPrefix: includeBrowserPrefix,
            prefs: prefs,
            guidance: "Open chrome://extensions or edge://extensions, locate 'IDM Integration Module', and toggle it OFF (keep IDM desktop app installed). This prevents IDM from stealing downloads before the RFL chooser opens.");
        list.Add(idmConflict);

        return list;
    }

    public RflExtensionStatus InspectRflExtension(UserPreferences prefs, IEnumerable<string> profiles)
        => InspectRflExtension(prefs, profiles, []);

    public RflExtensionStatus InspectRflExtension(UserPreferences prefs, IEnumerable<string> chromeProfiles, IEnumerable<string> edgeProfiles)
    {
        string? activeId = GetActiveExtensionId(prefs);
        var status = new RflExtensionStatus
        {
            ActiveChannelId = activeId
        };

        if (!SecurityValidator.IsValidExtensionId(activeId))
        {
            string msg = $"Invalid or unconfigured {prefs.ActiveExtensionChannel} extension ID";
            status.ChromeStatusSummary = msg;
            status.EdgeStatusSummary = msg;
            status.StatusSummary = msg;
            return status;
        }

        foreach (string profile in chromeProfiles)
        {
            var probe = ProbeExtensionInProfile(_chromeUserDataDir, profile, activeId!);
            if (probe.Found)
            {
                status.InstalledInChrome = true;
                status.InstalledVersion ??= probe.Version;
                status.InstallLocationPath ??= probe.Path;
                if (profile.Equals("Default", StringComparison.OrdinalIgnoreCase) && probe.Enabled)
                {
                    status.EnabledInDefaultProfile = true;
                }
            }
        }

        foreach (string profile in edgeProfiles)
        {
            var probe = ProbeExtensionInProfile(_edgeUserDataDir, profile, activeId!);
            if (probe.Found)
            {
                status.InstalledInEdge = true;
                status.EdgeInstalledVersion ??= probe.Version;
                status.EdgeInstallLocationPath ??= probe.Path;
                if (profile.Equals("Default", StringComparison.OrdinalIgnoreCase) && probe.Enabled)
                {
                    status.EnabledInEdgeDefaultProfile = true;
                }
            }
        }

        status.ChromeStatusSummary = status.InstalledInChrome
            ? $"Detected (v{status.InstalledVersion ?? "unpacked"}){(status.EnabledInDefaultProfile ? " · Enabled" : "")}"
            : "Not detected in Chrome profiles";

        status.EdgeStatusSummary = status.InstalledInEdge
            ? $"Detected (v{status.EdgeInstalledVersion ?? "unpacked"}){(status.EnabledInEdgeDefaultProfile ? " · Enabled" : "")}"
            : "Not detected in Edge profiles";

        if (status.InstalledInChrome && status.InstalledInEdge)
        {
            status.StatusSummary = $"Chrome: v{status.InstalledVersion ?? "unpacked"} · Edge: v{status.EdgeInstalledVersion ?? "unpacked"}";
        }
        else if (status.InstalledInChrome)
        {
            status.StatusSummary = $"Chrome: Detected (v{status.InstalledVersion ?? "unpacked"}) · Edge: Not detected";
        }
        else if (status.InstalledInEdge)
        {
            status.StatusSummary = $"Chrome: Not detected · Edge: Detected (v{status.EdgeInstalledVersion ?? "unpacked"})";
        }
        else
        {
            status.StatusSummary = "Not detected in local Chrome or Edge profiles";
        }

        return status;
    }

    public static string? GetActiveExtensionId(UserPreferences prefs)
    {
        return prefs.ActiveExtensionChannel == ExtensionChannel.Production
            ? prefs.ProductionExtensionId?.Trim()
            : prefs.DevelopmentExtensionId?.Trim();
    }

    private ConflictExtensionInfo BuildConflictEntry(
        string key,
        string name,
        string[] extensionIds,
        string nativeHostName,
        List<string> chromeProfiles,
        List<string> edgeProfiles,
        bool includeBrowserPrefix,
        UserPreferences prefs,
        string guidance)
    {
        var conflict = new ConflictExtensionInfo
        {
            Key = key,
            Name = name,
            ExtensionId = extensionIds[0],
            Guidance = guidance,
            UserConfirmedDisabled = prefs.ConfirmedDisabledConflicts.ContainsKey(key)
        };

        var methods = new List<string>();
        bool hasRegExt = extensionIds.Any(id => _registry.HasChromeExtensionRegistryKey(id));
        bool hasNativeHost = _registry.HasNativeMessagingHostKey(nativeHostName);
        if (hasRegExt || hasNativeHost)
        {
            conflict.RegistryRegistered = true;
            methods.Add(hasRegExt ? "Browser Extension Registry" : "Native Messaging Host Registry");
        }

        ProbeConflictProfiles("Chrome", _chromeUserDataDir, chromeProfiles, extensionIds, includeBrowserPrefix, conflict, methods, isEdge: false);
        ProbeConflictProfiles("Edge", _edgeUserDataDir, edgeProfiles, extensionIds, includeBrowserPrefix, conflict, methods, isEdge: true);

        // If present in registry/native host without profile folder confirmation, mark Detected so user can verify/confirm
        if (!conflict.Detected && hasRegExt)
        {
            conflict.Detected = true;
        }

        conflict.DetectionMethod = methods.Count > 0 ? string.Join(", ", methods) : "Not Detected";
        return conflict;
    }

    private void ProbeConflictProfiles(
        string browserLabel,
        string userDataDir,
        List<string> profiles,
        string[] extensionIds,
        bool includeBrowserPrefix,
        ConflictExtensionInfo conflict,
        List<string> methods,
        bool isEdge)
    {
        foreach (string profile in profiles)
        {
            foreach (string extId in extensionIds)
            {
                var p = ProbeExtensionInProfile(userDataDir, profile, extId);
                if (!p.Found) continue;

                conflict.Detected = true;
                if (isEdge) conflict.DetectedInEdge = true;
                else conflict.DetectedInChrome = true;

                conflict.ExtensionId = extId;
                conflict.DetectedVersion ??= p.Version;

                string displayProfile = includeBrowserPrefix ? $"{browserLabel}: {profile}" : profile;

                if (p.Enabled)
                {
                    if (!conflict.EnabledInProfiles.Contains(displayProfile))
                        conflict.EnabledInProfiles.Add(displayProfile);
                    var browserList = isEdge ? conflict.EdgeEnabledProfiles : conflict.ChromeEnabledProfiles;
                    if (!browserList.Contains(profile))
                        browserList.Add(profile);
                }
                else
                {
                    if (!conflict.DisabledInProfiles.Contains(displayProfile))
                        conflict.DisabledInProfiles.Add(displayProfile);
                }

                string methodTag = $"{browserLabel} Profile ({profile})";
                if (!methods.Contains(methodTag))
                    methods.Add(methodTag);
            }
        }
    }

    private static (bool Found, bool Enabled, string? Version, string? Path) ProbeExtensionInProfile(string userDataDir, string profileName, string extensionId)
    {
        string profileDir = Path.Combine(userDataDir, profileName);
        foreach (string prefFile in new[] { "Secure Preferences", "Preferences" })
        {
            string fullPath = Path.Combine(profileDir, prefFile);
            if (!File.Exists(fullPath)) continue;

            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(fullPath));
                if (!doc.RootElement.TryGetProperty("extensions", out var extObj)) continue;
                if (!extObj.TryGetProperty("settings", out var settingsObj)) continue;
                if (!settingsObj.TryGetProperty(extensionId, out var entry)) continue;

                string? ver = null;
                if (entry.TryGetProperty("manifest", out var manifest) &&
                    manifest.TryGetProperty("version", out var vProp) &&
                    vProp.ValueKind == JsonValueKind.String)
                {
                    ver = vProp.GetString();
                }
                else if (entry.TryGetProperty("service_worker_registration_info", out var sw) &&
                         sw.TryGetProperty("version", out var swVer) &&
                         swVer.ValueKind == JsonValueKind.String)
                {
                    ver = swVer.GetString();
                }

                string? path = entry.TryGetProperty("path", out var pathProp) && pathProp.ValueKind == JsonValueKind.String
                    ? pathProp.GetString()
                    : null;

                bool hasDisableReasons = entry.TryGetProperty("disable_reasons", out var dr) &&
                                         dr.ValueKind == JsonValueKind.Array &&
                                         dr.GetArrayLength() > 0;

                bool stateDisabled = entry.TryGetProperty("state", out var st) &&
                                     st.ValueKind == JsonValueKind.Number &&
                                     st.TryGetInt32(out int stVal) &&
                                     stVal == 0;

                bool activeFalse = entry.TryGetProperty("active_bit", out var ab) &&
                                   ab.ValueKind == JsonValueKind.False;

                bool enabled = !hasDisableReasons && !stateDisabled && !activeFalse;
                return (true, enabled, ver, path);
            }
            catch
            {
                // Ignore transient read error if Chrome is flushing preferences
            }
        }

        // Also check extension directory directly if preferences didn't list it
        string extFolder = Path.Combine(profileDir, "Extensions", extensionId);
        if (Directory.Exists(extFolder))
        {
            return (true, false, null, extFolder);
        }

        return (false, false, null, null);
    }

    private string? FindChromeExecutable()
        => FindBrowserExecutable("chrome.exe",
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Google", "Chrome", "Application", "chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Google", "Chrome", "Application", "chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Google", "Chrome", "Application", "chrome.exe")
        ]);

    private string? FindEdgeExecutable()
        => FindBrowserExecutable("msedge.exe",
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft", "Edge", "Application", "msedge.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft", "Edge", "Application", "msedge.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Edge", "Application", "msedge.exe")
        ]);

    private string? FindBrowserExecutable(string exeName, string[] candidates)
    {
        var appPath = _probe.GetRegistryValue(RegistryHive.LocalMachine, $@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{exeName}", "")
                      ?? _probe.GetRegistryValue(RegistryHive.CurrentUser, $@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{exeName}", "");
        if (_probe.FileExists(appPath))
            return appPath;

        return candidates.FirstOrDefault(c => _probe.FileExists(c));
    }
}
