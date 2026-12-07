// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using System.Diagnostics;
using System.Text.Json;
using RFL.DownloadSelector.Core.Models;
using RFL.DownloadSelector.Core.Services;

namespace RFL.DownloadSelector.Core.Integrations;

/// <summary>
/// yt-dlp integration adapter.
/// Uses structured ProcessStartInfo.ArgumentList only (never concatenating URLs into shell command lines).
/// </summary>
public class YtDlpAdapter : IDownloadManagerAdapter
{
    public string ManagerKey => AppKeys.YtDlp;

    public ManagerInfo? FfmpegInfo { get; set; }

    public Task<NativeMessageResponse> ExecuteHandoffAsync(
        NativeMessageRequest request,
        ManagerInfo managerInfo,
        CancellationToken cancellationToken = default)
    {
        if (!SecurityValidator.TryValidateUrl(request.Url, allowMagnet: false, out _, out var urlError))
        {
            return Task.FromResult(new NativeMessageResponse
            {
                Ok = false,
                Launched = false,
                Manager = ManagerKey,
                Message = urlError ?? "Only HTTP and HTTPS URLs are supported for yt-dlp."
            });
        }

        string? peError = null;
        if (!managerInfo.Installed ||
            string.IsNullOrWhiteSpace(managerInfo.ExecutablePath) ||
            !SecurityValidator.IsValidWindowsExecutableFile(managerInfo.ExecutablePath, out peError))
        {
            return Task.FromResult(new NativeMessageResponse
            {
                Ok = false,
                Launched = false,
                Manager = ManagerKey,
                Message = peError ?? "yt-dlp executable was not found or failed validation."
            });
        }

        string exePath = managerInfo.ExecutablePath;
        string? exeDir = Path.GetDirectoryName(exePath);
        string? ffmpegLocation = ResolveFfmpegDirectory(exeDir, FfmpegInfo);
        bool hasFfmpeg = !string.IsNullOrEmpty(ffmpegLocation);

        string fallbackDownloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        string outputDir = SecurityValidator.ValidateSafeDirectory(request.OutputDir)
                           ?? SecurityValidator.ValidateSafeDirectory(request.LocalPath)
                           ?? fallbackDownloads;
        Directory.CreateDirectory(outputDir);

        string formatKey = (request.Format ?? "best").Trim().ToLowerInvariant();
        var (_, formatLabel) = ResolveFormatArguments(formatKey, hasFfmpeg);

        bool interactive = request.Interactive ?? true;
        string cleanUrl = request.Url!.Trim();

        try
        {
            // When launched interactively and Desktop App exists nearby, open the native Fluent progress window
            if (interactive)
            {
                string? desktopApp = FindCompanionDesktopAppExecutable();
                if (!string.IsNullOrEmpty(desktopApp))
                {
                    var appPsi = new ProcessStartInfo
                    {
                        FileName = desktopApp,
                        WorkingDirectory = Path.GetDirectoryName(desktopApp) ?? AppContext.BaseDirectory,
                        UseShellExecute = false,
                        CreateNoWindow = false
                    };
                    appPsi.ArgumentList.Add("--ytdlp-download");
                    appPsi.ArgumentList.Add(cleanUrl);
                    appPsi.ArgumentList.Add("--format");
                    appPsi.ArgumentList.Add(formatKey);
                    appPsi.ArgumentList.Add("--output-dir");
                    appPsi.ArgumentList.Add(outputDir);

                    using var appProc = Process.Start(appPsi);
                    if (appProc != null)
                    {
                        return Task.FromResult(new NativeMessageResponse
                        {
                            Ok = true,
                            Launched = true,
                            Manager = ManagerKey,
                            Mechanism = "yt-dlp Interactive Fluent Window",
                            Message = BuildSuccessMessage($"Interactive download opened ({formatLabel}) -> {outputDir}", hasFfmpeg, formatKey)
                        });
                    }
                }
            }

            // Direct structured invocation of yt-dlp.exe via ArgumentList (zero shell execution!)
            var prefs = new SettingsService().Load();
            var psi = BuildYtDlpStartInfo(exePath, cleanUrl, outputDir, formatKey, ffmpegLocation, createNoWindow: !interactive, redirectOutput: false, cookiesFilePath: prefs.YtDlpCookiesFilePath);
            using var proc = Process.Start(psi);
            if (proc == null)
            {
                return Task.FromResult(new NativeMessageResponse
                {
                    Ok = false,
                    Launched = false,
                    Manager = ManagerKey,
                    Message = "Failed to start yt-dlp process."
                });
            }

            return Task.FromResult(new NativeMessageResponse
            {
                Ok = true,
                Launched = true,
                Manager = ManagerKey,
                Mechanism = interactive ? "yt-dlp Direct Console (ArgumentList)" : "yt-dlp Background Process (ArgumentList)",
                Message = BuildSuccessMessage($"Download started ({formatLabel}) -> {outputDir}", hasFfmpeg, formatKey)
            });
        }
        catch (Exception ex)
        {
            return Task.FromResult(new NativeMessageResponse
            {
                Ok = false,
                Launched = false,
                Manager = ManagerKey,
                Message = $"Failed to execute yt-dlp: {ex.Message}"
            });
        }
    }

    public static ProcessStartInfo BuildYtDlpStartInfo(
        string exePath,
        string url,
        string outputDir,
        string formatKey,
        string? ffmpegDirectory,
        bool createNoWindow,
        bool redirectOutput = false,
        string? cookiesFilePath = null)
    {
        bool hasFfmpeg = !string.IsNullOrWhiteSpace(ffmpegDirectory);
        var (argTokens, _) = ResolveFormatArguments(formatKey, hasFfmpeg);

        var psi = new ProcessStartInfo
        {
            FileName = exePath,
            WorkingDirectory = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory,
            UseShellExecute = false,
            CreateNoWindow = createNoWindow,
            RedirectStandardOutput = redirectOutput,
            RedirectStandardError = redirectOutput
        };

        // Disable arbitrary --exec post-processing from remote playlists/configs
        psi.ArgumentList.Add("--no-exec");
        psi.ArgumentList.Add("--no-update");
        psi.ArgumentList.Add("--newline");

        string? jsRuntimeSpec = ResolveJsRuntimeArgument();
        if (!string.IsNullOrEmpty(jsRuntimeSpec))
        {
            psi.ArgumentList.Add("--js-runtimes");
            psi.ArgumentList.Add(jsRuntimeSpec);
        }

        string? safeCookies = ValidateCookiesFilePath(cookiesFilePath);
        if (!string.IsNullOrEmpty(safeCookies))
        {
            psi.ArgumentList.Add("--cookies");
            psi.ArgumentList.Add(safeCookies);
        }

        if (hasFfmpeg)
        {
            psi.ArgumentList.Add("--ffmpeg-location");
            psi.ArgumentList.Add(ffmpegDirectory!);
        }

        foreach (string token in argTokens)
        {
            psi.ArgumentList.Add(token);
        }

        psi.ArgumentList.Add("-P");
        psi.ArgumentList.Add(outputDir);
        psi.ArgumentList.Add("-o");
        psi.ArgumentList.Add("%(title).160B [%(id)s].%(ext)s");
        psi.ArgumentList.Add("--");
        psi.ArgumentList.Add(url);

        return psi;
    }

    public static async Task<Dictionary<string, object?>?> FetchVideoInfoAsync(
        string exePath,
        string url,
        CancellationToken cancellationToken = default)
    {
        if (!SecurityValidator.TryValidateUrl(url, allowMagnet: false, out _, out _) ||
            !SecurityValidator.IsValidWindowsExecutableFile(exePath, out _))
        {
            return null;
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                WorkingDirectory = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("--dump-single-json");
            psi.ArgumentList.Add("--no-warnings");
            psi.ArgumentList.Add("--no-update");
            psi.ArgumentList.Add("--flat-playlist");
            psi.ArgumentList.Add("--skip-download");
            psi.ArgumentList.Add("--no-exec");

            string? jsRuntimeSpec = ResolveJsRuntimeArgument();
            if (!string.IsNullOrEmpty(jsRuntimeSpec))
            {
                psi.ArgumentList.Add("--js-runtimes");
                psi.ArgumentList.Add(jsRuntimeSpec);
            }

            psi.ArgumentList.Add("--");
            psi.ArgumentList.Add(url.Trim());

            using var proc = Process.Start(psi);
            if (proc == null) return null;

            var stdoutTask = proc.StandardOutput.ReadToEndAsync(cancellationToken);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(15));

            var completed = await Task.WhenAny(stdoutTask, Task.Delay(Timeout.Infinite, cts.Token));
            if (completed != stdoutTask)
            {
                try { proc.Kill(entireProcessTree: true); } catch { }
                return null;
            }

            string json = await stdoutTask;
            if (string.IsNullOrWhiteSpace(json)) return null;

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var dict = new Dictionary<string, object?>();

            if (root.TryGetProperty("id", out var idProp) && idProp.ValueKind == JsonValueKind.String)
                dict["id"] = idProp.GetString();
            if (root.TryGetProperty("title", out var titleProp) && titleProp.ValueKind == JsonValueKind.String)
                dict["title"] = titleProp.GetString();
            if (root.TryGetProperty("thumbnail", out var thumbProp) && thumbProp.ValueKind == JsonValueKind.String)
                dict["thumbnail"] = thumbProp.GetString();
            if (root.TryGetProperty("duration", out var durProp) && durProp.TryGetInt64(out long dur))
                dict["duration"] = dur;
            if (root.TryGetProperty("uploader", out var upProp) && upProp.ValueKind == JsonValueKind.String)
                dict["uploader"] = upProp.GetString();
            if (root.TryGetProperty("channel", out var chanProp) && chanProp.ValueKind == JsonValueKind.String)
                dict["channel"] = chanProp.GetString();

            return dict;
        }
        catch
        {
            return null;
        }
    }

    public static (string[] Args, string Label) ResolveFormatArguments(string formatKey, bool hasFfmpeg)
    {
        return formatKey switch
        {
            "1080" or "1080p" or "fhd" => (
                hasFfmpeg
                    ? ["-f", "bv*[height<=1080]+ba/b[height<=1080]/bv*+ba/b", "--merge-output-format", "mp4"]
                    : ["-f", "b[height<=1080]/b"],
                hasFfmpeg ? "1080p Full HD (MP4)" : "1080p Single-Stream (no FFmpeg)"
            ),
            "720" or "720p" or "hd" => (
                hasFfmpeg
                    ? ["-f", "bv*[height<=720]+ba/b[height<=720]/bv*+ba/b", "--merge-output-format", "mp4"]
                    : ["-f", "b[height<=720]/b"],
                hasFfmpeg ? "720p HD (MP4)" : "720p Single-Stream (no FFmpeg)"
            ),
            "4k" or "2160" or "2160p" or "uhd" => (
                hasFfmpeg
                    ? ["-f", "bv*[height<=2160]+ba/b/bv*+ba/b", "--merge-output-format", "mp4"]
                    : ["-f", "b"],
                hasFfmpeg ? "4K / 2160p UHD (MP4)" : "Best Single-Stream (FFmpeg needed for 4K mux)"
            ),
            "audio" or "audio_mp3" or "mp3" => (
                hasFfmpeg
                    ? ["-x", "--audio-format", "mp3", "--audio-quality", "0"]
                    : ["-f", "ba/b"],
                hasFfmpeg ? "Audio Only (MP3 320kbps)" : "Best Audio Stream (FFmpeg needed for MP3 conversion)"
            ),
            "audio_m4a" or "m4a" or "aac" => (
                hasFfmpeg
                    ? ["-x", "--audio-format", "m4a"]
                    : ["-f", "ba[ext=m4a]/ba/b"],
                hasFfmpeg ? "Audio Only (M4A / AAC)" : "Native Audio Stream (M4A/best)"
            ),
            _ => (
                hasFfmpeg
                    ? ["-f", "bv*+ba/b", "--merge-output-format", "mp4"]
                    : ["-f", "b"],
                hasFfmpeg ? "Best Quality Video + Audio (MP4)" : "Best Single-Stream (FFmpeg not detected)"
            )
        };
    }

    /// <summary>
    /// Locates an available JavaScript runtime (deno, bun, or node) for yt-dlp's --js-runtimes option
    /// so YouTube EJS extraction succeeds without missing-runtime warnings or format fallbacks.
    /// </summary>
    public static string? ResolveJsRuntimeArgument()
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

        (string RuntimeName, string ExeName, string[] ExtraCandidates)[] runtimes =
        [
            ("deno", "deno.exe", [
                Path.Combine(userProfile, ".deno", "bin", "deno.exe"),
                Path.Combine(programFiles, "Deno", "deno.exe")
            ]),
            ("bun", "bun.exe", [
                Path.Combine(userProfile, ".bun", "bin", "bun.exe"),
                Path.Combine(programFiles, "Bun", "bun.exe")
            ]),
            ("node", "node.exe", [
                Path.Combine(programFiles, "nodejs", "node.exe"),
                @"E:\Program_Files\nodejs\node.exe",
                Path.Combine(programFilesX86, "nodejs", "node.exe")
            ])
        ];

        string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        string[] pathDirs = pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var (runtimeName, exeName, extraCandidates) in runtimes)
        {
            foreach (string dir in pathDirs)
            {
                try
                {
                    string candidate = Path.Combine(dir, exeName);
                    if (SecurityValidator.IsValidWindowsExecutableFile(candidate, out _))
                    {
                        return $"{runtimeName}:{candidate}";
                    }
                }
                catch { }
            }

            foreach (string candidate in extraCandidates)
            {
                if (!string.IsNullOrWhiteSpace(candidate) && SecurityValidator.IsValidWindowsExecutableFile(candidate, out _))
                {
                    return $"{runtimeName}:{candidate}";
                }
            }
        }

        return null;
    }

    public static string? ValidateCookiesFilePath(string? cookiesPath)
    {
        if (string.IsNullOrWhiteSpace(cookiesPath))
            return null;

        string trimmed = cookiesPath.Trim().Trim('"');
        if (!Path.IsPathFullyQualified(trimmed))
            return null;

        if (!trimmed.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            return null;

        return File.Exists(trimmed) ? trimmed : null;
    }

    private static string? ResolveFfmpegDirectory(string? ytdlpDir, ManagerInfo? ffmpegInfo)
    {
        if (ffmpegInfo != null && ffmpegInfo.Installed && !string.IsNullOrWhiteSpace(ffmpegInfo.ExecutablePath) &&
            SecurityValidator.IsValidWindowsExecutableFile(ffmpegInfo.ExecutablePath, out _))
        {
            return Path.GetDirectoryName(ffmpegInfo.ExecutablePath);
        }

        if (!string.IsNullOrWhiteSpace(ytdlpDir))
        {
            string sibling = Path.Combine(ytdlpDir, "ffmpeg.exe");
            if (SecurityValidator.IsValidWindowsExecutableFile(sibling, out _))
                return ytdlpDir;
        }

        return null;
    }

    private static string BuildSuccessMessage(string baseMsg, bool hasFfmpeg, string formatKey)
    {
        if (hasFfmpeg) return baseMsg;
        return $"{baseMsg} (Note: FFmpeg not found; DASH muxing and MP3 transcoding unavailable.)";
    }

    private static string? FindCompanionDesktopAppExecutable()
    {
        string baseDir = AppContext.BaseDirectory;
        string[] candidates =
        [
            Path.Combine(baseDir, "RFL.DownloadSelector.exe"),
            Path.GetFullPath(Path.Combine(baseDir, "..", "RFL.DownloadSelector.exe")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "src", "RFL.DownloadSelector.App", "bin", "Release", "net8.0-windows", "RFL.DownloadSelector.exe")),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "RFL Download Selector", "RFL.DownloadSelector.exe")
        ];

        return candidates.FirstOrDefault(p => File.Exists(p) && SecurityValidator.IsValidWindowsExecutableFile(p, out _));
    }
}
