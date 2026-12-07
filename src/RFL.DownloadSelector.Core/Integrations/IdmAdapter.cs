// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using System.Diagnostics;
using System.Runtime.InteropServices;
using RFL.DownloadSelector.Core.Integrations.Com;
using RFL.DownloadSelector.Core.Models;
using RFL.DownloadSelector.Core.Services;

namespace RFL.DownloadSelector.Core.Integrations;

public class IdmAdapter : IDownloadManagerAdapter
{
    private static readonly Guid IdmClsid = new("AC746233-E9D3-49CD-862F-068F7B7CCCA4");

    public string ManagerKey => AppKeys.Idm;

    public Task<NativeMessageResponse> ExecuteHandoffAsync(
        NativeMessageRequest request,
        ManagerInfo managerInfo,
        CancellationToken cancellationToken = default)
    {
        if (!SecurityValidator.TryValidateUrl(request.Url, allowMagnet: true, out _, out var urlError))
        {
            return Task.FromResult(new NativeMessageResponse
            {
                Ok = false,
                Launched = false,
                Manager = ManagerKey,
                Message = urlError ?? "Invalid download URL."
            });
        }

        // Enforce mandatory torrent/magnet restriction: NEVER route torrents/magnets to IDM
        var classification = UrlClassifier.Classify(request.Url, request.Filename, request.MimeType);
        if (classification is DownloadRequestType.Magnet or DownloadRequestType.Torrent)
        {
            return Task.FromResult(new NativeMessageResponse
            {
                Ok = false,
                Launched = false,
                Manager = ManagerKey,
                Message = "Torrent files and magnet links are exclusively routed to Free Download Manager and cannot be sent to IDM."
            });
        }

        if (!SecurityValidator.TryValidateUrl(request.Url, allowMagnet: false, out _, out var httpErr))
        {
            return Task.FromResult(new NativeMessageResponse
            {
                Ok = false,
                Launched = false,
                Manager = ManagerKey,
                Message = httpErr ?? "Only HTTP and HTTPS URLs are accepted for IDM handoff."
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
                Message = peError ?? "Internet Download Manager executable was not found or failed validation."
            });
        }

        // 1. Official Tonec COM interface (ICIDMLinkTransmitter / ICIDMLinkTransmitter2)
        try
        {
            if (TryComHandoff(request, out var comResult))
            {
                return Task.FromResult(comResult);
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[RFL.IdmAdapter] COM handoff failed ({ex.Message}). Falling back to structured CLI.");
        }

        // 2. Official IDMan.exe /d <url> [/f <filename>] [/p <localPath>] with ArgumentList
        try
        {
            var cliResult = LaunchIdmCli(request, managerInfo.ExecutablePath);
            return Task.FromResult(cliResult);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[RFL.IdmAdapter] CLI handoff failed: {ex.Message}");
            return Task.FromResult(new NativeMessageResponse
            {
                Ok = false,
                Launched = false,
                Manager = ManagerKey,
                Message = $"Failed to launch Internet Download Manager: {ex.Message}"
            });
        }
    }

    private static bool TryComHandoff(NativeMessageRequest request, out NativeMessageResponse response)
    {
        response = new NativeMessageResponse();
        var comType = Type.GetTypeFromCLSID(IdmClsid) ?? Type.GetTypeFromProgID("IDMan.CIDMLinkTransmitter");
        if (comType == null)
            return false;

        var instance = Activator.CreateInstance(comType);
        if (instance == null)
            return false;

        try
        {
            string url = request.Url!.Trim();
            string referer = request.Referer ?? string.Empty;
            string localFileName = SecurityValidator.SanitizeFilename(request.Filename);
            string localPath = SecurityValidator.ValidateSafeDirectory(request.LocalPath) ?? string.Empty;

            int hr = -1;
            if (instance is ICIDMLinkTransmitter2 transmitter2)
            {
                hr = transmitter2.SendLinkToIDM2(
                    url, referer, string.Empty, string.Empty, string.Empty, string.Empty,
                    localPath, localFileName, 0, null, null);
            }
            else if (instance is ICIDMLinkTransmitter transmitter)
            {
                hr = transmitter.SendLinkToIDM(
                    url, referer, string.Empty, string.Empty, string.Empty, string.Empty,
                    localPath, localFileName, 0);
            }

            if (hr == 0)
            {
                response = new NativeMessageResponse
                {
                    Ok = true,
                    Launched = true,
                    Manager = AppKeys.Idm,
                    Mechanism = "COM (ICIDMLinkTransmitter)",
                    Message = "Download successfully handed off to Internet Download Manager via COM."
                };
                return true;
            }
        }
        finally
        {
            if (Marshal.IsComObject(instance))
            {
                Marshal.ReleaseComObject(instance);
            }
        }

        return false;
    }

    private static NativeMessageResponse LaunchIdmCli(NativeMessageRequest request, string exePath)
    {
        var psi = new ProcessStartInfo
        {
            FileName = exePath,
            WorkingDirectory = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        psi.ArgumentList.Add("/d");
        psi.ArgumentList.Add(request.Url!.Trim());

        var cleanFilename = SecurityValidator.SanitizeFilename(request.Filename);
        if (!string.IsNullOrWhiteSpace(cleanFilename))
        {
            psi.ArgumentList.Add("/f");
            psi.ArgumentList.Add(cleanFilename);
        }

        var safeDir = SecurityValidator.ValidateSafeDirectory(request.LocalPath);
        if (!string.IsNullOrWhiteSpace(safeDir))
        {
            psi.ArgumentList.Add("/p");
            psi.ArgumentList.Add(safeDir);
        }

        using var process = Process.Start(psi);
        if (process == null)
        {
            return new NativeMessageResponse
            {
                Ok = false,
                Launched = false,
                Manager = AppKeys.Idm,
                Message = "Could not start IDMan.exe process."
            };
        }

        return new NativeMessageResponse
        {
            Ok = true,
            Launched = true,
            Manager = AppKeys.Idm,
            Mechanism = "CLI (IDMan.exe /d URL)",
            Message = "Download successfully launched in Internet Download Manager."
        };
    }
}
