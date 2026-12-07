// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using Microsoft.Win32;
using RFL.DownloadSelector.Core.Models;

namespace RFL.DownloadSelector.Core.Services;

public interface IApplicationDetector
{
    Dictionary<string, ManagerInfo> DetectAll(UserPreferences? preferences = null);
    ManagerInfo DetectApplication(string appKey, UserPreferences? preferences = null);
    (bool IsValid, string? Version, string Message) ValidateManualExecutable(string appKey, string executablePath);
}

public class ApplicationDetector : IApplicationDetector
{
    private readonly ISystemProbe _probe;
    private readonly ISettingsService? _settingsService;

    public ApplicationDetector(ISystemProbe? probe = null, ISettingsService? settingsService = null)
    {
        _probe = probe ?? new WindowsSystemProbe();
        _settingsService = settingsService;
    }

    public Dictionary<string, ManagerInfo> DetectAll(UserPreferences? preferences = null)
    {
        var prefs = preferences ?? _settingsService?.Load() ?? new UserPreferences();
        return new Dictionary<string, ManagerInfo>(StringComparer.OrdinalIgnoreCase)
        {
            [AppKeys.Fdm] = DetectFdm(prefs),
            [AppKeys.Idm] = DetectIdm(prefs),
            [AppKeys.YtDlp] = DetectYtDlp(prefs),
            [AppKeys.Ffmpeg] = DetectFfmpeg(prefs)
        };
    }

    public ManagerInfo DetectApplication(string appKey, UserPreferences? preferences = null)
    {
        var prefs = preferences ?? _settingsService?.Load() ?? new UserPreferences();
        return (appKey ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            AppKeys.Fdm => DetectFdm(prefs),
            AppKeys.Idm => DetectIdm(prefs),
            AppKeys.YtDlp => DetectYtDlp(prefs),
            AppKeys.Ffmpeg => DetectFfmpeg(prefs),
            _ => new ManagerInfo
            {
                AppKey = appKey ?? string.Empty,
                DisplayName = appKey ?? "Unknown",
                Installed = false,
                Supported = false,
                DetectionStatus = ApplicationDetectionStatus.NotDetected,
                StatusMessage = $"Unknown application key '{appKey}'."
            }
        };
    }

    public (bool IsValid, string? Version, string Message) ValidateManualExecutable(string appKey, string executablePath)
    {
        string key = (appKey ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(executablePath))
            return (false, null, "No file path was selected.");

        if (!_probe.IsValidExecutable(executablePath, out var peError))
            return (false, null, peError ?? "Selected file is not a valid Windows executable.");

        var meta = _probe.GetFileMetadata(executablePath);

        switch (key)
        {
            case AppKeys.Fdm:
            {
                bool matchesName =
                    Path.GetFileName(executablePath).Equals("fdm.exe", StringComparison.OrdinalIgnoreCase) ||
                    (meta.OriginalFilename?.Contains("fdm", StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (meta.ProductName?.Contains("Free Download Manager", StringComparison.OrdinalIgnoreCase) ?? false);

                if (!matchesName)
                {
                    return (false, null, "Selected executable does not appear to be Free Download Manager (fdm.exe).");
                }

                string? version = meta.ProductVersion ?? meta.FileVersion;
                string? dir = Path.GetDirectoryName(executablePath);
                bool hasBridge = !string.IsNullOrEmpty(dir) && _probe.FileExists(Path.Combine(dir, "wenativehost.exe"));
                return (true, version, hasBridge
                    ? $"Validated Free Download Manager ({version ?? "detected"}) with wenativehost.exe bridge."
                    : $"Validated fdm.exe ({version ?? "detected"}). Direct URI/torrent launch ready; HTTP bridge wenativehost.exe not present beside exe.");
            }

            case AppKeys.Idm:
            {
                bool matchesName =
                    Path.GetFileName(executablePath).Equals("IDMan.exe", StringComparison.OrdinalIgnoreCase) ||
                    (meta.OriginalFilename?.Contains("IDMan", StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (meta.ProductName?.Contains("Internet Download Manager", StringComparison.OrdinalIgnoreCase) ?? false);

                if (!matchesName)
                {
                    return (false, null, "Selected executable does not appear to be Internet Download Manager (IDMan.exe).");
                }

                string? version = meta.ProductVersion ?? meta.FileVersion;
                return (true, version, $"Validated Internet Download Manager ({version ?? "detected"}).");
            }

            case AppKeys.YtDlp:
            {
                var (ok, output) = _probe.RunVersionCommand(executablePath, "--version");
                if (!ok || string.IsNullOrWhiteSpace(output))
                {
                    return (false, null, "Executable did not respond cleanly to '--version'. Verify this is a valid yt-dlp binary.");
                }

                string firstLine = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? "detected";
                if (firstLine.Length > 40 || !char.IsDigit(firstLine[0]))
                {
                    return (false, null, "Executable version output did not match expected yt-dlp format.");
                }

                return (true, firstLine, $"Validated yt-dlp version {firstLine}.");
            }

            case AppKeys.Ffmpeg:
            {
                var (ok, output) = _probe.RunVersionCommand(executablePath, "-version");
                if (!ok || !output.Contains("ffmpeg version", StringComparison.OrdinalIgnoreCase))
                {
                    return (false, null, "Executable did not respond as FFmpeg ('-version' check failed).");
                }

                string version = ParseFfmpegVersion(output) ?? "detected";
                return (true, version, $"Validated FFmpeg {version}.");
            }

            default:
                return (false, null, $"Unsupported application '{appKey}'.");
        }
    }

    private ManagerInfo DetectFdm(UserPreferences prefs)
    {
        var info = new ManagerInfo
        {
            AppKey = AppKeys.Fdm,
            DisplayName = "Free Download Manager",
            OfficialUrl = ProductMetadata.FdmOfficialDownloadUrl,
            Guidance = "Install Free Download Manager 6.x+ for full HTTP, magnet, and .torrent support, or browse to fdm.exe manually."
        };

        // 1. Check manual override first
        if (prefs.ManualPaths.TryGetValue(AppKeys.Fdm, out var manualPath) && !string.IsNullOrWhiteSpace(manualPath))
        {
            info.IsManualOverride = true;
            info.ExecutablePath = manualPath;
            info.DetectionMethod = "Manual Path Configuration";

            var (isValid, ver, msg) = ValidateManualExecutable(AppKeys.Fdm, manualPath);
            info.Exists = _probe.FileExists(manualPath);
            info.PassesValidation = isValid;
            info.Installed = isValid;
            info.Supported = isValid;
            info.Version = ver;
            info.DetectionStatus = isValid ? ApplicationDetectionStatus.Ready : ApplicationDetectionStatus.Invalid;
            info.StatusMessage = msg;
            info.Mechanism = DetermineFdmMechanism(manualPath);
            return info;
        }

        // 2. Automatic detection via Registry & Known Paths
        var (exePath, method, regVersion) = FindFdmExecutableWithMethod();
        if (!string.IsNullOrEmpty(exePath))
        {
            info.ExecutablePath = exePath;
            info.DetectionMethod = method;
            info.Exists = _probe.FileExists(exePath);

            string? peErr = null;
            bool peOk = info.Exists && _probe.IsValidExecutable(exePath, out peErr);
            info.PassesValidation = peOk;
            info.Installed = peOk;
            info.Supported = peOk;

            var meta = peOk ? _probe.GetFileMetadata(exePath) : default;
            info.Version = !string.IsNullOrWhiteSpace(regVersion) ? regVersion : (meta.ProductVersion ?? meta.FileVersion);

            if (peOk)
            {
                string? dir = Path.GetDirectoryName(exePath);
                bool hasBridge = !string.IsNullOrEmpty(dir) && _probe.FileExists(Path.Combine(dir, "wenativehost.exe"));
                info.Mechanism = hasBridge
                    ? "FDM Native Bridge (wenativehost.exe) + Torrent/Magnet CLI"
                    : "FDM Executable URI/Torrent CLI (fdm.exe \"%1\")";
                info.DetectionStatus = ApplicationDetectionStatus.Ready;
                info.StatusMessage = $"Ready (v{info.Version ?? "detected"}) · Detected via {method}";
            }
            else
            {
                info.DetectionStatus = ApplicationDetectionStatus.Invalid;
                info.StatusMessage = peErr ?? "FDM executable failed validation.";
            }
        }
        else
        {
            info.DetectionStatus = ApplicationDetectionStatus.NotDetected;
            info.DetectionMethod = "Registry & Known Directories";
            info.StatusMessage = "Free Download Manager is not installed or could not be located automatically.";
        }

        return info;
    }

    private ManagerInfo DetectIdm(UserPreferences prefs)
    {
        var info = new ManagerInfo
        {
            AppKey = AppKeys.Idm,
            DisplayName = "Internet Download Manager",
            OfficialUrl = ProductMetadata.IdmOfficialWebsiteUrl,
            Guidance = "Install Internet Download Manager from tonec / internetdownloadmanager.com, or browse to IDMan.exe manually."
        };

        if (prefs.ManualPaths.TryGetValue(AppKeys.Idm, out var manualPath) && !string.IsNullOrWhiteSpace(manualPath))
        {
            info.IsManualOverride = true;
            info.ExecutablePath = manualPath;
            info.DetectionMethod = "Manual Path Configuration";

            var (isValid, ver, msg) = ValidateManualExecutable(AppKeys.Idm, manualPath);
            info.Exists = _probe.FileExists(manualPath);
            info.PassesValidation = isValid;
            info.Installed = isValid;
            info.Supported = isValid;
            info.Version = ver;
            info.Mechanism = "COM (ICIDMLinkTransmitter) / CLI (/d URL)";
            info.DetectionStatus = isValid ? ApplicationDetectionStatus.Ready : ApplicationDetectionStatus.Invalid;
            info.StatusMessage = msg;
            return info;
        }

        var (exePath, method, regVersion) = FindIdmExecutableWithMethod();
        if (!string.IsNullOrEmpty(exePath))
        {
            info.ExecutablePath = exePath;
            info.DetectionMethod = method;
            info.Exists = _probe.FileExists(exePath);

            string? peErr = null;
            bool peOk = info.Exists && _probe.IsValidExecutable(exePath, out peErr);
            info.PassesValidation = peOk;
            info.Installed = peOk;
            info.Supported = peOk;

            var meta = peOk ? _probe.GetFileMetadata(exePath) : default;
            info.Version = !string.IsNullOrWhiteSpace(regVersion) ? regVersion : (meta.ProductVersion ?? meta.FileVersion);
            info.Mechanism = "COM (ICIDMLinkTransmitter) / CLI (/d URL)";

            if (peOk)
            {
                info.DetectionStatus = ApplicationDetectionStatus.Ready;
                info.StatusMessage = $"Ready ({info.Version ?? "detected"}) · Detected via {method}";
            }
            else
            {
                info.DetectionStatus = ApplicationDetectionStatus.Invalid;
                info.StatusMessage = peErr ?? "IDMan.exe failed executable validation.";
            }
        }
        else
        {
            info.DetectionStatus = ApplicationDetectionStatus.NotDetected;
            info.DetectionMethod = "Registry & Known Directories";
            info.StatusMessage = "Internet Download Manager is not installed.";
        }

        return info;
    }

    private ManagerInfo DetectYtDlp(UserPreferences prefs)
    {
        var info = new ManagerInfo
        {
            AppKey = AppKeys.YtDlp,
            DisplayName = "yt-dlp",
            OfficialUrl = ProductMetadata.YtDlpOfficialUrl,
            Guidance = "Install yt-dlp (e.g. via winget install yt-dlp.yt-dlp or Ghost Toolbox) or browse directly to yt-dlp.exe."
        };

        if (prefs.ManualPaths.TryGetValue(AppKeys.YtDlp, out var manualPath) && !string.IsNullOrWhiteSpace(manualPath))
        {
            info.IsManualOverride = true;
            info.ExecutablePath = manualPath;
            info.DetectionMethod = "Manual Path Configuration";

            var (isValid, ver, msg) = ValidateManualExecutable(AppKeys.YtDlp, manualPath);
            info.Exists = _probe.FileExists(manualPath);
            info.PassesValidation = isValid;
            info.Installed = isValid;
            info.Supported = isValid;
            info.Version = ver;
            info.Mechanism = "yt-dlp Structured Process Invocation";
            info.DetectionStatus = isValid ? ApplicationDetectionStatus.Ready : ApplicationDetectionStatus.Invalid;
            info.StatusMessage = msg;
            return info;
        }

        var (exePath, method) = FindYtDlpExecutableWithMethod(prefs.ScanPathForTools);
        if (!string.IsNullOrEmpty(exePath))
        {
            info.ExecutablePath = exePath;
            info.DetectionMethod = method;
            info.Exists = _probe.FileExists(exePath);

            var (isValid, ver, msg) = ValidateManualExecutable(AppKeys.YtDlp, exePath);
            info.PassesValidation = isValid;
            info.Installed = isValid;
            info.Supported = isValid;
            info.Version = ver;
            info.Mechanism = "yt-dlp Structured Process Invocation";
            info.DetectionStatus = isValid ? ApplicationDetectionStatus.Ready : ApplicationDetectionStatus.Invalid;
            info.StatusMessage = isValid ? $"Ready (v{ver}) · Detected via {method}" : msg;
        }
        else
        {
            info.DetectionStatus = ApplicationDetectionStatus.NotDetected;
            info.DetectionMethod = "Known Directories & PATH";
            info.StatusMessage = "yt-dlp.exe was not found on this PC.";
        }

        return info;
    }

    private ManagerInfo DetectFfmpeg(UserPreferences prefs)
    {
        var info = new ManagerInfo
        {
            AppKey = AppKeys.Ffmpeg,
            DisplayName = "FFmpeg",
            OfficialUrl = ProductMetadata.FfmpegOfficialUrl,
            Guidance = "FFmpeg is optional for normal downloads, but recommended for yt-dlp 1080p/4K MP4 muxing and MP3/M4A audio conversion."
        };

        if (prefs.ManualPaths.TryGetValue(AppKeys.Ffmpeg, out var manualPath) && !string.IsNullOrWhiteSpace(manualPath))
        {
            info.IsManualOverride = true;
            info.ExecutablePath = manualPath;
            info.DetectionMethod = "Manual Path Configuration";

            var (isValid, ver, msg) = ValidateManualExecutable(AppKeys.Ffmpeg, manualPath);
            info.Exists = _probe.FileExists(manualPath);
            info.PassesValidation = isValid;
            info.Installed = isValid;
            info.Supported = isValid;
            info.Version = ver;
            info.Mechanism = "FFmpeg Media Muxer (--ffmpeg-location)";
            info.DetectionStatus = isValid ? ApplicationDetectionStatus.Ready : ApplicationDetectionStatus.Invalid;
            info.StatusMessage = msg;
            return info;
        }

        // Also check sibling directory of configured yt-dlp if any
        string? ytDlpDir = null;
        if (prefs.ManualPaths.TryGetValue(AppKeys.YtDlp, out var manualYtDlp) && !string.IsNullOrWhiteSpace(manualYtDlp))
        {
            ytDlpDir = Path.GetDirectoryName(manualYtDlp);
        }

        var (exePath, method) = FindFfmpegExecutableWithMethod(prefs.ScanPathForTools, ytDlpDir);
        if (!string.IsNullOrEmpty(exePath))
        {
            info.ExecutablePath = exePath;
            info.DetectionMethod = method;
            info.Exists = _probe.FileExists(exePath);

            var (isValid, ver, msg) = ValidateManualExecutable(AppKeys.Ffmpeg, exePath);
            info.PassesValidation = isValid;
            info.Installed = isValid;
            info.Supported = isValid;
            info.Version = ver;
            info.Mechanism = "FFmpeg Media Muxer (--ffmpeg-location)";
            info.DetectionStatus = isValid ? ApplicationDetectionStatus.Ready : ApplicationDetectionStatus.Invalid;
            info.StatusMessage = isValid ? $"Ready (v{ver}) · Detected via {method}" : msg;
        }
        else
        {
            info.DetectionStatus = ApplicationDetectionStatus.NotDetected;
            info.DetectionMethod = "Known Directories & PATH";
            info.StatusMessage = "FFmpeg was not detected. yt-dlp stream merging and MP3 conversion may be limited.";
        }

        return info;
    }

    private string DetermineFdmMechanism(string exePath)
    {
        string? dir = Path.GetDirectoryName(exePath);
        bool hasBridge = !string.IsNullOrEmpty(dir) && _probe.FileExists(Path.Combine(dir, "wenativehost.exe"));
        return hasBridge
            ? "FDM Native Bridge (wenativehost.exe) + Torrent/Magnet CLI"
            : "FDM Executable URI/Torrent CLI";
    }

    private (string? Path, string Method, string? Version) FindIdmExecutableWithMethod()
    {
        // 1. HKCU\Software\DownloadManager\ExePath
        var regVer = _probe.GetRegistryValue(RegistryHive.CurrentUser, @"Software\DownloadManager", "idmvers")?.Replace("Full", "").Trim();
        var exePath = _probe.GetRegistryValue(RegistryHive.CurrentUser, @"Software\DownloadManager", "ExePath");
        if (_probe.FileExists(exePath))
            return (exePath, "Registry (HKCU\\Software\\DownloadManager)", regVer);

        // 2. HKLM Software\Internet Download Manager
        var hklmPath = _probe.GetRegistryValue(RegistryHive.LocalMachine, @"SOFTWARE\Internet Download Manager", "Path")
                       ?? _probe.GetRegistryValue(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Internet Download Manager", "Path");
        if (!string.IsNullOrWhiteSpace(hklmPath))
        {
            if (_probe.FileExists(hklmPath))
                return (hklmPath, "Registry (HKLM\\Internet Download Manager)", regVer);
            string combined = Path.Combine(hklmPath, "IDMan.exe");
            if (_probe.FileExists(combined))
                return (combined, "Registry (HKLM\\Internet Download Manager)", regVer);
        }

        // 3. App Paths
        var appPath = _probe.GetRegistryValue(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\IDMan.exe", "");
        if (_probe.FileExists(appPath))
            return (appPath, "Registry (App Paths)", regVer);

        // 4. Uninstall entry
        var installLoc = _probe.GetRegistryValue(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Internet Download Manager", "InstallLocation");
        if (!string.IsNullOrWhiteSpace(installLoc))
        {
            string combined = Path.Combine(installLoc, "IDMan.exe");
            if (_probe.FileExists(combined))
                return (combined, "Registry (Uninstall)", regVer);
        }

        // 5. Known relative locations across all fixed drives
        foreach (string root in _probe.GetFixedDriveRoots())
        {
            string[] relCandidates =
            [
                Path.Combine(root, "Program Files", "Internet Download Manager", "IDMan.exe"),
                Path.Combine(root, "Program Files (x86)", "Internet Download Manager", "IDMan.exe"),
                Path.Combine(root, "Program_Files", "Internet Download Manager", "IDMan.exe"),
                Path.Combine(root, "Programs", "Internet Download Manager", "IDMan.exe")
            ];
            foreach (var candidate in relCandidates)
            {
                if (_probe.FileExists(candidate))
                    return (candidate, $"Known Directory ({root})", regVer);
            }
        }

        return (null, "Not Found", null);
    }

    private (string? Path, string Method, string? Version) FindFdmExecutableWithMethod()
    {
        // 1. Uninstall registry
        string[] uninstallKeys =
        [
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Free Download Manager",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Free Download Manager",
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\FreeDownloadManager"
        ];

        foreach (var key in uninstallKeys)
        {
            string? regVer = _probe.GetRegistryValue(RegistryHive.LocalMachine, key, "DisplayVersion")
                             ?? _probe.GetRegistryValue(RegistryHive.CurrentUser, key, "DisplayVersion");

            string? installLoc = _probe.GetRegistryValue(RegistryHive.LocalMachine, key, "InstallLocation")
                                 ?? _probe.GetRegistryValue(RegistryHive.CurrentUser, key, "InstallLocation");
            if (!string.IsNullOrWhiteSpace(installLoc))
            {
                string combined = Path.Combine(installLoc, "fdm.exe");
                if (_probe.FileExists(combined))
                    return (combined, "Registry (Uninstall)", regVer?.Trim());
            }

            string? uninstallStr = _probe.GetRegistryValue(RegistryHive.LocalMachine, key, "UninstallString")
                                   ?? _probe.GetRegistryValue(RegistryHive.CurrentUser, key, "UninstallString");
            if (!string.IsNullOrWhiteSpace(uninstallStr))
            {
                string? dir = Path.GetDirectoryName(uninstallStr.Trim('"'));
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    string combined = Path.Combine(dir, "fdm.exe");
                    if (_probe.FileExists(combined))
                        return (combined, "Registry (UninstallString)", regVer?.Trim());
                }
            }
        }

        // 2. Classes registration (FreeDownloadManager.Assoc or fdm protocol)
        string? classCmd = _probe.GetRegistryValue(RegistryHive.LocalMachine, @"SOFTWARE\Classes\FreeDownloadManager.Assoc\shell\open\command", "")
                           ?? _probe.GetRegistryValue(RegistryHive.CurrentUser, @"Software\Classes\fdm\shell\open\command", "");
        string? parsedFromCmd = ExtractExecutableFromCommandTemplate(classCmd);
        if (!string.IsNullOrEmpty(parsedFromCmd) && _probe.FileExists(parsedFromCmd))
            return (parsedFromCmd, "Registry (File/URI Association)", null);

        // 3. Known relative directories across fixed drives & user profile
        var candidates = new List<string>
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Free Download Manager", "fdm.exe")
        };

        foreach (string root in _probe.GetFixedDriveRoots())
        {
            candidates.Add(Path.Combine(root, "Program Files", "Softdeluxe", "Free Download Manager", "fdm.exe"));
            candidates.Add(Path.Combine(root, "Program Files", "FreeDownloadManager.ORG", "Free Download Manager", "fdm.exe"));
            candidates.Add(Path.Combine(root, "Program Files (x86)", "Softdeluxe", "Free Download Manager", "fdm.exe"));
            candidates.Add(Path.Combine(root, "Program_Files", "Free Download Manager", "fdm.exe"));
            candidates.Add(Path.Combine(root, "Programs", "Free Download Manager", "fdm.exe"));
        }

        foreach (var candidate in candidates)
        {
            if (_probe.FileExists(candidate))
                return (candidate, "Known Directory", null);
        }

        return (null, "Not Found", null);
    }

    private (string? Path, string Method) FindYtDlpExecutableWithMethod(bool scanPath)
    {
        var candidates = new List<(string Path, string Method)>
        {
            (Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Links", "yt-dlp.exe"), "WinGet Links"),
            (Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "yt-dlp", "yt-dlp.exe"), "User LocalAppData"),
            (Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "yt-dlp", "yt-dlp.exe"), "Program Files")
        };

        foreach (string root in _probe.GetFixedDriveRoots())
        {
            candidates.Add((Path.Combine(root, "Ghost Toolbox", "wget", "Youtube-DLP", "yt-dlp.exe"), "Ghost Toolbox"));
            candidates.Add((Path.Combine(root, "Ghost Toolbox", "wget", "Ghost_Youtube-DLP", "yt-dlp.exe"), "Ghost Toolbox"));
            candidates.Add((Path.Combine(root, "Tools", "yt-dlp", "yt-dlp.exe"), $"Tools ({root})"));
            candidates.Add((Path.Combine(root, "yt-dlp", "yt-dlp.exe"), $"Root ({root})"));
        }

        foreach (var (candidate, method) in candidates)
        {
            if (_probe.FileExists(candidate))
                return (candidate, method);
        }

        if (scanPath)
        {
            string? fromPath = FindInPath("yt-dlp.exe");
            if (!string.IsNullOrEmpty(fromPath))
                return (fromPath, "PATH Environment");
        }

        return (null, "Not Found");
    }

    private (string? Path, string Method) FindFfmpegExecutableWithMethod(bool scanPath, string? extraYtDlpDir)
    {
        var candidates = new List<(string Path, string Method)>();

        if (!string.IsNullOrWhiteSpace(extraYtDlpDir))
        {
            candidates.Add((Path.Combine(extraYtDlpDir, "ffmpeg.exe"), "yt-dlp Sibling Directory"));
        }

        candidates.Add((Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Links", "ffmpeg.exe"), "WinGet Links"));
        candidates.Add((Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "ffmpeg", "bin", "ffmpeg.exe"), "Program Files"));

        foreach (string root in _probe.GetFixedDriveRoots())
        {
            candidates.Add((Path.Combine(root, "Ghost Toolbox", "wget", "Youtube-DLP", "ffmpeg.exe"), "Ghost Toolbox"));
            candidates.Add((Path.Combine(root, "ffmpeg", "bin", "ffmpeg.exe"), $"FFmpeg ({root})"));
            candidates.Add((Path.Combine(root, "Tools", "ffmpeg", "bin", "ffmpeg.exe"), $"Tools ({root})"));
        }

        foreach (var (candidate, method) in candidates)
        {
            if (_probe.FileExists(candidate))
                return (candidate, method);
        }

        if (scanPath)
        {
            string? fromPath = FindInPath("ffmpeg.exe");
            if (!string.IsNullOrEmpty(fromPath))
                return (fromPath, "PATH Environment");
        }

        return (null, "Not Found");
    }

    private string? FindInPath(string exeName)
    {
        string? pathEnv = _probe.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathEnv)) return null;

        foreach (string segment in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                string candidate = Path.Combine(segment.Trim().Trim('"'), exeName);
                if (_probe.FileExists(candidate))
                    return candidate;
            }
            catch { }
        }

        return null;
    }

    private static string? ExtractExecutableFromCommandTemplate(string? command)
    {
        if (string.IsNullOrWhiteSpace(command)) return null;
        string trimmed = command.Trim();
        if (trimmed.StartsWith('"'))
        {
            int endQuote = trimmed.IndexOf('"', 1);
            if (endQuote > 1)
                return trimmed[1..endQuote];
        }

        int space = trimmed.IndexOf(' ');
        return space > 0 ? trimmed[..space] : trimmed;
    }

    private static string? ParseFfmpegVersion(string output)
    {
        const string prefix = "ffmpeg version ";
        int idx = output.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return null;

        string rest = output[(idx + prefix.Length)..].TrimStart();
        int end = rest.IndexOfAny([' ', '\r', '\n']);
        return end > 0 ? rest[..end] : rest;
    }
}
