// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

namespace RFL.DownloadSelector.Core.Models;

public static class AppKeys
{
    public const string Fdm = "fdm";
    public const string Idm = "idm";
    public const string YtDlp = "ytdlp";
    public const string Ffmpeg = "ffmpeg";
    public const string Chrome = "chrome";
}

public static class ProductMetadata
{
    public const string ProductName = "RFL Download Selector";
    public const string Organization = "RadianForgeLabs";
    public const string Division = "RFL Studios";
    public const string Version = "1.0.0";
    public const string BuildNumber = "1000";
    public const string NativeHostName = "com.rfl.download_selector";
    public const string LicenseIdentifier = "GPL-3.0-only";
    public const string FdmOfficialDownloadUrl = "https://www.freedownloadmanager.org/download.htm";
    public const string IdmOfficialWebsiteUrl = "https://www.internetdownloadmanager.com/";
    public const string YtDlpOfficialUrl = "https://github.com/yt-dlp/yt-dlp";
    public const string FfmpegOfficialUrl = "https://ffmpeg.org/download.html";

    // Optional release/repository URLs: null until configured cleanly in release builds
    public const string? RepositoryUrl = null;
    public const string? OfficialWebsiteUrl = null;
    public const string? IssueTrackerUrl = null;
    public const string? ChromeWebStoreListingUrl = null;
    public const string? EdgeAddOnsListingUrl = null;
    public const string SupportedBrowsersSummary = "Google Chrome, Microsoft Edge (MV3 · Tested)";
}

public enum PreferredDownloader
{
    AskEveryTime = 0,
    Fdm = 1,
    Idm = 2,
    Chrome = 3
}

public enum VideoRoutingMode
{
    YtDlpInteractive = 0,
    YtDlpBackground = 1,
    AskEveryTime = 2,
    BrowserDefault = 3
}

public enum ThemePreference
{
    Light = 0,
    Dark = 1,
    System = 2
}

public enum ExtensionChannel
{
    Development = 0,
    Production = 1
}

public enum ApplicationDetectionStatus
{
    Ready = 0,
    Detected = 1,
    NotDetected = 2,
    Invalid = 3,
    MissingDependency = 4
}
