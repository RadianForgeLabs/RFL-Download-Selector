# Contributing to RFL Download Selector

Thank you for helping improve **RFL Download Selector** (`RADIANFORGELABS — RFL Studios`).

## Contribution Principles

1. **Respect Product Boundaries**
   - RFL Download Selector routes browser downloads to user-installed tools. Keep its identity separate from RFL Downloader.
   - Never bundle proprietary binaries (`IDMan.exe`, `fdm.exe`, etc.) or redistribute third-party executables without verified permission.
   - Never bypass security controls, DRM, paywalls, authentication gates, or browser extension protections.

2. **Code Quality & Security Standards**
   - Follow existing project architecture: shared business logic goes in `src/RFL.DownloadSelector.Core`, WPF UI in `src/RFL.DownloadSelector.App`, stdio protocol in `native-host`, and MV3 scripts in `extension`.
   - Always include the SPDX header on new original `.cs` and `.js` files:
     ```text
     SPDX-License-Identifier: GPL-3.0-only
     Copyright (c) 2026 RADIANFORGELABS / RFL Studios
     ```
   - Never use shell command concatenation (`cmd.exe /c ...`). Always pass arguments through `ProcessStartInfo.ArgumentList`.
   - All Native Messaging logs must write exclusively to `stderr` or file logs — never `stdout`.

3. **Before Submitting a Change**
   - Build all projects:
     ```powershell
     dotnet build RFL.DownloadSelector.sln -c Release
     ```
   - Run the full test suite:
     ```powershell
     dotnet test RFL.DownloadSelector.sln -c Release
     ```
   - Validate extension JavaScript syntax (`node -c extension/*.js`) and `extension/manifest.json`.
   - Add unit/security/routing tests for new behavior.

## Licensing

By contributing original code to this repository, you agree that your contributions will be licensed under the **GNU General Public License v3.0 only (`GPL-3.0-only`)**.
