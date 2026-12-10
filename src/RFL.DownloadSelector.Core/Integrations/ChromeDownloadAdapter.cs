// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using RFL.DownloadSelector.Core.Models;
using RFL.DownloadSelector.Core.Services;

namespace RFL.DownloadSelector.Core.Integrations;

/// <summary>
/// Built-in Chrome fallback adapter. Never accepts torrent files or magnet links.
/// </summary>
public class ChromeDownloadAdapter : IDownloadManagerAdapter
{
    public string ManagerKey => AppKeys.Chrome;

    public Task<NativeMessageResponse> ExecuteHandoffAsync(
        NativeMessageRequest request,
        ManagerInfo managerInfo,
        CancellationToken cancellationToken = default)
    {
        var reqType = UrlClassifier.Classify(request.Url, request.Filename, request.MimeType);
        if (reqType is DownloadRequestType.Magnet or DownloadRequestType.Torrent)
        {
            return Task.FromResult(new NativeMessageResponse
            {
                Ok = false,
                Launched = false,
                Manager = ManagerKey,
                Message = "Torrent files and magnet links must be handled by Free Download Manager and cannot fall back to Chrome."
            });
        }

        if (!SecurityValidator.TryValidateUrl(request.Url, allowMagnet: false, out _, out var urlError))
        {
            return Task.FromResult(new NativeMessageResponse
            {
                Ok = false,
                Launched = false,
                Manager = ManagerKey,
                Message = urlError ?? "Invalid URL for Chrome download."
            });
        }

        return Task.FromResult(new NativeMessageResponse
        {
            Ok = true,
            Launched = true,
            Manager = ManagerKey,
            Mechanism = "Browser Built-In Downloader (Chrome / Edge)",
            Message = "Download approved for built-in browser handling."
        });
    }
}
