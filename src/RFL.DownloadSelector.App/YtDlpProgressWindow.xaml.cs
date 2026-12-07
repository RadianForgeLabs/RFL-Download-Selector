// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using RFL.DownloadSelector.Core.Integrations;
using RFL.DownloadSelector.Core.Models;
using RFL.DownloadSelector.Core.Services;

namespace RFL.DownloadSelector.App;

public partial class YtDlpProgressWindow : Window
{
    private static readonly Regex ProgressRegex = new(
        @"\[download\]\s+(\d+(?:\.\d+)?)%\s+of\s+([^\s]+)(?:\s+at\s+([^\s]+))?(?:\s+ETA\s+([^\s]+))?",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly string _url;
    private readonly string _format;
    private readonly string _outputDir;
    private readonly IApplicationDetector _detector;
    private readonly ISettingsService _settingsService;
    private readonly IActivityLogService _activityLog;

    private Process? _activeProcess;
    private bool _userCancelled;
    private bool _detectedMembersOnly;
    private bool _detectedAuthRequired;
    private bool _detectedOutdated;
    private string? _resolvedYtDlpExePath;

    public YtDlpProgressWindow(
        string url,
        string format,
        string outputDir,
        IApplicationDetector detector,
        ISettingsService settingsService,
        IActivityLogService activityLog)
    {
        InitializeComponent();
        _url = url;
        _format = format;
        _outputDir = SecurityValidator.ValidateSafeDirectory(outputDir)
                     ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        _detector = detector;
        _settingsService = settingsService;
        _activityLog = activityLog;

        UrlText.Text = SecurityValidator.RedactUrl(_url);
        Loaded += async (_, _) => await StartDownloadAsync();
        Closing += (_, _) => TerminateProcessIfRunning();
    }

    private async Task StartDownloadAsync()
    {
        if (!SecurityValidator.TryValidateUrl(_url, allowMagnet: false, out _, out var urlError))
        {
            AppendLog($"Validation error: {urlError}");
            StatusBadgeText.Text = "Invalid URL";
            BtnClose.IsEnabled = true;
            BtnCancel.IsEnabled = false;
            return;
        }

        _userCancelled = false;
        _detectedMembersOnly = false;
        _detectedAuthRequired = false;
        _detectedOutdated = false;
        DownloadProgressBar.Value = 0;
        PercentText.Text = "0%";
        BtnRetry.Visibility = Visibility.Collapsed;
        BtnUpdateYtDlp.IsEnabled = false;
        BtnCancel.IsEnabled = true;
        BtnClose.IsEnabled = false;

        var prefs = _settingsService.Load();
        var ytInfo = _detector.DetectApplication(AppKeys.YtDlp, prefs);
        var ffmpegInfo = _detector.DetectApplication(AppKeys.Ffmpeg, prefs);

        if (!ytInfo.Installed || string.IsNullOrWhiteSpace(ytInfo.ExecutablePath))
        {
            AppendLog("yt-dlp was not detected. Configure yt-dlp.exe in Applications first.");
            StatusBadgeText.Text = "Missing yt-dlp";
            BtnClose.IsEnabled = true;
            BtnCancel.IsEnabled = false;
            return;
        }

        _resolvedYtDlpExePath = ytInfo.ExecutablePath;
        string? ffmpegDir = ffmpegInfo.Installed && !string.IsNullOrWhiteSpace(ffmpegInfo.ExecutablePath)
            ? Path.GetDirectoryName(ffmpegInfo.ExecutablePath)
            : null;

        string? jsRuntimeSpec = YtDlpAdapter.ResolveJsRuntimeArgument();
        string jsRuntimeLabel = string.IsNullOrEmpty(jsRuntimeSpec) ? "None" : jsRuntimeSpec.Split(':')[0];
        bool hasCookies = !string.IsNullOrEmpty(YtDlpAdapter.ValidateCookiesFilePath(prefs.YtDlpCookiesFilePath));

        var (_, formatLabel) = YtDlpAdapter.ResolveFormatArguments(_format, ffmpegDir != null);
        MetaText.Text = $"Format: {formatLabel} · FFmpeg: {(ffmpegDir != null ? "Ready" : "Unavailable")} · JS Runtime: {jsRuntimeLabel}{(hasCookies ? " · Cookies: Loaded" : "")}";

        if (ffmpegDir == null)
        {
            AppendLog("[Notice] FFmpeg was not detected; adaptive stream muxing or MP3 conversion may be unavailable.");
        }

        Directory.CreateDirectory(_outputDir);
        var psi = YtDlpAdapter.BuildYtDlpStartInfo(
            ytInfo.ExecutablePath,
            _url.Trim(),
            _outputDir,
            _format,
            ffmpegDir,
            createNoWindow: true,
            redirectOutput: true,
            cookiesFilePath: prefs.YtDlpCookiesFilePath);

        AppendLog($"Starting: {Path.GetFileName(ytInfo.ExecutablePath)} ({formatLabel}, JS runtime: {jsRuntimeLabel})");
        StatusBadgeText.Text = "Downloading...";

        try
        {
            _activeProcess = Process.Start(psi);
            if (_activeProcess == null)
            {
                AppendLog("Failed to spawn yt-dlp process.");
                StatusBadgeText.Text = "Launch Failed";
                BtnClose.IsEnabled = true;
                BtnCancel.IsEnabled = false;
                return;
            }

            var outTask = PumpStreamAsync(_activeProcess.StandardOutput);
            var errTask = PumpStreamAsync(_activeProcess.StandardError);
            await Task.WhenAll(_activeProcess.WaitForExitAsync(), outTask, errTask);

            int code = _activeProcess.ExitCode;
            if (_userCancelled)
            {
                StatusBadgeText.Text = "Cancelled";
                ProgressDetailText.Text = "Download cancelled by user.";
                _activityLog.RecordRoutingEvent(DownloadRequestType.VideoMedia, _url, null, AppKeys.YtDlp, false, "Cancelled", "yt-dlp Interactive Window");
            }
            else if (code == 0)
            {
                DownloadProgressBar.Value = 100;
                PercentText.Text = "100%";
                StatusBadgeText.Text = "Completed";
                ProgressDetailText.Text = $"Saved to {_outputDir}";
                AppendLog("Download completed cleanly.");
                _activityLog.RecordRoutingEvent(DownloadRequestType.VideoMedia, _url, null, AppKeys.YtDlp, true, "Completed", "yt-dlp Interactive Window");
            }
            else
            {
                if (_detectedMembersOnly)
                {
                    StatusBadgeText.Text = "Members-Only Content";
                    ProgressDetailText.Text = "This video requires YouTube channel membership. RFL does not bypass access controls; configure your own authorized cookies.txt in settings.json if you are a member.";
                    AppendLog("[Info] Members-only videos cannot be downloaded without channel membership authorization.");
                }
                else if (_detectedAuthRequired)
                {
                    StatusBadgeText.Text = "Sign-In Required";
                    ProgressDetailText.Text = "YouTube requested sign-in verification. Configure an authorized Netscape cookies.txt path in settings.json if you own access.";
                }
                else
                {
                    StatusBadgeText.Text = $"Failed (Exit {code})";
                    ProgressDetailText.Text = _detectedOutdated
                        ? "yt-dlp failed and may be outdated. Click 'Update yt-dlp' below, then 'Retry'."
                        : "yt-dlp exited with an error. Inspect log output or try 'Update yt-dlp' then 'Retry'.";
                }
                BtnRetry.Visibility = Visibility.Visible;
                _activityLog.RecordRoutingEvent(DownloadRequestType.VideoMedia, _url, null, AppKeys.YtDlp, false, "Failed", "yt-dlp Interactive Window", $"Exit code {code}");
            }
        }
        catch (Exception ex)
        {
            AppendLog($"Execution error: {ex.Message}");
            StatusBadgeText.Text = "Error";
            BtnRetry.Visibility = Visibility.Visible;
            _activityLog.RecordRoutingEvent(DownloadRequestType.VideoMedia, _url, null, AppKeys.YtDlp, false, "Failed", "yt-dlp Interactive Window", ex.Message);
        }
        finally
        {
            BtnCancel.IsEnabled = false;
            BtnClose.IsEnabled = true;
            BtnUpdateYtDlp.IsEnabled = !string.IsNullOrEmpty(_resolvedYtDlpExePath);
        }
    }

    private async Task PumpStreamAsync(StreamReader reader)
    {
        while (true)
        {
            string? line = await reader.ReadLineAsync();
            if (line == null) break;
            if (string.IsNullOrWhiteSpace(line)) continue;

            Dispatcher.Invoke(() =>
            {
                var match = ProgressRegex.Match(line);
                if (match.Success && double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double pct))
                {
                    DownloadProgressBar.Value = Math.Clamp(pct, 0, 100);
                    PercentText.Text = $"{pct:0.0}%";
                    string size = match.Groups[2].Value;
                    string speed = match.Groups[3].Success ? match.Groups[3].Value : "";
                    string eta = match.Groups[4].Success ? match.Groups[4].Value : "";
                    ProgressDetailText.Text = $"Downloading {size}" +
                                              (!string.IsNullOrEmpty(speed) ? $" at {speed}" : "") +
                                              (!string.IsNullOrEmpty(eta) ? $" · ETA {eta}" : "");
                }
                else
                {
                    if (line.Contains("members-only", StringComparison.OrdinalIgnoreCase) ||
                        line.Contains("Join this channel", StringComparison.OrdinalIgnoreCase))
                    {
                        _detectedMembersOnly = true;
                    }
                    else if (line.Contains("Sign in to confirm", StringComparison.OrdinalIgnoreCase) ||
                             line.Contains("Use --cookies", StringComparison.OrdinalIgnoreCase))
                    {
                        _detectedAuthRequired = true;
                    }
                    else if (line.Contains("older than 90 days", StringComparison.OrdinalIgnoreCase))
                    {
                        _detectedOutdated = true;
                    }
                    AppendLog(line);
                }
            });
        }
    }

    private void AppendLog(string line)
    {
        LogOutputBox.AppendText(line + Environment.NewLine);
        LogOutputBox.ScrollToEnd();
    }

    private void TerminateProcessIfRunning()
    {
        try
        {
            if (_activeProcess != null && !_activeProcess.HasExited)
            {
                _activeProcess.Kill(entireProcessTree: true);
            }
        }
        catch { }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        _userCancelled = true;
        BtnCancel.IsEnabled = false;
        AppendLog("Cancelling download...");
        TerminateProcessIfRunning();
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_outputDir);
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                ArgumentList = { _outputDir },
                UseShellExecute = false
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not open folder: {ex.Message}", ProductMetadata.ProductName, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void UpdateYtDlp_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_resolvedYtDlpExePath) ||
            !SecurityValidator.IsValidWindowsExecutableFile(_resolvedYtDlpExePath, out _))
        {
            AppendLog("Cannot update: valid yt-dlp executable path not found.");
            return;
        }

        BtnUpdateYtDlp.IsEnabled = false;
        BtnRetry.IsEnabled = false;
        BtnClose.IsEnabled = false;
        StatusBadgeText.Text = "Updating yt-dlp...";
        ProgressDetailText.Text = "Checking and downloading latest yt-dlp release...";
        AppendLog($"Running: {Path.GetFileName(_resolvedYtDlpExePath)} --update");

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = _resolvedYtDlpExePath,
                WorkingDirectory = Path.GetDirectoryName(_resolvedYtDlpExePath) ?? AppContext.BaseDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            psi.ArgumentList.Add("--update");

            _activeProcess = Process.Start(psi);
            if (_activeProcess != null)
            {
                var outTask = PumpStreamAsync(_activeProcess.StandardOutput);
                var errTask = PumpStreamAsync(_activeProcess.StandardError);
                await Task.WhenAll(_activeProcess.WaitForExitAsync(), outTask, errTask);
                StatusBadgeText.Text = _activeProcess.ExitCode == 0 ? "yt-dlp Updated" : $"Update Failed (Exit {_activeProcess.ExitCode})";
                ProgressDetailText.Text = _activeProcess.ExitCode == 0 ? "yt-dlp is ready. Click 'Retry' to download." : "yt-dlp update failed. Inspect log output above.";
            }
        }
        catch (Exception ex)
        {
            AppendLog($"Update error: {ex.Message}");
            StatusBadgeText.Text = "Update Error";
        }
        finally
        {
            BtnUpdateYtDlp.IsEnabled = true;
            BtnRetry.IsEnabled = true;
            BtnRetry.Visibility = Visibility.Visible;
            BtnClose.IsEnabled = true;
        }
    }

    private async void Retry_Click(object sender, RoutedEventArgs e)
    {
        await StartDownloadAsync();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
