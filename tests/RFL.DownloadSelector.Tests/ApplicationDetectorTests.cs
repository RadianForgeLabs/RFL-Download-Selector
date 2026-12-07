// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using Microsoft.Win32;
using RFL.DownloadSelector.Core.Models;
using RFL.DownloadSelector.Core.Services;

namespace RFL.DownloadSelector.Tests;

public class FakeSystemProbe : ISystemProbe
{
    public HashSet<string> ExistingFiles { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> ValidPeFiles { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<(RegistryHive, string, string), string?> RegistryValues { get; } = new();
    public Dictionary<string, (string? FileVer, string? ProdVer, string? ProdName, string? OrigName)> Metadata { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, (bool Ok, string Output)> VersionOutputs { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> DriveRoots { get; } = [@"C:\", @"D:\", @"E:\"];
    public string? PathEnv { get; set; }

    public bool FileExists(string? path) => !string.IsNullOrWhiteSpace(path) && ExistingFiles.Contains(path);
    public bool DirectoryExists(string? path) => !string.IsNullOrWhiteSpace(path);

    public bool IsValidExecutable(string path, out string? validationError)
    {
        if (!ExistingFiles.Contains(path))
        {
            validationError = "Executable missing.";
            return false;
        }
        if (!ValidPeFiles.Contains(path))
        {
            validationError = "Invalid Windows PE signature.";
            return false;
        }
        validationError = null;
        return true;
    }

    public string? GetRegistryValue(RegistryHive hive, string subKey, string valueName)
        => RegistryValues.TryGetValue((hive, subKey, valueName), out var v) ? v : null;

    public (string? FileVersion, string? ProductVersion, string? ProductName, string? OriginalFilename) GetFileMetadata(string path)
        => Metadata.TryGetValue(path, out var m) ? m : default;

    public (bool Success, string Output) RunVersionCommand(string exePath, string argument, int timeoutMs = 4000)
        => VersionOutputs.TryGetValue($"{exePath}|{argument}", out var r) ? r : (false, string.Empty);

    public IReadOnlyList<string> GetFixedDriveRoots() => DriveRoots;
    public string? GetEnvironmentVariable(string name) => name.Equals("PATH", StringComparison.OrdinalIgnoreCase) ? PathEnv : null;
}

public class ApplicationDetectorTests : IDisposable
{
    private readonly string _tempDir;
    private readonly SettingsService _settings;

    public ApplicationDetectorTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "rfl_det_" + Guid.NewGuid().ToString("N")[..8]);
        _settings = new SettingsService(_tempDir);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true); } catch { }
    }

    [Fact]
    public void DetectAll_AllApplicationsPresent_MarksAllReady()
    {
        var probe = CreateAllDetectedProbe();
        var detector = new ApplicationDetector(probe, _settings);

        var result = detector.DetectAll();

        Assert.True(result[AppKeys.Fdm].Installed);
        Assert.Equal(ApplicationDetectionStatus.Ready, result[AppKeys.Fdm].DetectionStatus);
        Assert.Equal("6.35.2", result[AppKeys.Fdm].Version);

        Assert.True(result[AppKeys.Idm].Installed);
        Assert.Equal(ApplicationDetectionStatus.Ready, result[AppKeys.Idm].DetectionStatus);
        Assert.Equal("v6.43b10", result[AppKeys.Idm].Version);

        Assert.True(result[AppKeys.YtDlp].Installed);
        Assert.Equal(ApplicationDetectionStatus.Ready, result[AppKeys.YtDlp].DetectionStatus);
        Assert.Equal("2026.08.18", result[AppKeys.YtDlp].Version);

        Assert.True(result[AppKeys.Ffmpeg].Installed);
        Assert.Equal(ApplicationDetectionStatus.Ready, result[AppKeys.Ffmpeg].DetectionStatus);
        Assert.Equal("7.1.0", result[AppKeys.Ffmpeg].Version);
    }

    [Fact]
    public void DetectAll_SomeMissing_ReportsNotDetectedGracefully()
    {
        var probe = new FakeSystemProbe();
        string fdmExe = @"D:\Apps\Free Download Manager\fdm.exe";
        probe.RegistryValues[(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Free Download Manager", "InstallLocation")] = @"D:\Apps\Free Download Manager";
        probe.ExistingFiles.Add(fdmExe);
        probe.ValidPeFiles.Add(fdmExe);

        var detector = new ApplicationDetector(probe, _settings);
        var result = detector.DetectAll();

        Assert.True(result[AppKeys.Fdm].Installed);
        Assert.False(result[AppKeys.Idm].Installed);
        Assert.Equal(ApplicationDetectionStatus.NotDetected, result[AppKeys.Idm].DetectionStatus);
        Assert.False(result[AppKeys.YtDlp].Installed);
        Assert.False(result[AppKeys.Ffmpeg].Installed);
    }

    [Fact]
    public void DetectApplication_InvalidManualPath_ReportsInvalid()
    {
        var probe = new FakeSystemProbe();
        var prefs = new UserPreferences();
        prefs.ManualPaths[AppKeys.YtDlp] = @"Z:\NonExistent\yt-dlp.exe";

        var detector = new ApplicationDetector(probe, _settings);
        var info = detector.DetectApplication(AppKeys.YtDlp, prefs);

        Assert.False(info.Installed);
        Assert.False(info.PassesValidation);
        Assert.Equal(ApplicationDetectionStatus.Invalid, info.DetectionStatus);
        Assert.True(info.IsManualOverride);
    }

    [Fact]
    public void ValidateManualExecutable_RejectsFakeBinaryWithMatchingFilename()
    {
        var probe = new FakeSystemProbe();
        string spoofed = @"C:\Custom\yt-dlp.exe";
        probe.ExistingFiles.Add(spoofed);
        probe.ValidPeFiles.Add(spoofed);
        // Simulate --version failing or returning unrelated app text
        probe.VersionOutputs[$"{spoofed}|--version"] = (true, "Notepad++ v8.6");

        var detector = new ApplicationDetector(probe, _settings);
        var (isValid, _, msg) = detector.ValidateManualExecutable(AppKeys.YtDlp, spoofed);

        Assert.False(isValid);
        Assert.Contains("did not match", msg);
    }

    [Fact]
    public void DetectApplication_CustomManualSelection_AndRescan_Works()
    {
        var probe = new FakeSystemProbe();
        string customFfmpeg = @"E:\MediaTools\ffmpeg.exe";
        probe.ExistingFiles.Add(customFfmpeg);
        probe.ValidPeFiles.Add(customFfmpeg);
        probe.VersionOutputs[$"{customFfmpeg}|-version"] = (true, "ffmpeg version 7.0.2-full_build");

        var prefs = _settings.Load();
        prefs.ManualPaths[AppKeys.Ffmpeg] = customFfmpeg;
        _settings.Save(prefs);

        var detector = new ApplicationDetector(probe, _settings);
        var rescan1 = detector.DetectApplication(AppKeys.Ffmpeg);
        Assert.True(rescan1.Installed);
        Assert.True(rescan1.IsManualOverride);
        Assert.Equal("7.0.2-full_build", rescan1.Version);

        // Clear override -> reverts to auto scan (not found here)
        prefs.ManualPaths.Remove(AppKeys.Ffmpeg);
        _settings.Save(prefs);
        var rescan2 = detector.DetectApplication(AppKeys.Ffmpeg);
        Assert.False(rescan2.Installed);
        Assert.False(rescan2.IsManualOverride);
    }

    private static FakeSystemProbe CreateAllDetectedProbe()
    {
        var probe = new FakeSystemProbe();

        string fdmExe = @"E:\Program_Files\Free Download Manager\fdm.exe";
        string fdmBridge = @"E:\Program_Files\Free Download Manager\wenativehost.exe";
        probe.RegistryValues[(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Free Download Manager", "InstallLocation")] = Path.GetDirectoryName(fdmExe);
        probe.RegistryValues[(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Free Download Manager", "DisplayVersion")] = "6.35.2";
        probe.ExistingFiles.Add(fdmExe);
        probe.ValidPeFiles.Add(fdmExe);
        probe.ExistingFiles.Add(fdmBridge);

        string idmExe = @"D:\Tools\IDM\IDMan.exe";
        probe.RegistryValues[(RegistryHive.CurrentUser, @"Software\DownloadManager", "ExePath")] = idmExe;
        probe.RegistryValues[(RegistryHive.CurrentUser, @"Software\DownloadManager", "idmvers")] = "v6.43b10 Full";
        probe.ExistingFiles.Add(idmExe);
        probe.ValidPeFiles.Add(idmExe);

        string ytExe = @"C:\Ghost Toolbox\wget\Youtube-DLP\yt-dlp.exe";
        probe.ExistingFiles.Add(ytExe);
        probe.ValidPeFiles.Add(ytExe);
        probe.VersionOutputs[$"{ytExe}|--version"] = (true, "2026.08.18");

        string ffExe = @"C:\Ghost Toolbox\wget\Youtube-DLP\ffmpeg.exe";
        probe.ExistingFiles.Add(ffExe);
        probe.ValidPeFiles.Add(ffExe);
        probe.VersionOutputs[$"{ffExe}|-version"] = (true, "ffmpeg version 7.1.0 Copyright (c)");

        return probe;
    }
}
