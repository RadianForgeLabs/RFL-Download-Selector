# Architecture — RFL Download Selector

**RADIANFORGELABS / RFL Studios** · License: `GPL-3.0-only`

## 1. System Components

```text
+-----------------------------------------------------------------------------+
|                        Google Chrome (Manifest V3)                          |
|  content.js (clicks, magnet, YT) -> service-worker.js -> chooser / popup   |
+-------------------------------------+---------------------------------------+
                                      | Chrome Native Messaging
                                      | (4-byte LE length + UTF-8 JSON stdio)
                                      v
+-----------------------------------------------------------------------------+
|                   Native Host (RFL.DownloadSelector.Host)                   |
|                 Dispatch: health, detect, route, download,                  |
|            get_settings, check_conflicts, ytdlp_info, launch_app            |
+-------------------------------------+---------------------------------------+
                                      | References shared Core
                                      v
+-----------------------------------------------------------------------------+
|                    Shared Core (RFL.DownloadSelector.Core)                  |
|                                                                             |
|  - ApplicationDetector  (Registry, Known Paths, PATH, PE header & CLI check)|
|  - UrlClassifier        (Normal, Torrent, Magnet, VideoMedia, Unsupported)  |
|  - DownloadRouter       (Torrent->FDM Mandatory, Video->yt-dlp, Normal)     |
|  - SecurityValidator    (URL validation, Filename sanitize, Log Redaction)  |
|  - ChromeIntegrationSvc (Native Host Registry, Dev/Prod IDs, Conflict Guard)|
|  - SettingsService      (%LOCALAPPDATA%\RADIANFORGELABS\RFLDownloadSelector)|
|  - ActivityLogService   (Sanitized activity.json + rotating logs)           |
|  - Adapters: FdmAdapter, IdmAdapter, YtDlpAdapter, ChromeDownloadAdapter    |
+-------------------------------------+---------------------------------------+
                                      ^
                                      | Shared Core + Launches UI
+-----------------------------------------------------------------------------+
|               Windows 11 Fluent App (RFL.DownloadSelector.exe)              |
|  Dashboard, Applications, Browser Integration, Preferences, Activity,       |
|  Settings (Light/Dark), About, Interactive yt-dlp Progress Window           |
+-----------------------------------------------------------------------------+
```

## 2. Mandatory Routing Rules

1. **Torrents & Magnets (`magnet:`, `.torrent`, `application/x-bittorrent`)**:
   - Routed **exclusively** to **Free Download Manager (FDM)** via `FdmAdapter` (`fdm.exe "%1"` using structured `ArgumentList`).
   - Never routed to IDM; never silently falls back to Chrome.
   - If FDM is unavailable, returns explicit guidance with `https://www.freedownloadmanager.org/download.htm` and retry option.
2. **Video & Media URLs**:
   - Classified by `UrlClassifier` and routed to `yt-dlp` via `YtDlpAdapter` using `ArgumentList` + `--no-exec --`.
   - Passes `--ffmpeg-location` automatically when FFmpeg is detected and valid.
3. **Normal File Downloads**:
   - Respects user preferences (`AskEveryTime`, `FDM`, `IDM`, or `Chrome`).
   - Falls back cleanly to Chrome only when permitted by policy and requested for normal downloads.

## 3. Native Messaging Protocol (v2)

- Transport: Chrome length-prefixed JSON on stdin/stdout (`NativeMessageProtocol`), max 1 MB.
- Diagnostics go exclusively to `stderr` and `%LOCALAPPDATA%\RADIANFORGELABS\RFLDownloadSelector\logs\`.
- Supported actions: `health`, `detect`, `get_settings`, `check_conflicts`, `route`, `download`, `ytdlp_info`, `log_chrome_fallback`, `launch_app`.
