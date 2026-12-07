// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using RFL.DownloadSelector.Core.Models;
using RFL.DownloadSelector.Core.Services;

namespace RFL.DownloadSelector.Core.Integrations;

/// <summary>
/// Free Download Manager 6.x adapter.
/// - Supports HTTP/HTTPS via FDM's official companion host (wenativehost.exe) IPC bridge.
/// - Supports magnet: URIs and .torrent URLs via FDM's registered FreeDownloadManager.Assoc command ("fdm.exe" "%1")
///   using structured ProcessStartInfo.ArgumentList (never shell concatenation).
/// </summary>
public class FdmAdapter : IDownloadManagerAdapter
{
    public string ManagerKey => AppKeys.Fdm;

    public async Task<NativeMessageResponse> ExecuteHandoffAsync(
        NativeMessageRequest request,
        ManagerInfo managerInfo,
        CancellationToken cancellationToken = default)
    {
        if (!SecurityValidator.TryValidateUrl(request.Url, allowMagnet: true, out var parsedUri, out var urlError) || parsedUri == null)
        {
            return new NativeMessageResponse
            {
                Ok = false,
                Launched = false,
                Manager = ManagerKey,
                Message = urlError ?? "Invalid URL for Free Download Manager."
            };
        }

        string? peError = null;
        if (!managerInfo.Installed ||
            string.IsNullOrWhiteSpace(managerInfo.ExecutablePath) ||
            !SecurityValidator.IsValidWindowsExecutableFile(managerInfo.ExecutablePath, out peError))
        {
            return new NativeMessageResponse
            {
                Ok = false,
                Launched = false,
                Manager = ManagerKey,
                Message = peError ?? "Free Download Manager is not installed or its executable path is invalid."
            };
        }

        string fdmExe = managerInfo.ExecutablePath;
        string? dir = Path.GetDirectoryName(fdmExe);

        // Route magnet: URIs and .torrent links using FDM's registered association handler: "fdm.exe" "%1"
        var reqType = UrlClassifier.Classify(request.Url, request.Filename, request.MimeType);
        if (reqType == DownloadRequestType.Magnet || reqType == DownloadRequestType.Torrent)
        {
            return await ExecuteTorrentOrMagnetHandoffAsync(fdmExe, dir, request.Url!.Trim(), reqType, cancellationToken);
        }

        // Standard HTTP/HTTPS: use wenativehost.exe companion IPC bridge if available
        string? wenativeHost = !string.IsNullOrEmpty(dir) ? Path.Combine(dir, "wenativehost.exe") : null;
        if (!string.IsNullOrEmpty(wenativeHost) && SecurityValidator.IsValidWindowsExecutableFile(wenativeHost, out _))
        {
            try
            {
                bool coldStart = await EnsureFdmRunningAndReadyAsync(fdmExe, dir, cancellationToken);

                int maxAttempts = coldStart ? 6 : 2;
                string? lastError = null;
                for (int attempt = 1; attempt <= maxAttempts; attempt++)
                {
                    var (success, error) = await TryDispatchToWenativeHostAsync(wenativeHost, dir, request, cancellationToken);
                    if (success)
                    {
                        return new NativeMessageResponse
                        {
                            Ok = true,
                            Launched = true,
                            Manager = ManagerKey,
                            Mechanism = "FDM Native Host Bridge (wenativehost.exe)",
                            Message = "Download successfully handed off to Free Download Manager."
                        };
                    }

                    lastError = error;
                    if (attempt < maxAttempts)
                    {
                        Console.Error.WriteLine($"[RFL.FdmAdapter] Cold-start/IPC attempt {attempt}/{maxAttempts} not ready ({error}); waiting...");
                        await Task.Delay(coldStart ? 900 : 700, cancellationToken);
                    }
                }

                return new NativeMessageResponse
                {
                    Ok = false,
                    Launched = false,
                    Manager = ManagerKey,
                    Message = lastError ?? "Free Download Manager bridge did not confirm the download."
                };
            }
            catch (Exception ex)
            {
                return new NativeMessageResponse
                {
                    Ok = false,
                    Launched = false,
                    Manager = ManagerKey,
                    Message = $"FDM handoff error: {ex.Message}"
                };
            }
        }

        // If wenativehost.exe isn't present alongside manual fdm.exe, invoke registered "%1" argument directly
        return await LaunchFdmWithUriArgumentAsync(fdmExe, dir, request.Url!.Trim(), "FDM Executable URI Argument (fdm.exe)");
    }

    private static async Task<NativeMessageResponse> ExecuteTorrentOrMagnetHandoffAsync(
        string fdmExe,
        string? dir,
        string url,
        DownloadRequestType reqType,
        CancellationToken ct)
    {
        try
        {
            await EnsureFdmRunningAndReadyAsync(fdmExe, dir, ct);
            string mechanism = reqType == DownloadRequestType.Magnet
                ? "FDM Magnet Protocol Handler (FreeDownloadManager.Assoc)"
                : "FDM Torrent Handler (FreeDownloadManager.Assoc)";
            return await LaunchFdmWithUriArgumentAsync(fdmExe, dir, url, mechanism);
        }
        catch (Exception ex)
        {
            return new NativeMessageResponse
            {
                Ok = false,
                Launched = false,
                Manager = AppKeys.Fdm,
                Message = $"Failed to hand off {reqType} download to Free Download Manager: {ex.Message}"
            };
        }
    }

    private static Task<NativeMessageResponse> LaunchFdmWithUriArgumentAsync(
        string fdmExe,
        string? dir,
        string url,
        string mechanism)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fdmExe,
            WorkingDirectory = dir ?? AppContext.BaseDirectory,
            UseShellExecute = false,
            CreateNoWindow = false
        };
        psi.ArgumentList.Add(url);

        using var proc = Process.Start(psi);
        if (proc == null)
        {
            return Task.FromResult(new NativeMessageResponse
            {
                Ok = false,
                Launched = false,
                Manager = AppKeys.Fdm,
                Message = "Unable to launch Free Download Manager process."
            });
        }

        return Task.FromResult(new NativeMessageResponse
        {
            Ok = true,
            Launched = true,
            Manager = AppKeys.Fdm,
            Mechanism = mechanism,
            Message = "Download handed off to Free Download Manager."
        });
    }

    private static async Task<bool> EnsureFdmRunningAndReadyAsync(string fdmExe, string? dir, CancellationToken ct)
    {
        bool needsLaunch = false;
        try
        {
            var existing = Process.GetProcessesByName("fdm");
            needsLaunch = existing.Length == 0;
            foreach (var p in existing) p.Dispose();

            if (needsLaunch)
            {
                Console.Error.WriteLine($"[RFL.FdmAdapter] Cold-starting Free Download Manager: {fdmExe}");
                var psi = new ProcessStartInfo
                {
                    FileName = fdmExe,
                    WorkingDirectory = dir ?? AppContext.BaseDirectory,
                    UseShellExecute = false
                };
                using var launched = Process.Start(psi);
                try { launched?.WaitForInputIdle(3000); } catch { }
            }

            var sw = Stopwatch.StartNew();
            bool pipeFound = false;
            int timeoutMs = needsLaunch ? 12000 : 1200;

            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                if (IsFdmPipePresent())
                {
                    pipeFound = true;
                    break;
                }
                await Task.Delay(150, ct);
            }

            if (needsLaunch)
            {
                // Allow Qt IPC server inside fdm.exe enough time to bind its message dispatcher
                await Task.Delay(pipeFound ? 1400 : 2500, ct);
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[RFL.FdmAdapter] Note ensuring FDM running: {ex.Message}");
        }

        return needsLaunch;
    }

    private static bool IsFdmPipePresent()
    {
        try
        {
            return Directory.GetFiles(@"\\.\pipe\", "*FDE8C8BF*").Length > 0;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<(bool Success, string? ErrorMessage)> TryDispatchToWenativeHostAsync(
        string wenativeHost,
        string? dir,
        NativeMessageRequest request,
        CancellationToken ct)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = wenativeHost,
                WorkingDirectory = dir ?? AppContext.BaseDirectory,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var process = Process.Start(psi);
            if (process == null)
                return (false, "Failed to start wenativehost.exe companion process.");

            var handshakeObj = new
            {
                id = "1",
                type = "handshake",
                handshake = new
                {
                    api_version = "2",
                    browser = "Chrome"
                }
            };

            await SendFramedMessageAsync(process.StandardInput.BaseStream, JsonSerializer.Serialize(handshakeObj), ct);

            // Verify FDM's Qt IPC server is truly alive and responded without error
            string? hsRaw = null;
            using (var hsCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                hsCts.CancelAfter(TimeSpan.FromSeconds(3));
                try
                {
                    hsRaw = await ReadFramedMessageAsync(process.StandardOutput.BaseStream, hsCts.Token);
                }
                catch { }
            }

            if (string.IsNullOrWhiteSpace(hsRaw))
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                return (false, "FDM IPC handshake timed out (FDM may still be starting up).");
            }

            try
            {
                using var doc = JsonDocument.Parse(hsRaw);
                string errText = doc.RootElement.TryGetProperty("error", out var ep) && ep.ValueKind == JsonValueKind.String
                    ? ep.GetString() ?? string.Empty
                    : string.Empty;
                string fdmVer = doc.RootElement.TryGetProperty("version", out var vp) && vp.ValueKind == JsonValueKind.String
                    ? vp.GetString() ?? string.Empty
                    : string.Empty;

                if (!string.IsNullOrWhiteSpace(errText) || string.IsNullOrWhiteSpace(fdmVer))
                {
                    try { process.Kill(entireProcessTree: true); } catch { }
                    return (false, string.IsNullOrWhiteSpace(errText)
                        ? "FDM reported empty version on handshake; IPC server not ready yet."
                        : $"FDM IPC handshake error: {errText}");
                }
            }
            catch (JsonException)
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                return (false, "Invalid handshake response from wenativehost.exe.");
            }

            string cleanName = SecurityValidator.SanitizeFilename(request.Filename);
            var createDownloadsObj = new
            {
                id = "2",
                type = "create_downloads",
                create_downloads = new
                {
                    catchedDownloads = "1",
                    downloads = new[]
                    {
                        new
                        {
                            url = request.Url!.Trim(),
                            originalUrl = request.Url!.Trim(),
                            httpReferer = request.Referer ?? string.Empty,
                            suggestedName = cleanName,
                            userAgent = string.IsNullOrWhiteSpace(request.UserAgent)
                                ? "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36"
                                : request.UserAgent
                        }
                    }
                }
            };

            await SendFramedMessageAsync(process.StandardInput.BaseStream, JsonSerializer.Serialize(createDownloadsObj), ct);
            await Task.Delay(950, ct);

            try
            {
                process.StandardInput.Close();
                if (!process.WaitForExit(1200))
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch { }

            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static async Task SendFramedMessageAsync(Stream stream, string json, CancellationToken ct)
    {
        byte[] payload = Encoding.UTF8.GetBytes(json);
        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);
        await stream.WriteAsync(header, ct);
        await stream.WriteAsync(payload, ct);
        await stream.FlushAsync(ct);
    }

    private static async Task<string?> ReadFramedMessageAsync(Stream stream, CancellationToken ct)
    {
        byte[] header = new byte[4];
        int read = await stream.ReadAsync(header.AsMemory(0, 4), ct);
        if (read < 4) return null;
        int len = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (len <= 0 || len > 10 * 1024 * 1024) return null;
        byte[] payload = new byte[len];
        await stream.ReadExactlyAsync(payload, ct);
        return Encoding.UTF8.GetString(payload);
    }
}
