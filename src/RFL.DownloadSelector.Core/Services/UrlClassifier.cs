// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using RFL.DownloadSelector.Core.Models;

namespace RFL.DownloadSelector.Core.Services;

public static class UrlClassifier
{
    private static readonly HashSet<string> VideoHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "youtube.com",
        "www.youtube.com",
        "m.youtube.com",
        "music.youtube.com",
        "youtu.be",
        "vimeo.com",
        "player.vimeo.com",
        "twitch.tv",
        "www.twitch.tv",
        "clips.twitch.tv",
        "dailymotion.com",
        "www.dailymotion.com",
        "tiktok.com",
        "www.tiktok.com",
        "vm.tiktok.com",
        "v.redd.it",
        "twitter.com",
        "x.com",
        "instagram.com",
        "www.instagram.com",
        "soundcloud.com",
        "bilibili.com",
        "www.bilibili.com",
        "rumble.com",
        "odysee.com"
    };

    public static DownloadRequestType Classify(string? url, string? filename = null, string? mimeType = null)
    {
        if (!SecurityValidator.TryValidateUrl(url, allowMagnet: true, out var uri, out _) || uri == null)
        {
            return DownloadRequestType.Unsupported;
        }

        // 1. Magnet URI -> Magnet (exclusively routed to FDM)
        if (uri.Scheme.Equals("magnet", StringComparison.OrdinalIgnoreCase))
        {
            return DownloadRequestType.Magnet;
        }

        // 2. Torrent MIME type or .torrent extension in path, query, or suggested filename
        if (!string.IsNullOrWhiteSpace(mimeType) &&
            mimeType.Contains("bittorrent", StringComparison.OrdinalIgnoreCase))
        {
            return DownloadRequestType.Torrent;
        }

        if (HasTorrentExtension(uri.AbsolutePath) ||
            HasTorrentExtension(filename) ||
            HasTorrentQueryParam(uri.Query))
        {
            return DownloadRequestType.Torrent;
        }

        // 3. Video / streaming platforms handled by yt-dlp
        if (IsVideoPlatformUrl(uri))
        {
            return DownloadRequestType.VideoMedia;
        }

        return DownloadRequestType.Normal;
    }

    private static bool HasTorrentExtension(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        string clean = value.Split('?', '#')[0].Trim();
        return clean.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasTorrentQueryParam(string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return false;
        string decoded;
        try
        {
            decoded = Uri.UnescapeDataString(query);
        }
        catch
        {
            decoded = query;
        }

        return decoded.Contains(".torrent", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsVideoPlatformUrl(Uri uri)
    {
        string host = uri.Host;
        bool knownHost = VideoHosts.Contains(host) ||
                         VideoHosts.Any(h => host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase));
        if (!knownHost)
            return false;

        string path = uri.AbsolutePath.ToLowerInvariant();
        if (host.Contains("youtube.com", StringComparison.OrdinalIgnoreCase))
        {
            return path.StartsWith("/watch") ||
                   path.StartsWith("/shorts") ||
                   path.StartsWith("/live") ||
                   path.StartsWith("/playlist") ||
                   path.StartsWith("/embed");
        }

        if (host.Equals("youtu.be", StringComparison.OrdinalIgnoreCase))
        {
            return path.Length > 1;
        }

        if (host.Contains("instagram.com", StringComparison.OrdinalIgnoreCase))
        {
            return path.StartsWith("/reel") || path.StartsWith("/p/") || path.StartsWith("/tv/");
        }

        if (host.Equals("x.com", StringComparison.OrdinalIgnoreCase) ||
            host.Equals("twitter.com", StringComparison.OrdinalIgnoreCase))
        {
            return path.Contains("/status/");
        }

        return path.Length > 1;
    }
}
