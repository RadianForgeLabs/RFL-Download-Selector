# Installation Guide — RFL Download Selector

## 1. Prerequisites

- **Windows 11** or **Windows 10 (64-bit)**
- **.NET 8 Desktop Runtime** (`Microsoft.WindowsDesktop.App 8.0.x`)
- **Google Chrome**
- Optional external applications (installed separately by user):
  - **Free Download Manager (FDM)** — required if downloading `.torrent` files or `magnet:` links.
  - **Internet Download Manager (IDM)**
  - **yt-dlp** and **FFmpeg** (for video/media downloads and format muxing).

## 2. Installing via Windows Installer / Scripts

### Option A: PowerShell Installer (Recommended from release package or source)
Run PowerShell in the project root:
```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\installer\Install-RFLDownloadSelector.ps1
```
This installs `RFL.DownloadSelector.exe`, `RFL.DownloadSelector.Host.exe`, the unpacked Chrome extension files, Start Menu shortcut, and Windows Add/Remove Programs registration while **preserving existing user settings** under `%LOCALAPPDATA%\RADIANFORGELABS\RFLDownloadSelector`.

### Option B: Inno Setup Compiled Installer (`RFLDownloadSelectorSetup.exe`)
If compiled using Inno Setup 6 (`installer\RFLDownloadSelector.iss`), double-click the setup executable and follow the wizard.

## 3. Chrome Extension Installation

### Development (Unpacked Build)
1. Open Chrome and go to `chrome://extensions/`.
2. Enable **Developer mode** (top right).
3. Click **Load unpacked** and select the installed `extension/` directory (or `<repo>/extension/`).
4. Copy the 32-character Extension ID from the extension card.
5. Open the **RFL Download Selector** desktop app → **Browser Integration**:
   - Select **Development (Load Unpacked)** channel.
   - Paste the 32-character Extension ID.
   - Click **Register / Repair Native Host** and then **Test Connection**.

### Production (Chrome Web Store)
1. When published to Chrome Web Store, install **RFL Download Selector** directly from Chrome Web Store.
2. Open the RFL desktop app → **Browser Integration**, select **Production**, enter the Store Extension ID, and click **Register / Repair Native Host**.

## 4. Resolving Competing Chrome Extensions
If you previously installed **Free Download Manager** or **IDM Integration Module** extensions in Chrome:
1. Open RFL desktop app → **Browser Integration** → **FDM & IDM Chrome Extension Conflict Warnings**.
2. Click **Open chrome://extensions** and toggle those competing extensions **OFF** (keep the desktop FDM and IDM programs installed!).
3. Click **Confirm I Disabled It** / **Re-check Conflicts**.

## 5. Uninstallation
Use Windows **Settings -> Apps -> Installed Apps -> RFL Download Selector** or run:
```powershell
.\installer\Uninstall-RFLDownloadSelector.ps1
```
Only RFL-owned files, shortcuts, and registry entries are removed. User settings and logs are preserved unless `-RemoveUserData` is explicitly chosen. Third-party apps (FDM, IDM, Chrome) are never modified or uninstalled.
