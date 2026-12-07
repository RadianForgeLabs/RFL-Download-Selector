// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using RFL.DownloadSelector.Core.Models;
using RFL.DownloadSelector.Core.Services;

namespace RFL.DownloadSelector.Tests;

public class ChromeIntegrationTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly string _userDataDir;
    private readonly string _manifestDir;
    private readonly string _fakeHostExe;

    public ChromeIntegrationTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "rfl_chr_" + Guid.NewGuid().ToString("N")[..8]);
        _userDataDir = Path.Combine(_tempRoot, "ChromeUserData");
        _manifestDir = Path.Combine(_tempRoot, "HostManifest");
        Directory.CreateDirectory(Path.Combine(_userDataDir, "Default"));
        Directory.CreateDirectory(_manifestDir);

        _fakeHostExe = Path.Combine(_manifestDir, "RFL.DownloadSelector.Host.exe");
        // Write minimal valid DOS/PE stub for PE header validator
        byte[] fakePe = new byte[256];
        fakePe[0] = 0x4D; fakePe[1] = 0x5A; // MZ
        BitConverter.GetBytes(64).CopyTo(fakePe, 0x3C); // e_lfanew = 64
        fakePe[64] = 0x50; fakePe[65] = 0x45; fakePe[66] = 0x00; fakePe[67] = 0x00; // PE\0\0
        File.WriteAllBytes(_fakeHostExe, fakePe);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, true); } catch { }
    }

    private sealed class MockRegistryStore : IChromeRegistryStore
    {
        public Dictionary<string, string> NativeHosts { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> ExtensionRegKeys { get; } = new(StringComparer.OrdinalIgnoreCase);

        public string? GetNativeHostManifestPath(string hostName) => NativeHosts.TryGetValue(hostName, out var v) ? v : null;
        public void SetNativeHostManifestPath(string hostName, string manifestPath) => NativeHosts[hostName] = manifestPath;
        public bool DeleteNativeHostKey(string hostName) => NativeHosts.Remove(hostName);
        public bool HasChromeExtensionRegistryKey(string extensionId) => ExtensionRegKeys.Contains(extensionId);
        public bool HasNativeMessagingHostKey(string hostName) => NativeHosts.ContainsKey(hostName);
    }

    [Fact]
    public void RegisterNativeHost_UsesExactOrigin_NeverWildcard_AndSeparatesDevVsProd()
    {
        var reg = new MockRegistryStore();
        var svc = new ChromeIntegrationService(new FakeSystemProbe(), reg, _userDataDir);

        var prefs = new UserPreferences
        {
            ActiveExtensionChannel = ExtensionChannel.Development,
            DevelopmentExtensionId = "necpkebhplaolkapnohkkdmncjoegdde",
            ProductionExtensionId = "abcdefghijklmnopabcdefghijklmnop"
        };

        var (ok, _) = svc.RegisterOrRepairNativeHost(prefs, _fakeHostExe, _manifestDir);
        Assert.True(ok);

        var status = svc.InspectNativeHostRegistration(prefs, _fakeHostExe);
        Assert.True(status.IsHealthy);
        Assert.False(status.HasWildcardOrigin);
        Assert.Contains("chrome-extension://necpkebhplaolkapnohkkdmncjoegdde/", status.AllowedOrigins);
        Assert.DoesNotContain("chrome-extension://abcdefghijklmnopabcdefghijklmnop/", status.AllowedOrigins);

        // Switching to Production channel flags mismatch until repaired for Production
        prefs.ActiveExtensionChannel = ExtensionChannel.Production;
        var prodStatus = svc.InspectNativeHostRegistration(prefs, _fakeHostExe);
        Assert.False(prodStatus.IsHealthy);
        Assert.False(prodStatus.MatchesActiveChannelOrigin);
    }

    [Fact]
    public void RegisterNativeHost_InvalidExtensionId_Rejected()
    {
        var reg = new MockRegistryStore();
        var svc = new ChromeIntegrationService(new FakeSystemProbe(), reg, _userDataDir);

        var prefs = new UserPreferences
        {
            ActiveExtensionChannel = ExtensionChannel.Production,
            ProductionExtensionId = "not-a-valid-id*"
        };

        var (ok, msg) = svc.RegisterOrRepairNativeHost(prefs, _fakeHostExe, _manifestDir);
        Assert.False(ok);
        Assert.Contains("32-character", msg);
    }

    [Fact]
    public void UninstallNativeHost_RemovesOnlyRflEntries_LeavesThirdPartyIntact()
    {
        var reg = new MockRegistryStore();
        reg.NativeHosts["com.tonec.idm"] = @"C:\IDM\IDMMsgHost.json";
        var svc = new ChromeIntegrationService(new FakeSystemProbe(), reg, _userDataDir);
        var prefs = new UserPreferences { DevelopmentExtensionId = "necpkebhplaolkapnohkkdmncjoegdde" };

        svc.RegisterOrRepairNativeHost(prefs, _fakeHostExe, _manifestDir);
        Assert.True(reg.HasNativeMessagingHostKey(ProductMetadata.NativeHostName));

        var (ok, _) = svc.UninstallNativeHostRegistration(_manifestDir);
        Assert.True(ok);
        Assert.False(reg.HasNativeMessagingHostKey(ProductMetadata.NativeHostName));
        Assert.True(reg.HasNativeMessagingHostKey("com.tonec.idm"));
    }

    [Fact]
    public void ConflictDetection_IdentifiesFdm_Idm_AndBothSimultaneously()
    {
        File.WriteAllText(Path.Combine(_userDataDir, "Default", "Secure Preferences"), @"{
            ""extensions"": {
                ""settings"": {
                    ""ahmpjcflkgiildlgicmcieglgoilbfdp"": {
                        ""disable_reasons"": [],
                        ""manifest"": { ""version"": ""3.3.14"" }
                    },
                    ""ngpampappnmepgilojfohadhhmbhlaek"": {
                        ""disable_reasons"": [],
                        ""manifest"": { ""version"": ""6.43.18"" }
                    }
                }
            }
        }");

        var reg = new MockRegistryStore();
        reg.ExtensionRegKeys.Add(ChromeIntegrationService.IdmExtensionId);

        var svc = new ChromeIntegrationService(new FakeSystemProbe(), reg, _userDataDir);
        var conflicts = svc.DetectConflicts(new UserPreferences(), ["Default"]);

        var fdm = conflicts.First(c => c.Key == AppKeys.Fdm);
        var idm = conflicts.First(c => c.Key == AppKeys.Idm);

        Assert.True(fdm.Detected);
        Assert.True(fdm.IsActiveConflict);
        Assert.Contains("Default", fdm.EnabledInProfiles);

        Assert.True(idm.Detected);
        Assert.True(idm.IsActiveConflict);
        Assert.Contains("Default", idm.EnabledInProfiles);
    }

    [Fact]
    public void ConflictDetection_DisabledInProfile_NotActiveConflict()
    {
        File.WriteAllText(Path.Combine(_userDataDir, "Default", "Secure Preferences"), @"{
            ""extensions"": {
                ""settings"": {
                    ""ahmpjcflkgiildlgicmcieglgoilbfdp"": {
                        ""disable_reasons"": [1],
                        ""active_bit"": false,
                        ""manifest"": { ""version"": ""3.3.14"" }
                    }
                }
            }
        }");

        var svc = new ChromeIntegrationService(new FakeSystemProbe(), new MockRegistryStore(), _userDataDir);
        var conflicts = svc.DetectConflicts(new UserPreferences(), ["Default"]);

        var fdm = conflicts.First(c => c.Key == AppKeys.Fdm);
        Assert.True(fdm.Detected);
        Assert.False(fdm.IsActiveConflict);
        Assert.Contains("Default", fdm.DisabledInProfiles);
    }
}
