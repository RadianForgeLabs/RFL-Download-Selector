// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using RFL.DownloadSelector.Core.Integrations;
using RFL.DownloadSelector.Core.Models;
using RFL.DownloadSelector.Core.Services;

namespace RFL.DownloadSelector.Tests;

public class DownloadRouterTests : IDisposable
{
    private readonly string _tempDir;
    private readonly SettingsService _settings;
    private readonly ActivityLogService _activity;

    public DownloadRouterTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "rfl_rtr_" + Guid.NewGuid().ToString("N")[..8]);
        _settings = new SettingsService(_tempDir);
        _activity = new ActivityLogService(_tempDir);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true); } catch { }
    }

    private sealed class MockDetector : IApplicationDetector
    {
        public Dictionary<string, ManagerInfo> Apps { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, ManagerInfo> DetectAll(UserPreferences? preferences = null) => Apps;
        public ManagerInfo DetectApplication(string appKey, UserPreferences? preferences = null)
            => Apps.TryGetValue(appKey, out var info) ? info : new ManagerInfo { AppKey = appKey };
        public (bool IsValid, string? Version, string Message) ValidateManualExecutable(string appKey, string executablePath)
            => (true, "1.0", "OK");
    }

    private sealed class StubAdapter : IDownloadManagerAdapter
    {
        public string ManagerKey { get; }
        public Func<NativeMessageRequest, NativeMessageResponse>? Behavior { get; set; }
        public int CallCount { get; private set; }

        public StubAdapter(string key, bool succeed = true)
        {
            ManagerKey = key;
            Behavior = _ => new NativeMessageResponse
            {
                Ok = succeed,
                Launched = succeed,
                Manager = key,
                Mechanism = $"Mock-{key}",
                Message = succeed ? $"Dispatched to {key}" : $"{key} launch failed"
            };
        }

        public Task<NativeMessageResponse> ExecuteHandoffAsync(NativeMessageRequest request, ManagerInfo managerInfo, CancellationToken cancellationToken = default)
        {
            CallCount++;
            return Task.FromResult(Behavior!(request));
        }
    }

    private static ManagerInfo ReadyApp(string key) => new()
    {
        AppKey = key,
        DisplayName = key.ToUpperInvariant(),
        Installed = true,
        PassesValidation = true,
        Supported = true,
        ExecutablePath = $@"C:\Mock\{key}.exe",
        DetectionStatus = ApplicationDetectionStatus.Ready
    };

    [Fact]
    public async Task NormalDownload_RoutesToConfiguredDefault_FdmOrIdmOrChrome()
    {
        var detector = new MockDetector();
        detector.Apps[AppKeys.Fdm] = ReadyApp(AppKeys.Fdm);
        detector.Apps[AppKeys.Idm] = ReadyApp(AppKeys.Idm);

        var fdmStub = new StubAdapter(AppKeys.Fdm);
        var idmStub = new StubAdapter(AppKeys.Idm);

        var prefs = _settings.Load();
        prefs.AskEveryTime = false;
        prefs.PreferredDownloader = PreferredDownloader.Idm;
        _settings.Save(prefs);

        var router = new DownloadRouter(detector, _settings, _activity, [fdmStub, idmStub, new ChromeDownloadAdapter()]);
        var decision = await router.RouteAsync(new DownloadRouteRequest { Url = "https://example.com/archive.zip", AllowPrompt = false });

        Assert.True(decision.Ok);
        Assert.True(decision.Launched);
        Assert.Equal(AppKeys.Idm, decision.SelectedManager);
        Assert.Equal(1, idmStub.CallCount);
        Assert.Equal(0, fdmStub.CallCount);
    }

    [Theory]
    [InlineData("magnet:?xt=urn:btih:1234567890ABCDEF1234567890ABCDEF12345678&dn=ubuntu")]
    [InlineData("https://releases.ubuntu.com/ubuntu-24.04.iso.torrent")]
    public async Task TorrentAndMagnet_AlwaysRouteExclusivelyToFdm(string url)
    {
        var detector = new MockDetector();
        detector.Apps[AppKeys.Fdm] = ReadyApp(AppKeys.Fdm);
        detector.Apps[AppKeys.Idm] = ReadyApp(AppKeys.Idm);

        var fdmStub = new StubAdapter(AppKeys.Fdm);
        var idmStub = new StubAdapter(AppKeys.Idm);

        // Even if user prefers IDM, torrents & magnets MUST go to FDM
        var prefs = _settings.Load();
        prefs.PreferredDownloader = PreferredDownloader.Idm;
        prefs.AskEveryTime = false;
        _settings.Save(prefs);

        var router = new DownloadRouter(detector, _settings, _activity, [fdmStub, idmStub, new ChromeDownloadAdapter()]);
        var decision = await router.RouteAsync(new DownloadRouteRequest { Url = url });

        Assert.True(decision.Ok);
        Assert.True(decision.Launched);
        Assert.Equal(AppKeys.Fdm, decision.SelectedManager);
        Assert.False(decision.AllowChromeFallback);
        Assert.Equal(1, fdmStub.CallCount);
        Assert.Equal(0, idmStub.CallCount);
    }

    [Fact]
    public async Task TorrentRequestedWithIdmOrChrome_BlockedByMandatoryPolicy()
    {
        var detector = new MockDetector();
        detector.Apps[AppKeys.Fdm] = ReadyApp(AppKeys.Fdm);
        detector.Apps[AppKeys.Idm] = ReadyApp(AppKeys.Idm);

        var router = new DownloadRouter(detector, _settings, _activity, [new StubAdapter(AppKeys.Fdm), new StubAdapter(AppKeys.Idm), new ChromeDownloadAdapter()]);

        var decision = await router.RouteAsync(new DownloadRouteRequest
        {
            Url = "magnet:?xt=urn:btih:AABBCCDD11223344AABBCCDD11223344AABBCCDD",
            RequestedManager = AppKeys.Idm
        });

        Assert.False(decision.Ok);
        Assert.False(decision.Launched);
        Assert.Equal(RouteActionType.RequireFdmForTorrent, decision.RouteAction);
        Assert.False(decision.AllowChromeFallback);
    }

    [Fact]
    public async Task TorrentWhenFdmMissing_RequiresFdmAndNeverFallsBackToChrome()
    {
        var detector = new MockDetector();
        detector.Apps[AppKeys.Idm] = ReadyApp(AppKeys.Idm);
        // FDM intentionally missing!

        var router = new DownloadRouter(detector, _settings, _activity, [new StubAdapter(AppKeys.Fdm), new StubAdapter(AppKeys.Idm), new ChromeDownloadAdapter()]);
        var decision = await router.RouteAsync(new DownloadRouteRequest
        {
            Url = "https://example.org/linux.torrent"
        });

        Assert.False(decision.Ok);
        Assert.False(decision.Launched);
        Assert.Equal(RouteActionType.RequireFdmForTorrent, decision.RouteAction);
        Assert.False(decision.AllowChromeFallback);
        Assert.Equal(ProductMetadata.FdmOfficialDownloadUrl, decision.OfficialDownloadUrl);
    }

    [Fact]
    public async Task VideoUrl_RoutesToYtDlp_AndWarnsIfFfmpegMissing()
    {
        var detector = new MockDetector();
        detector.Apps[AppKeys.YtDlp] = ReadyApp(AppKeys.YtDlp);
        // FFmpeg intentionally omitted

        var ytStub = new StubAdapter(AppKeys.YtDlp);
        var router = new DownloadRouter(detector, _settings, _activity, [ytStub]);
        var decision = await router.RouteAsync(new DownloadRouteRequest
        {
            Url = "https://www.youtube.com/watch?v=jNQXAC9IVRw"
        });

        Assert.True(decision.Ok);
        Assert.Equal(AppKeys.YtDlp, decision.SelectedManager);
        Assert.False(decision.FfmpegAvailable);
        Assert.Contains("FFmpeg", decision.Warning);
    }

    [Fact]
    public async Task VideoUrl_WhenYtDlpMissing_ReturnsSetupGuidance()
    {
        var detector = new MockDetector();
        var router = new DownloadRouter(detector, _settings, _activity, [new StubAdapter(AppKeys.YtDlp)]);

        var decision = await router.RouteAsync(new DownloadRouteRequest
        {
            Url = "https://youtu.be/jNQXAC9IVRw"
        });

        Assert.False(decision.Ok);
        Assert.Equal(RouteActionType.YtDlpSetupRequired, decision.RouteAction);
        Assert.Equal(ProductMetadata.YtDlpOfficialUrl, decision.OfficialDownloadUrl);
    }

    [Fact]
    public async Task FailedExternalLaunch_NeverClaimsSuccess()
    {
        var detector = new MockDetector();
        detector.Apps[AppKeys.Idm] = ReadyApp(AppKeys.Idm);

        var failingIdm = new StubAdapter(AppKeys.Idm, succeed: false);
        var router = new DownloadRouter(detector, _settings, _activity, [failingIdm]);

        var decision = await router.RouteAsync(new DownloadRouteRequest
        {
            Url = "https://example.com/setup.exe",
            RequestedManager = AppKeys.Idm
        });

        Assert.False(decision.Ok);
        Assert.False(decision.Launched);
        Assert.Contains("failed", decision.Message, StringComparison.OrdinalIgnoreCase);

        var log = _activity.GetRecentEntries(5);
        Assert.Single(log);
        Assert.False(log[0].Success);
    }

    [Fact]
    public async Task DuplicateRequestWithinDebounceWindow_IsDeduplicated()
    {
        var detector = new MockDetector();
        detector.Apps[AppKeys.Fdm] = ReadyApp(AppKeys.Fdm);

        var fdmStub = new StubAdapter(AppKeys.Fdm);
        var router = new DownloadRouter(detector, _settings, _activity, [fdmStub], TimeSpan.FromSeconds(5));

        var first = await router.RouteAsync(new DownloadRouteRequest { Url = "https://example.com/file.zip", RequestedManager = AppKeys.Fdm });
        var second = await router.RouteAsync(new DownloadRouteRequest { Url = "https://example.com/file.zip", RequestedManager = AppKeys.Fdm });

        Assert.True(first.Ok);
        Assert.False(second.Ok);
        Assert.True(second.Deduplicated);
        Assert.Equal(1, fdmStub.CallCount);
    }
}
