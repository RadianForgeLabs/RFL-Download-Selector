// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using RFL.DownloadSelector.Core.Integrations;
using RFL.DownloadSelector.Core.Models;
using RFL.DownloadSelector.Core.Services;

namespace RFL.DownloadSelector.Tests;

public class SecurityTests : IDisposable
{
    private readonly string _tempDir;

    public SecurityTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "rfl_sec_" + Guid.NewGuid().ToString("N")[..8]);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true); } catch { }
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///C:/Windows/System32/cmd.exe")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    [InlineData("https://example.com/file.zip\r\n&calc.exe")]
    [InlineData("")]
    public void UrlValidation_RejectsDangerousSchemesAndControlChars(string url)
    {
        bool ok = SecurityValidator.TryValidateUrl(url, allowMagnet: true, out _, out _);
        Assert.False(ok);
    }

    [Fact]
    public void FilenameSanitizer_StripsTraversalAndReservedDeviceNames()
    {
        Assert.Equal("evil.exe", SecurityValidator.SanitizeFilename(@"..\..\Windows\System32\evil.exe"));
        Assert.Equal("archive.zip", SecurityValidator.SanitizeFilename("../dir/../archive.zip"));
        Assert.Equal("_CON.txt", SecurityValidator.SanitizeFilename("CON.txt"));
        Assert.Equal("_NUL", SecurityValidator.SanitizeFilename("NUL"));
        Assert.Equal(string.Empty, SecurityValidator.SanitizeFilename("downloaded_file"));
        Assert.Equal(string.Empty, SecurityValidator.SanitizeFilename("download"));
    }

    [Fact]
    public void YtDlpProcessStart_NeverUsesShell_IsolatesUrlInArgumentList()
    {
        string maliciousUrl = "https://www.youtube.com/watch?v=jNQXAC9IVRw&x=\"&&calc.exe";
        var psi = YtDlpAdapter.BuildYtDlpStartInfo(
            @"C:\Ghost Toolbox\wget\Youtube-DLP\yt-dlp.exe",
            maliciousUrl,
            @"C:\Users\Test\Downloads",
            "1080",
            @"C:\Ghost Toolbox\wget\Youtube-DLP",
            createNoWindow: true);

        Assert.False(psi.UseShellExecute);
        Assert.DoesNotContain("cmd.exe", psi.FileName, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("--no-exec", psi.ArgumentList);
        Assert.Equal("--", psi.ArgumentList[^2]);
        Assert.Equal(maliciousUrl, psi.ArgumentList[^1]);
    }

    [Fact]
    public void ActivityLog_RedactsSensitiveTokensAndCredentials()
    {
        var logService = new ActivityLogService(_tempDir);
        string sensitiveUrl = "https://alice:SuperSecretPass@cdn.example.com/private/build.zip?token=XYZSECRET999&expires=12345";

        logService.RecordRoutingEvent(
            DownloadRequestType.Normal,
            sensitiveUrl,
            "build.zip",
            AppKeys.Idm,
            true,
            "HandedOff",
            "COM");

        var entries = logService.GetRecentEntries(5);
        Assert.Single(entries);
        Assert.DoesNotContain("SuperSecretPass", entries[0].RedactedUrl);
        Assert.DoesNotContain("XYZSECRET999", entries[0].RedactedUrl);
        Assert.Contains("[REDACTED]", entries[0].RedactedUrl);

        string[] logFiles = Directory.GetFiles(logService.LogsDirectory, "*.log");
        Assert.NotEmpty(logFiles);
        string logText = File.ReadAllText(logFiles[0]);
        Assert.DoesNotContain("SuperSecretPass", logText);
        Assert.DoesNotContain("XYZSECRET999", logText);
    }

    [Fact]
    public void PeValidation_RejectsTextFileRenamedToExe()
    {
        Directory.CreateDirectory(_tempDir);
        string fakeExe = Path.Combine(_tempDir, "fdm.exe");
        File.WriteAllText(fakeExe, "@echo off\r\ncalc.exe\r\n" + new string('#', 128));

        bool valid = SecurityValidator.IsValidWindowsExecutableFile(fakeExe, out var err);
        Assert.False(valid);
        Assert.Contains("MZ header", err);
    }
}
