// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using RFL.DownloadSelector.Core.Integrations;
using RFL.DownloadSelector.Core.Models;

namespace RFL.DownloadSelector.Tests;

public class AdapterTests
{
    [Fact]
    public async Task IdmAdapter_InvalidUrlScheme_ReturnsFailure()
    {
        var adapter = new IdmAdapter();
        var request = new NativeMessageRequest { Action = "download", Manager = "idm", Url = "ftp://example.com/file.iso" };
        var managerInfo = new ManagerInfo { Installed = true, ExecutablePath = @"C:\Fake\IDMan.exe", Supported = true };

        var response = await adapter.ExecuteHandoffAsync(request, managerInfo);

        Assert.False(response.Ok);
        Assert.False(response.Launched);
    }

    [Fact]
    public async Task IdmAdapter_RejectsTorrentAndMagnet()
    {
        var adapter = new IdmAdapter();
        var managerInfo = new ManagerInfo { Installed = true, ExecutablePath = @"C:\Fake\IDMan.exe", Supported = true };

        var magnetResp = await adapter.ExecuteHandoffAsync(
            new NativeMessageRequest { Url = "magnet:?xt=urn:btih:1234567890ABCDEF1234567890ABCDEF12345678" },
            managerInfo);
        Assert.False(magnetResp.Ok);
        Assert.Contains("Free Download Manager", magnetResp.Message);

        var torrentResp = await adapter.ExecuteHandoffAsync(
            new NativeMessageRequest { Url = "https://example.com/ubuntu.torrent" },
            managerInfo);
        Assert.False(torrentResp.Ok);
    }

    [Fact]
    public async Task FdmAdapter_EmptyUrlOrNotInstalled_ReturnsFailure()
    {
        var adapter = new FdmAdapter();
        var respEmpty = await adapter.ExecuteHandoffAsync(
            new NativeMessageRequest { Url = "" },
            new ManagerInfo { Installed = true, ExecutablePath = @"C:\Fake\fdm.exe" });
        Assert.False(respEmpty.Ok);

        var respMissing = await adapter.ExecuteHandoffAsync(
            new NativeMessageRequest { Url = "https://example.com/a.zip" },
            new ManagerInfo { Installed = false });
        Assert.False(respMissing.Ok);
    }

    [Fact]
    public async Task YtDlpAdapter_EmptyUrl_ReturnsFailure()
    {
        var adapter = new YtDlpAdapter();
        var resp = await adapter.ExecuteHandoffAsync(
            new NativeMessageRequest { Url = "" },
            new ManagerInfo { Installed = true, ExecutablePath = @"C:\Fake\yt-dlp.exe" });
        Assert.False(resp.Ok);
    }

    [Fact]
    public async Task ChromeAdapter_RejectsMagnetAndTorrent_AcceptsNormalHttp()
    {
        var adapter = new ChromeDownloadAdapter();
        var magnet = await adapter.ExecuteHandoffAsync(
            new NativeMessageRequest { Url = "magnet:?xt=urn:btih:1234567890ABCDEF1234567890ABCDEF12345678" },
            new ManagerInfo());
        Assert.False(magnet.Ok);

        var normal = await adapter.ExecuteHandoffAsync(
            new NativeMessageRequest { Url = "https://example.com/file.zip" },
            new ManagerInfo());
        Assert.True(normal.Ok);
        Assert.True(normal.Launched);
    }

    [Fact]
    public void YtDlpAdapter_BuildStartInfo_IncludesNoUpdate_JsRuntime_AndValidatedCookies()
    {
        string tempCookies = Path.Combine(Path.GetTempPath(), $"rfl-cookies-{Guid.NewGuid():N}.txt");
        File.WriteAllText(tempCookies, "# Netscape HTTP Cookie File\n");
        try
        {
            var psi = YtDlpAdapter.BuildYtDlpStartInfo(
                @"C:\Fake\yt-dlp.exe",
                "https://www.youtube.com/watch?v=jNQXAC9IVRw",
                Path.GetTempPath(),
                "audio",
                null,
                createNoWindow: true,
                redirectOutput: true,
                cookiesFilePath: tempCookies);

            Assert.Contains("--no-exec", psi.ArgumentList);
            Assert.Contains("--no-update", psi.ArgumentList);
            Assert.Contains("--cookies", psi.ArgumentList);
            Assert.Contains(tempCookies, psi.ArgumentList);

            // Validate cookie file rejects relative/non-txt/missing paths
            Assert.Null(YtDlpAdapter.ValidateCookiesFilePath("relative.txt"));
            Assert.Null(YtDlpAdapter.ValidateCookiesFilePath(@"C:\nonexistent-cookies-file.exe"));
            Assert.Equal(tempCookies, YtDlpAdapter.ValidateCookiesFilePath(tempCookies));

            // If deno/bun/node is installed on this host, --js-runtimes must be configured automatically
            string? runtimeSpec = YtDlpAdapter.ResolveJsRuntimeArgument();
            if (!string.IsNullOrEmpty(runtimeSpec))
            {
                Assert.Contains("--js-runtimes", psi.ArgumentList);
                Assert.Contains(runtimeSpec, psi.ArgumentList);
            }
        }
        finally
        {
            if (File.Exists(tempCookies))
                File.Delete(tempCookies);
        }
    }
}
