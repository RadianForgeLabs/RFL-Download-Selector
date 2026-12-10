// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using RFL.DownloadSelector.Core.Integrations;
using RFL.DownloadSelector.Core.Models;

namespace RFL.DownloadSelector.Core.Services;

public interface IDownloadRouter
{
    Task<DownloadRouteDecision> RouteAsync(DownloadRouteRequest request, CancellationToken cancellationToken = default);
}

public class DownloadRouter : IDownloadRouter
{
    private readonly IApplicationDetector _detector;
    private readonly ISettingsService _settingsService;
    private readonly IActivityLogService _activityLog;
    private readonly IReadOnlyDictionary<string, IDownloadManagerAdapter> _adapters;
    private readonly object _dedupLock = new();
    private readonly Dictionary<string, DateTimeOffset> _recentRequests = new(StringComparer.Ordinal);
    private readonly TimeSpan _dedupWindow;

    public DownloadRouter(
        IApplicationDetector detector,
        ISettingsService settingsService,
        IActivityLogService activityLog,
        IEnumerable<IDownloadManagerAdapter>? adapters = null,
        TimeSpan? dedupWindow = null)
    {
        _detector = detector;
        _settingsService = settingsService;
        _activityLog = activityLog;
        _dedupWindow = dedupWindow ?? TimeSpan.FromMilliseconds(2500);

        var adapterList = adapters ??
        [
            new FdmAdapter(),
            new IdmAdapter(),
            new YtDlpAdapter(),
            new ChromeDownloadAdapter()
        ];

        _adapters = adapterList.ToDictionary(a => a.ManagerKey, StringComparer.OrdinalIgnoreCase);
    }

    public async Task<DownloadRouteDecision> RouteAsync(DownloadRouteRequest request, CancellationToken cancellationToken = default)
    {
        string? urlError = null;
        if (request == null || !SecurityValidator.TryValidateUrl(request.Url, allowMagnet: true, out _, out urlError))
        {
            string err = urlError ?? "Invalid download request URL.";
            _activityLog.RecordRoutingEvent(
                DownloadRequestType.Unsupported,
                request?.Url ?? string.Empty,
                request?.Filename,
                "none",
                false,
                "Rejected",
                errorDetails: err);

            return new DownloadRouteDecision
            {
                Ok = false,
                Launched = false,
                RequestType = DownloadRequestType.Unsupported,
                RouteAction = RouteActionType.Rejected,
                Message = err
            };
        }

        string trimmedUrl = request.Url.Trim();
        var requestType = UrlClassifier.Classify(trimmedUrl, request.Filename, request.MimeType);
        if (requestType == DownloadRequestType.Unsupported)
        {
            string msg = "Unsupported URI scheme or request type.";
            _activityLog.RecordRoutingEvent(requestType, trimmedUrl, request.Filename, "none", false, "Rejected", errorDetails: msg);
            return new DownloadRouteDecision
            {
                Ok = false,
                Launched = false,
                RequestType = requestType,
                RouteAction = RouteActionType.Rejected,
                Message = msg
            };
        }

        // Duplicate request protection (skip check when caller specifies explicit manager override in chooser after prompt)
        string requestedManager = (request.RequestedManager ?? string.Empty).Trim().ToLowerInvariant();
        string dedupKey = $"{requestedManager}|{trimmedUrl}";
        if (IsDuplicateWithinWindow(dedupKey))
        {
            return new DownloadRouteDecision
            {
                Ok = false,
                Launched = false,
                Deduplicated = true,
                RequestType = requestType,
                RouteAction = RouteActionType.Rejected,
                SelectedManager = requestedManager,
                Message = "Duplicate download request ignored within active debounce window."
            };
        }

        var prefs = _settingsService.Load();
        var apps = _detector.DetectAll(prefs);
        apps.TryGetValue(AppKeys.Ffmpeg, out var ffmpegInfo);
        bool ffmpegAvailable = ffmpegInfo?.Installed == true && ffmpegInfo.PassesValidation;

        // Rule 1 (MANDATORY): Torrents & Magnet links MUST route exclusively to FDM.
        if (requestType is DownloadRequestType.Magnet or DownloadRequestType.Torrent)
        {
            if (requestedManager == AppKeys.Idm || requestedManager == AppKeys.Chrome || requestedManager == AppKeys.YtDlp)
            {
                string blockedMsg = $"Torrent files and magnet links cannot be routed to {requestedManager.ToUpperInvariant()}. Free Download Manager (FDM) is required.";
                _activityLog.RecordRoutingEvent(requestType, trimmedUrl, request.Filename, requestedManager, false, "Blocked", errorDetails: blockedMsg);
                return new DownloadRouteDecision
                {
                    Ok = false,
                    Launched = false,
                    RequestType = requestType,
                    RouteAction = RouteActionType.RequireFdmForTorrent,
                    SelectedManager = AppKeys.Fdm,
                    AllowChromeFallback = false,
                    OfficialDownloadUrl = ProductMetadata.FdmOfficialDownloadUrl,
                    RecoveryAction = "Install or locate Free Download Manager (fdm.exe).",
                    Message = blockedMsg
                };
            }

            return await RouteToFdmExclusiveAsync(request, requestType, apps, ffmpegAvailable, cancellationToken);
        }

        // Rule 2: Explicit manager chosen by user in Chooser UI or test bar (for Normal / VideoMedia)
        if (!string.IsNullOrEmpty(requestedManager))
        {
            return await ExecuteSpecificManagerAsync(request, requestType, requestedManager, apps, prefs, ffmpegAvailable, cancellationToken);
        }

        // Rule 3: Automatic policy classification for Video / Media URLs
        if (requestType == DownloadRequestType.VideoMedia)
        {
            if (prefs.VideoRoutingMode == VideoRoutingMode.AskEveryTime && request.AllowPrompt)
            {
                return new DownloadRouteDecision
                {
                    Ok = true,
                    Launched = false,
                    RequestType = requestType,
                    RouteAction = RouteActionType.PromptUser,
                    SelectedManager = AppKeys.YtDlp,
                    FfmpegAvailable = ffmpegAvailable,
                    AllowChromeFallback = prefs.AllowChromeFallbackForNormal,
                    Warning = ffmpegAvailable ? null : "FFmpeg was not detected; stream merging or MP3 extraction may be unavailable.",
                    Message = "Prompt user to choose media downloader."
                };
            }

            if (prefs.VideoRoutingMode == VideoRoutingMode.BrowserDefault)
            {
                return new DownloadRouteDecision
                {
                    Ok = true,
                    Launched = false,
                    RequestType = requestType,
                    RouteAction = RouteActionType.ChromeFallback,
                    SelectedManager = AppKeys.Chrome,
                    AllowChromeFallback = true,
                    Message = "Configured to allow browser default handling for video pages."
                };
            }

            return await ExecuteSpecificManagerAsync(request, requestType, AppKeys.YtDlp, apps, prefs, ffmpegAvailable, cancellationToken);
        }

        // Rule 4: Normal file downloads
        if (prefs.AskEveryTime && request.AllowPrompt)
        {
            return new DownloadRouteDecision
            {
                Ok = true,
                Launched = false,
                RequestType = requestType,
                RouteAction = RouteActionType.PromptUser,
                SelectedManager = prefs.PreferredDownloader.ToString().ToLowerInvariant(),
                FfmpegAvailable = ffmpegAvailable,
                AllowChromeFallback = prefs.AllowChromeFallbackForNormal,
                Message = "Prompt user in RFL Download Selector chooser."
            };
        }

        string targetManager = prefs.PreferredDownloader switch
        {
            PreferredDownloader.Fdm => AppKeys.Fdm,
            PreferredDownloader.Idm => AppKeys.Idm,
            PreferredDownloader.Chrome => AppKeys.Chrome,
            _ => AppKeys.Chrome
        };

        if (prefs.PreferredDownloader == PreferredDownloader.AskEveryTime && request.AllowPrompt)
        {
            return new DownloadRouteDecision
            {
                Ok = true,
                Launched = false,
                RequestType = requestType,
                RouteAction = RouteActionType.PromptUser,
                AllowChromeFallback = prefs.AllowChromeFallbackForNormal,
                Message = "Prompt user in RFL Download Selector chooser."
            };
        }

        return await ExecuteSpecificManagerAsync(request, requestType, targetManager, apps, prefs, ffmpegAvailable, cancellationToken);
    }

    private async Task<DownloadRouteDecision> RouteToFdmExclusiveAsync(
        DownloadRouteRequest request,
        DownloadRequestType requestType,
        Dictionary<string, ManagerInfo> apps,
        bool ffmpegAvailable,
        CancellationToken cancellationToken)
    {
        apps.TryGetValue(AppKeys.Fdm, out var fdmInfo);
        if (fdmInfo == null || !fdmInfo.Installed || !fdmInfo.PassesValidation)
        {
            string missingMsg = "Free Download Manager (FDM) is required to download torrent files and magnet links. IDM and Chrome fallback are disabled for torrents.";
            _activityLog.RecordRoutingEvent(requestType, request.Url, request.Filename, AppKeys.Fdm, false, "MissingFDM", errorDetails: missingMsg);
            return new DownloadRouteDecision
            {
                Ok = false,
                Launched = false,
                RequestType = requestType,
                RouteAction = RouteActionType.RequireFdmForTorrent,
                SelectedManager = AppKeys.Fdm,
                AllowChromeFallback = false,
                FfmpegAvailable = ffmpegAvailable,
                OfficialDownloadUrl = ProductMetadata.FdmOfficialDownloadUrl,
                RecoveryAction = "Install Free Download Manager or configure its path in Applications, then retry.",
                Message = missingMsg
            };
        }

        if (!_adapters.TryGetValue(AppKeys.Fdm, out var fdmAdapter))
        {
            const string err = "FDM integration adapter is not registered.";
            _activityLog.RecordRoutingEvent(requestType, request.Url, request.Filename, AppKeys.Fdm, false, "Failed", errorDetails: err);
            return new DownloadRouteDecision
            {
                Ok = false,
                Launched = false,
                RequestType = requestType,
                RouteAction = RouteActionType.RequireFdmForTorrent,
                SelectedManager = AppKeys.Fdm,
                AllowChromeFallback = false,
                Message = err
            };
        }

        var nativeReq = BuildNativeRequest(request, AppKeys.Fdm);
        var result = await fdmAdapter.ExecuteHandoffAsync(nativeReq, fdmInfo, cancellationToken);

        _activityLog.RecordRoutingEvent(
            requestType,
            request.Url,
            request.Filename,
            AppKeys.Fdm,
            result.Ok && result.Launched,
            result.Ok && result.Launched ? "HandedOff" : "Failed",
            result.Mechanism,
            result.Ok ? null : result.Message);

        return new DownloadRouteDecision
        {
            Ok = result.Ok && result.Launched,
            Launched = result.Launched,
            RequestType = requestType,
            RouteAction = result.Launched ? RouteActionType.Handoff : RouteActionType.RequireFdmForTorrent,
            SelectedManager = AppKeys.Fdm,
            Mechanism = result.Mechanism,
            AllowChromeFallback = false,
            FfmpegAvailable = ffmpegAvailable,
            OfficialDownloadUrl = ProductMetadata.FdmOfficialDownloadUrl,
            RecoveryAction = result.Launched ? null : "Open Free Download Manager manually or check its installation, then retry.",
            Message = result.Message ?? (result.Launched ? "Torrent handed off to FDM." : "FDM could not accept the torrent request.")
        };
    }

    private async Task<DownloadRouteDecision> ExecuteSpecificManagerAsync(
        DownloadRouteRequest request,
        DownloadRequestType requestType,
        string managerKey,
        Dictionary<string, ManagerInfo> apps,
        UserPreferences prefs,
        bool ffmpegAvailable,
        CancellationToken cancellationToken)
    {
        if (managerKey == AppKeys.Chrome)
        {
            _adapters.TryGetValue(AppKeys.Chrome, out var chromeAdapter);
            var chromeResult = chromeAdapter != null
                ? await chromeAdapter.ExecuteHandoffAsync(BuildNativeRequest(request, AppKeys.Chrome), new ManagerInfo { AppKey = AppKeys.Chrome, Installed = true }, cancellationToken)
                : new NativeMessageResponse { Ok = true, Launched = true, Manager = AppKeys.Chrome, Mechanism = "Browser Built-in" };

            _activityLog.RecordRoutingEvent(requestType, request.Url, request.Filename, AppKeys.Chrome, chromeResult.Ok, "ChromeDownload", chromeResult.Mechanism);
            return new DownloadRouteDecision
            {
                Ok = chromeResult.Ok,
                Launched = chromeResult.Launched,
                RequestType = requestType,
                RouteAction = RouteActionType.ChromeFallback,
                SelectedManager = AppKeys.Chrome,
                Mechanism = chromeResult.Mechanism,
                AllowChromeFallback = true,
                FfmpegAvailable = ffmpegAvailable,
                Message = chromeResult.Message ?? "Proceeding with built-in browser download."
            };
        }

        apps.TryGetValue(managerKey, out var managerInfo);
        if (managerInfo == null || !managerInfo.Installed || !managerInfo.PassesValidation)
        {
            string unavailableMsg = $"{managerKey.ToUpperInvariant()} is not installed or configured properly.";
            _activityLog.RecordRoutingEvent(requestType, request.Url, request.Filename, managerKey, false, "Unavailable", errorDetails: unavailableMsg);

            if (managerKey == AppKeys.YtDlp)
            {
                return new DownloadRouteDecision
                {
                    Ok = false,
                    Launched = false,
                    RequestType = requestType,
                    RouteAction = RouteActionType.YtDlpSetupRequired,
                    SelectedManager = AppKeys.YtDlp,
                    FfmpegAvailable = ffmpegAvailable,
                    OfficialDownloadUrl = ProductMetadata.YtDlpOfficialUrl,
                    AllowChromeFallback = prefs.AllowChromeFallbackForNormal,
                    RecoveryAction = "Install yt-dlp or browse to yt-dlp.exe in RFL Applications.",
                    Message = unavailableMsg
                };
            }

            return new DownloadRouteDecision
            {
                Ok = false,
                Launched = false,
                RequestType = requestType,
                RouteAction = RouteActionType.PromptUser,
                SelectedManager = managerKey,
                FfmpegAvailable = ffmpegAvailable,
                AllowChromeFallback = prefs.AllowChromeFallbackForNormal,
                OfficialDownloadUrl = managerInfo?.OfficialUrl,
                RecoveryAction = prefs.AllowChromeFallbackForNormal
                    ? "Install the application, choose another manager, or fall back to built-in browser."
                    : "Install or configure the application in RFL Download Selector.",
                Message = unavailableMsg
            };
        }

        if (!_adapters.TryGetValue(managerKey, out var adapter))
        {
            string unsupportedMsg = $"Download manager '{managerKey}' is not supported.";
            _activityLog.RecordRoutingEvent(requestType, request.Url, request.Filename, managerKey, false, "Rejected", errorDetails: unsupportedMsg);
            return new DownloadRouteDecision
            {
                Ok = false,
                Launched = false,
                RequestType = requestType,
                RouteAction = RouteActionType.Rejected,
                SelectedManager = managerKey,
                Message = unsupportedMsg
            };
        }

        if (adapter is YtDlpAdapter ytAdapter && apps.TryGetValue(AppKeys.Ffmpeg, out var ffmpegInfo))
        {
            ytAdapter.FfmpegInfo = ffmpegInfo;
        }

        var nativeRequest = BuildNativeRequest(request, managerKey);
        if (string.IsNullOrWhiteSpace(nativeRequest.OutputDir))
        {
            nativeRequest.OutputDir = prefs.DefaultDownloadDirectory;
        }
        if (string.IsNullOrWhiteSpace(nativeRequest.Format))
        {
            nativeRequest.Format = prefs.DefaultYtDlpFormat;
        }
        if (managerKey == AppKeys.YtDlp && !nativeRequest.Interactive.HasValue)
        {
            nativeRequest.Interactive = prefs.VideoRoutingMode == VideoRoutingMode.YtDlpInteractive;
        }

        var response = await adapter.ExecuteHandoffAsync(nativeRequest, managerInfo, cancellationToken);
        bool ok = response.Ok && response.Launched;

        _activityLog.RecordRoutingEvent(
            requestType,
            request.Url,
            request.Filename,
            managerKey,
            ok,
            ok ? "HandedOff" : "Failed",
            response.Mechanism,
            ok ? null : response.Message);

        return new DownloadRouteDecision
        {
            Ok = ok,
            Launched = response.Launched,
            RequestType = requestType,
            RouteAction = ok ? RouteActionType.Handoff : RouteActionType.PromptUser,
            SelectedManager = managerKey,
            Mechanism = response.Mechanism,
            FfmpegAvailable = ffmpegAvailable,
            AllowChromeFallback = prefs.AllowChromeFallbackForNormal,
            Warning = (managerKey == AppKeys.YtDlp && !ffmpegAvailable)
                ? "FFmpeg was not detected. DASH merging and MP3 conversion may be limited."
                : null,
            RecoveryAction = ok ? null : "Verify the application path in RFL Applications or use Chrome fallback.",
            Message = response.Message ?? (ok ? "Handoff succeeded." : "Handoff failed.")
        };
    }

    private static NativeMessageRequest BuildNativeRequest(DownloadRouteRequest req, string managerKey)
    {
        return new NativeMessageRequest
        {
            Action = "download",
            Manager = managerKey,
            Url = req.Url.Trim(),
            Filename = req.Filename,
            Referer = req.Referer,
            MimeType = req.MimeType,
            LocalPath = req.LocalPath,
            OutputDir = req.OutputDir,
            UserAgent = req.UserAgent,
            Format = req.YtDlpFormat,
            Interactive = req.Interactive
        };
    }

    private bool IsDuplicateWithinWindow(string key)
    {
        if (_dedupWindow <= TimeSpan.Zero) return false;

        lock (_dedupLock)
        {
            var now = DateTimeOffset.UtcNow;
            var expired = _recentRequests.Where(kvp => now - kvp.Value > _dedupWindow).Select(k => k.Key).ToList();
            foreach (var k in expired) _recentRequests.Remove(k);

            if (_recentRequests.TryGetValue(key, out var last) && (now - last) <= _dedupWindow)
            {
                return true;
            }

            _recentRequests[key] = now;
            return false;
        }
    }
}
