// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using RFL.DownloadSelector.Core.Integrations;
using RFL.DownloadSelector.Core.Models;
using RFL.DownloadSelector.Core.Services;

[assembly: InternalsVisibleTo("RFL.DownloadSelector.Tests")]

namespace RFL.DownloadSelector.Host;

internal static class Program
{
    private static readonly INativeMessageProtocol Protocol = new NativeMessageProtocol();
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static ISettingsService _settingsService = new SettingsService();
    private static IActivityLogService _activityLog = new ActivityLogService();
    private static IApplicationDetector _detector = new ApplicationDetector(settingsService: _settingsService);
    private static ChromeIntegrationService _chromeIntegration = new();
    private static IDownloadRouter _router = new DownloadRouter(_detector, _settingsService, _activityLog);

    internal static void ConfigureServices(
        ISettingsService settingsService,
        IActivityLogService activityLog,
        IApplicationDetector detector,
        ChromeIntegrationService chromeIntegration,
        IDownloadRouter router)
    {
        _settingsService = settingsService;
        _activityLog = activityLog;
        _detector = detector;
        _chromeIntegration = chromeIntegration;
        _router = router;
    }

    private static async Task<int> Main()
    {
        // All diagnostic logs go exclusively to stderr + log file. Never write debug text to stdout.
        Console.Error.WriteLine($"[RFL.Host] Starting {ProductMetadata.ProductName} Host v{ProductMetadata.Version} on {RuntimeInformation.OSDescription}");

        try
        {
            var stdIn = Console.OpenStandardInput();
            var stdOut = Console.OpenStandardOutput();

            while (true)
            {
                string? rawMessage;
                try
                {
                    rawMessage = await Protocol.ReadMessageAsync(stdIn);
                    if (rawMessage is null)
                    {
                        Console.Error.WriteLine("[RFL.Host] Input stream closed. Exiting.");
                        return 0;
                    }
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"[RFL.Host] Error reading native message: {ex.Message}");
                    return 1;
                }

                NativeMessageResponse response;
                try
                {
                    response = await ProcessRequestAsync(rawMessage);
                }
                catch (Exception ex)
                {
                    _activityLog.WriteDiagnosticLog("NativeHost", $"Unhandled request error: {ex.Message}", isError: true);
                    response = new NativeMessageResponse
                    {
                        Ok = false,
                        Launched = false,
                        Message = $"Internal host error: {ex.Message}"
                    };
                }

                try
                {
                    string jsonResponse = JsonSerializer.Serialize(response);
                    await Protocol.WriteMessageAsync(stdOut, jsonResponse);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"[RFL.Host] Error writing native message response: {ex.Message}");
                    return 1;
                }
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[RFL.Host] Fatal exception: {ex.Message}");
            return 1;
        }
    }

    internal static async Task<NativeMessageResponse> ProcessRequestAsync(string rawJson)
    {
        NativeMessageRequest? request;
        try
        {
            request = JsonSerializer.Deserialize<NativeMessageRequest>(rawJson, JsonOptions);
        }
        catch (JsonException ex)
        {
            return new NativeMessageResponse
            {
                Ok = false,
                Launched = false,
                Message = $"Malformed JSON payload: {ex.Message}"
            };
        }

        if (request is null)
        {
            return new NativeMessageResponse
            {
                Ok = false,
                Launched = false,
                Message = "Empty request payload received."
            };
        }

        string action = (request.Action ?? string.Empty).Trim().ToLowerInvariant();
        string? requestId = request.RequestId;

        switch (action)
        {
            case "health":
            {
                var prefs = _settingsService.Load();
                return new NativeMessageResponse
                {
                    Ok = true,
                    Action = "health",
                    RequestId = requestId,
                    Status = "healthy",
                    HostVersion = ProductMetadata.Version,
                    ProtocolVersion = 2,
                    Os = RuntimeInformation.OSDescription,
                    Runtime = RuntimeInformation.FrameworkDescription,
                    Settings = ToPublicSettings(prefs)
                };
            }

            case "detect":
            {
                var prefs = _settingsService.Load();
                var detected = _detector.DetectAll(prefs);
                var snapshot = _chromeIntegration.GetIntegrationSnapshot(prefs);
                return new NativeMessageResponse
                {
                    Ok = true,
                    Action = "detect",
                    RequestId = requestId,
                    Managers = detected,
                    Conflicts = snapshot.Conflicts,
                    Settings = ToPublicSettings(prefs),
                    HostVersion = ProductMetadata.Version,
                    ProtocolVersion = 2
                };
            }

            case "get_settings":
            {
                var prefs = _settingsService.Load();
                return new NativeMessageResponse
                {
                    Ok = true,
                    Action = "get_settings",
                    RequestId = requestId,
                    Settings = ToPublicSettings(prefs),
                    HostVersion = ProductMetadata.Version
                };
            }

            case "check_conflicts":
            {
                var prefs = _settingsService.Load();
                var chromeInfo = _chromeIntegration.DetectChrome();
                var conflicts = _chromeIntegration.DetectConflicts(prefs, chromeInfo.DiscoveredProfiles);
                return new NativeMessageResponse
                {
                    Ok = true,
                    Action = "check_conflicts",
                    RequestId = requestId,
                    Conflicts = conflicts
                };
            }

            case "route":
                return await HandleRouteAsync(request, allowPrompt: true);

            case "download":
            case "handoff":
                return await HandleExplicitDownloadAsync(request);

            case "log_chrome_fallback":
                return HandleChromeFallbackLog(request);

            case "ytdlp_info":
            case "video_info":
                return await HandleYtDlpInfoAsync(request);

            case "launch_app":
                return HandleLaunchDesktopApp(request);

            default:
                return new NativeMessageResponse
                {
                    Ok = false,
                    Launched = false,
                    Action = action,
                    RequestId = requestId,
                    Message = $"Unsupported action '{request.Action}'. Supported actions: 'health', 'detect', 'get_settings', 'check_conflicts', 'route', 'download', 'ytdlp_info', 'log_chrome_fallback', 'launch_app'."
                };
        }
    }

    private static async Task<NativeMessageResponse> HandleRouteAsync(NativeMessageRequest request, bool allowPrompt)
    {
        var routeRequest = new DownloadRouteRequest
        {
            Url = request.Url ?? string.Empty,
            Filename = request.Filename,
            Referer = request.Referer,
            MimeType = request.MimeType,
            LocalPath = request.LocalPath,
            OutputDir = request.OutputDir,
            UserAgent = request.UserAgent,
            RequestedManager = request.Manager,
            YtDlpFormat = request.Format,
            Interactive = request.Interactive,
            AllowPrompt = allowPrompt
        };

        var decision = await _router.RouteAsync(routeRequest);
        return new NativeMessageResponse
        {
            Ok = decision.Ok,
            Launched = decision.Launched,
            Action = "route",
            RequestId = request.RequestId,
            Manager = decision.SelectedManager,
            Mechanism = decision.Mechanism,
            Message = decision.Message,
            Decision = decision
        };
    }

    private static async Task<NativeMessageResponse> HandleExplicitDownloadAsync(NativeMessageRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Manager))
        {
            return new NativeMessageResponse
            {
                Ok = false,
                Launched = false,
                Action = "download",
                RequestId = request.RequestId,
                Message = "Missing 'manager' field. Specify 'fdm', 'idm', 'ytdlp', or 'chrome'."
            };
        }

        string mgr = request.Manager.Trim().ToLowerInvariant();
        if (mgr is not (AppKeys.Fdm or AppKeys.Idm or AppKeys.YtDlp or AppKeys.Chrome))
        {
            return new NativeMessageResponse
            {
                Ok = false,
                Launched = false,
                Action = "download",
                RequestId = request.RequestId,
                Manager = mgr,
                Message = $"Download manager '{mgr}' is not supported. Supported managers: 'fdm', 'idm', 'ytdlp', 'chrome'."
            };
        }

        var routeRequest = new DownloadRouteRequest
        {
            Url = request.Url ?? string.Empty,
            Filename = request.Filename,
            Referer = request.Referer,
            MimeType = request.MimeType,
            LocalPath = request.LocalPath,
            OutputDir = request.OutputDir,
            UserAgent = request.UserAgent,
            RequestedManager = mgr,
            YtDlpFormat = request.Format,
            Interactive = request.Interactive,
            AllowPrompt = false
        };

        var decision = await _router.RouteAsync(routeRequest);
        return new NativeMessageResponse
        {
            Ok = decision.Ok,
            Launched = decision.Launched,
            Action = "download",
            RequestId = request.RequestId,
            Manager = decision.SelectedManager,
            Mechanism = decision.Mechanism,
            Message = decision.Message,
            Decision = decision
        };
    }

    private static NativeMessageResponse HandleChromeFallbackLog(NativeMessageRequest request)
    {
        if (!SecurityValidator.TryValidateUrl(request.Url, allowMagnet: true, out _, out var urlError))
        {
            return new NativeMessageResponse
            {
                Ok = false,
                Action = "log_chrome_fallback",
                RequestId = request.RequestId,
                Message = urlError ?? "Invalid URL."
            };
        }

        var reqType = UrlClassifier.Classify(request.Url, request.Filename, request.MimeType);
        if (reqType is DownloadRequestType.Magnet or DownloadRequestType.Torrent)
        {
            return new NativeMessageResponse
            {
                Ok = false,
                Action = "log_chrome_fallback",
                RequestId = request.RequestId,
                Message = "Torrent files and magnet links cannot be routed to Chrome."
            };
        }

        _activityLog.RecordRoutingEvent(
            reqType,
            request.Url!,
            request.Filename,
            AppKeys.Chrome,
            true,
            "ChromeDownload",
            "Google Chrome Built-In Downloader");

        return new NativeMessageResponse
        {
            Ok = true,
            Action = "log_chrome_fallback",
            RequestId = request.RequestId,
            Message = "Chrome download activity recorded."
        };
    }

    private static async Task<NativeMessageResponse> HandleYtDlpInfoAsync(NativeMessageRequest request)
    {
        if (!SecurityValidator.TryValidateUrl(request.Url, allowMagnet: false, out _, out var err))
        {
            return new NativeMessageResponse
            {
                Ok = false,
                Action = "ytdlp_info",
                RequestId = request.RequestId,
                Message = err ?? "Invalid URL for video inspection."
            };
        }

        var prefs = _settingsService.Load();
        var ytdlpInfo = _detector.DetectApplication(AppKeys.YtDlp, prefs);
        if (!ytdlpInfo.Installed || string.IsNullOrWhiteSpace(ytdlpInfo.ExecutablePath))
        {
            return new NativeMessageResponse
            {
                Ok = false,
                Action = "ytdlp_info",
                RequestId = request.RequestId,
                Message = "yt-dlp executable was not detected on this system."
            };
        }

        var info = await YtDlpAdapter.FetchVideoInfoAsync(ytdlpInfo.ExecutablePath, request.Url!);
        if (info == null)
        {
            return new NativeMessageResponse
            {
                Ok = false,
                Action = "ytdlp_info",
                RequestId = request.RequestId,
                Message = "Unable to retrieve media details from this URL."
            };
        }

        return new NativeMessageResponse
        {
            Ok = true,
            Action = "ytdlp_info",
            RequestId = request.RequestId,
            Message = "Video metadata retrieved.",
            Data = info
        };
    }

    private static NativeMessageResponse HandleLaunchDesktopApp(NativeMessageRequest request)
    {
        string? appExe = FindDesktopAppExecutable();
        if (string.IsNullOrEmpty(appExe))
        {
            return new NativeMessageResponse
            {
                Ok = false,
                Launched = false,
                Action = "launch_app",
                RequestId = request.RequestId,
                Message = "RFL Download Selector desktop application executable was not found."
            };
        }

        string safeSection = (request.Section ?? "Dashboard").Trim();
        if (safeSection is not ("Dashboard" or "Applications" or "BrowserIntegration" or "Preferences" or "Activity" or "Settings" or "About"))
        {
            safeSection = "Dashboard";
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = appExe,
                WorkingDirectory = Path.GetDirectoryName(appExe) ?? AppContext.BaseDirectory,
                UseShellExecute = false
            };
            psi.ArgumentList.Add("--section");
            psi.ArgumentList.Add(safeSection);

            using var proc = Process.Start(psi);
            return new NativeMessageResponse
            {
                Ok = proc != null,
                Launched = proc != null,
                Action = "launch_app",
                RequestId = request.RequestId,
                Message = proc != null ? $"Opened RFL Download Selector ({safeSection})." : "Failed to launch RFL Download Selector."
            };
        }
        catch (Exception ex)
        {
            return new NativeMessageResponse
            {
                Ok = false,
                Launched = false,
                Action = "launch_app",
                RequestId = request.RequestId,
                Message = $"Failed to open RFL Download Selector: {ex.Message}"
            };
        }
    }

    private static PublicExtensionSettings ToPublicSettings(UserPreferences prefs)
    {
        return new PublicExtensionSettings
        {
            PreferredDownloader = prefs.PreferredDownloader.ToString(),
            AskEveryTime = prefs.AskEveryTime,
            AllowChromeFallbackForNormal = prefs.AllowChromeFallbackForNormal,
            VideoRoutingMode = prefs.VideoRoutingMode.ToString(),
            DefaultYtDlpFormat = prefs.DefaultYtDlpFormat,
            Theme = prefs.Theme.ToString()
        };
    }

    private static string? FindDesktopAppExecutable()
    {
        string baseDir = AppContext.BaseDirectory;
        string[] candidates =
        [
            Path.Combine(baseDir, "RFL.DownloadSelector.exe"),
            Path.GetFullPath(Path.Combine(baseDir, "..", "RFL.DownloadSelector.exe")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "src", "RFL.DownloadSelector.App", "bin", "Release", "net8.0-windows", "RFL.DownloadSelector.exe")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "src", "RFL.DownloadSelector.App", "bin", "Debug", "net8.0-windows", "RFL.DownloadSelector.exe")),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "RFL Download Selector", "RFL.DownloadSelector.exe")
        ];

        return candidates.FirstOrDefault(p => File.Exists(p) && SecurityValidator.IsValidWindowsExecutableFile(p, out _));
    }
}
