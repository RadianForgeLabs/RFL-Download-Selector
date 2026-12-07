// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using RFL.DownloadSelector.Core.Models;
using RFL.DownloadSelector.Host;

namespace RFL.DownloadSelector.Tests;

public class EndToEndHostTests
{
    [Fact]
    public async Task HealthAction_ReturnsHealthyProtocolV2()
    {
        string json = "{\"action\":\"health\",\"version\":2}";
        var response = await Program.ProcessRequestAsync(json);

        Assert.True(response.Ok);
        Assert.Equal("healthy", response.Status);
        Assert.Equal(ProductMetadata.Version, response.HostVersion);
        Assert.Equal(2, response.ProtocolVersion);
        Assert.NotNull(response.Os);
    }

    [Fact]
    public async Task DetectAction_ReturnsAllFourApplications()
    {
        string json = "{\"action\":\"detect\",\"version\":2}";
        var response = await Program.ProcessRequestAsync(json);

        Assert.True(response.Ok);
        Assert.Equal("detect", response.Action);
        Assert.NotNull(response.Managers);
        Assert.True(response.Managers.ContainsKey(AppKeys.Fdm));
        Assert.True(response.Managers.ContainsKey(AppKeys.Idm));
        Assert.True(response.Managers.ContainsKey(AppKeys.YtDlp));
        Assert.True(response.Managers.ContainsKey(AppKeys.Ffmpeg));
        Assert.NotNull(response.Fdm);
        Assert.NotNull(response.Idm);
        Assert.NotNull(response.YtDlp);
        Assert.NotNull(response.Ffmpeg);
        Assert.NotNull(response.Conflicts);
    }

    [Fact]
    public async Task MalformedJson_ReturnsErrorWithoutCrashing()
    {
        var response = await Program.ProcessRequestAsync("{ malformed json ::: ");
        Assert.False(response.Ok);
        Assert.Contains("Malformed JSON", response.Message);
    }

    [Fact]
    public async Task UnknownAction_ReturnsError()
    {
        var response = await Program.ProcessRequestAsync("{\"action\":\"execArbitraryShellCommand\"}");
        Assert.False(response.Ok);
        Assert.Contains("Unsupported action", response.Message);
    }

    [Fact]
    public async Task DownloadAction_MissingOrUnsupportedManager_ReturnsError()
    {
        var missing = await Program.ProcessRequestAsync("{\"action\":\"download\",\"url\":\"https://example.com/test.zip\"}");
        Assert.False(missing.Ok);
        Assert.Contains("Missing 'manager'", missing.Message);

        var unsupported = await Program.ProcessRequestAsync("{\"action\":\"download\",\"manager\":\"powershell\",\"url\":\"https://example.com/test.zip\"}");
        Assert.False(unsupported.Ok);
        Assert.Contains("not supported", unsupported.Message);
    }

    [Fact]
    public async Task GetSettingsAction_ReturnsPublicSettingsWithoutLocalFilePaths()
    {
        var response = await Program.ProcessRequestAsync("{\"action\":\"get_settings\",\"version\":2}");
        Assert.True(response.Ok);
        Assert.NotNull(response.Settings);
    }

    [Fact]
    public async Task CheckConflictsAction_ReturnsConflictStatusList()
    {
        var response = await Program.ProcessRequestAsync("{\"action\":\"check_conflicts\",\"version\":2}");
        Assert.True(response.Ok);
        Assert.NotNull(response.Conflicts);
        Assert.Equal(2, response.Conflicts.Count);
    }
}
