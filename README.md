# RFL Download Selector

**Developed by RADIANFORGELABS — RFL Studios**  
**License:** GNU General Public License v3.0 only (`GPL-3.0-only`)

**RFL Download Selector** is a Windows desktop application, Chrome Native Messaging host, and Manifest V3 browser extension that connects Google Chrome to your installed external download managers so downloads are routed cleanly without manual URL copying.

> **Product Distinction:** *RFL Download Selector* routes browser downloads between existing external download applications (FDM, IDM, yt-dlp, Chrome). It is an independent **RFL Studios** product and is separate from *RFL Downloader*.

---

## 1. Main Features

- **Windows 11 Fluent Desktop Application (`RFL.DownloadSelector.exe`)**
  - Clean Blue & White light theme, Blue & Dark theme, and Windows System theme sync.
  - Sections for **Dashboard**, **Applications**, **Browser Integration**, **Download Preferences**, **Activity & Diagnostics**, **Settings**, and **About**.
- **Automatic & Manual Application Detection**
  - Detects **Free Download Manager (FDM)**, **Internet Download Manager (IDM)**, **yt-dlp**, and **FFmpeg** via Windows Registry, known installation folders across fixed drives, and `PATH` lookup.
  - Supports browsing to custom `.exe` paths, inspecting Windows PE (`MZ`/`PE`) and version metadata, running live integration tests, rescanning, and clearing overrides.
- **Centralized Download Router & Mandatory Policies**
  - **Normal Downloads**: Route automatically to your preferred downloader or prompt via the RFL Selector window, with optional Chrome fallback.
  - **Torrent & Magnet Links**: `.torrent` files, `application/x-bittorrent` responses, and `magnet:` URIs route **exclusively to Free Download Manager (FDM)** — never IDM, never silent Chrome fallback.
  - **Video & Media URLs**: Routed to **yt-dlp** with automatic `--ffmpeg-location` wiring when FFmpeg is present, including a native interactive WPF progress window.
- **Browser Extension & Conflict Guard**
  - Manifest V3 extension with pre-download link interception, Downloads API interception, toolbar popup, live yt-dlp downloader, and Chrome diagnostics.
  - Detects competing **Free Download Manager** and **IDM Integration Module** Chrome extensions non-destructively and guides the user to disable them in `chrome://extensions`.
- **Security & Local Privacy**
  - Zero telemetry and zero cloud URL uploads.
  - Structured process creation (`ArgumentList`, zero `cmd.exe` concatenation), exact Native Messaging origin locking, and automatic redaction of URL tokens, credentials, and query parameters in activity history and logs.

---

## 2. Supported External Integrations

| Component | Role | Status |
|---|---|---|
| **Free Download Manager (FDM)** | Optional HTTP/HTTPS downloader; **Required** for `.torrent` & `magnet:` | Detected via Registry/paths; HTTP bridge + `fdm.exe "%1"` URI/torrent handoff |
| **Internet Download Manager (IDM)** | Optional HTTP/HTTPS downloader | Official Tonec COM (`ICIDMLinkTransmitter`) + CLI `/d` `/f` `/p` |
| **yt-dlp** | Optional video & supported site downloader | Structured `ArgumentList` execution + metadata preview (`--dump-single-json`) |
| **FFmpeg** | Optional media-processing dependency | Auto-passed via `--ffmpeg-location` for stream muxing and MP3/M4A extraction |
| **Google Chrome** | Built-in browser download fallback | Preserved safely for normal downloads |

*External applications remain independently installed and licensed. None are bundled in RFL packages.*

---

## 3. System Requirements

- **OS**: Windows 11 or Windows 10 (64-bit)
- **Runtime**: .NET 8 Desktop Runtime (`Microsoft.WindowsDesktop.App 8.0.x`)
- **Browser**: Google Chrome (Manifest V3)
- **Build from source**: .NET 8+ SDK & Node.js (for JS validation)

---

## 4. Installation Instructions

### Windows Package / Source Setup
1. Build or obtain the release package (`dist/app/` via `.\scripts\build.ps1`), or run the installer:
   ```powershell
   Set-ExecutionPolicy -Scope Process Bypass
   .\installer\Install-RFLDownloadSelector.ps1
   ```
   Existing user preferences under `%LOCALAPPDATA%\RADIANFORGELABS\RFLDownloadSelector` are preserved across upgrades.
2. See [docs/INSTALLATION.md](docs/INSTALLATION.md) for Inno Setup compilation (`installer/RFLDownloadSelector.iss`) and details.

### Chrome Extension Setup
- **Development (Unpacked)**:
  1. Open `chrome://extensions/` and enable **Developer mode**.
  2. Click **Load unpacked** and select `extension/`.
  3. Copy the 32-character Extension ID.
  4. In the RFL desktop app → **Browser Integration**, select **Development**, paste the ID, click **Register / Repair Native Host**, and click **Test Connection**.
- **Production (Chrome Web Store)**:
  - Install from the official listing when published, switch Channel to **Production**, enter the Store Extension ID, and register the Native Host. Development and production IDs are strictly separated.

---

## 5. How Application Detection, Torrents & Video Routing Work

- **Application Detection (`ApplicationDetector`)**: Inspects saved manual overrides first, then checks Windows Uninstall keys, `App Paths`, vendor registry keys, URI class registrations, known directories across fixed drives (`C:`, `D:`, `E:`, etc.), and `PATH`. Manually selected files are validated for valid Windows PE signatures and executable identity before saving.
- **Torrent & Magnet Rule**: Clicking a `.torrent` download or `magnet:` URI routes strictly to **FDM**. If FDM is missing, RFL displays a clear explanation, links to `https://www.freedownloadmanager.org/download.htm`, and allows retry after installation without silently falling back to Chrome or IDM.
- **Video Downloading**: Uses `yt-dlp` via `ProcessStartInfo.ArgumentList` with `--no-exec --`. If FFmpeg is missing, RFL informs you which high-resolution merging or audio conversion options are unavailable without blocking normal downloads.

---

## 6. Privacy & Limitations

- All routing decisions and logs stay strictly on your local Windows machine.
- URL query parameters (presigned download tokens, SAS signatures, session secrets) and credentials are redacted before persistence in `activity.json` and `logs/`.
- **Known Limitations**: Certain protected, authenticated, DRM-gated, or dynamic in-memory (`blob:`/`data:`) download flows cannot be intercepted externally by browser extensions. RFL preserves Chrome's normal download handling in those cases.

---

## 7. Troubleshooting

Refer to [docs/TROUBLESHOOTING.md](docs/TROUBLESHOOTING.md) for Native Messaging errors, FDM/IDM Chrome extension conflict resolution, and FFmpeg notes.

---

## 8. Licensing & Third-Party Acknowledgments

- Original RFL Download Selector source code is licensed under **GNU General Public License v3.0 only (`GPL-3.0-only`)**. See [LICENSE](LICENSE) and [COPYRIGHT](COPYRIGHT).
- External dependencies and third-party notices are documented in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) and [docs/LICENSES.md](docs/LICENSES.md).

---

## 9. Contributing & Development

See [CONTRIBUTING.md](CONTRIBUTING.md), [SECURITY.md](SECURITY.md), and [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).

```powershell
dotnet build RFL.DownloadSelector.sln -c Release
dotnet test RFL.DownloadSelector.sln -c Release
```
