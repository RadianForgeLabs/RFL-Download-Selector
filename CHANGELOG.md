# Changelog

All notable changes to **RFL Download Selector** (`RADIANFORGELABS — RFL Studios`) are documented here.

## [1.0.0] - 2026-12-07

### Added
- **Shared Core Library (`RFL.DownloadSelector.Core`)**:
  - `ApplicationDetector` detecting **FDM**, **IDM**, **yt-dlp**, and **FFmpeg** via Windows Registry, known installation paths across fixed drives, `PATH`, and PE/binary identity validation.
  - Manual executable browsing, PE header & binary validation, test integration, rescan, and clear override support.
  - Centralized `DownloadRouter` & `UrlClassifier` enforcing mandatory **Torrent / Magnet -> FDM Exclusive** routing, normal download preferences, yt-dlp video routing, Chrome fallback, and bounded duplicate deduplication.
  - `SecurityValidator` with strict URI/filename sanitization, zero shell-string execution, and URL token/query redaction in logs & activity history.
  - `ChromeIntegrationService` with Chrome detection, separate Development vs Production extension ID management, Native Host registration/repair/uninstall, live stdio health test, and non-destructive **FDM / IDM Chrome Extension Conflict Detection**.
- **Windows 11 Fluent Desktop Application (`RFL.DownloadSelector.exe`)**:
  - Complete WPF interface with Light (Blue & White), Dark (Blue & Dark), and Windows System themes.
  - Pages: Dashboard, Applications, Browser Integration, Download Preferences, Activity & Diagnostics, Settings, About (with GPL v3 License Viewer and Third-Party Notices Viewer), plus Native Interactive `yt-dlp` Progress Window.
- **Installer & Packaging**:
  - Automated build/publish scripts (`scripts/build.ps1`), Windows installer/uninstaller PowerShell scripts preserving user config, and Inno Setup script (`installer/RFLDownloadSelector.iss`).
- **Licensing & Documentation**:
  - Official `GPL-3.0-only` `LICENSE`, `COPYRIGHT`, `THIRD-PARTY-NOTICES.md`, `SECURITY.md`, `CONTRIBUTING.md`, `CODE_OF_CONDUCT.md`, comprehensive `README.md`, and `docs/*.md`.
- **Automated Test Suite & CI**:
  - Expanded xUnit tests covering ApplicationDetector, DownloadRouter, Chrome Integration & Conflicts, Security & Log Redaction, Protocol framing, and Host end-to-end dispatch, plus GitHub Actions workflow (`.github/workflows/ci.yml`).

### Fixed
- Eliminated `cmd.exe /c` shell command interpolation in `YtDlpAdapter` — replaced cleanly with structured `ProcessStartInfo.ArgumentList` + `--no-exec --`.
- Eliminated modification of third-party FDM `org.freedownloadmanager.fdm5.cnh.json` manifest from host install script and removed extension `connectNative` bypass in `service-worker.js`.
- Prevented `.torrent` and `magnet:` links from ever reaching IDM or silently falling back to Chrome.

## [0.3.0] - 2026-11-17
- Integrated `yt-dlp` and `ffmpeg` detection from Ghost Toolbox and added interactive YouTube link support in the Chrome extension.
- Added MV3 service worker wake-up interception fix, `onDeterminingFilename` `Invalid downloadId` fix, URL encoding normalization, and `chrome://extensions` error fixes.

## [0.2.0] - 2026-11-16
- Initial C# .NET 8 Native Messaging Host (`com.rfl.download_selector`) with IDM COM/CLI handoff, FDM `wenativehost.exe` IPC bridge, MV3 Chrome extension chooser, popup, and diagnostics.
