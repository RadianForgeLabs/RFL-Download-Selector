# Development & Release Guide — RFL Download Selector

## Repository Layout

```text
RFL-Download-Selector/
├── extension/                       # Chrome Manifest V3 extension
│   ├── icons/                       # 16, 32, 48, 128 px PNG icons
│   ├── manifest.json
│   ├── service-worker.js
│   ├── content.js
│   ├── chooser.html / chooser.js
│   ├── popup.html / popup.js
│   ├── diagnostics.html / diagnostics.js
│   └── styles.css
├── src/
│   ├── RFL.DownloadSelector.Core/   # Shared domain models, detectors, router, security
│   └── RFL.DownloadSelector.App/    # Windows 11 WPF Fluent desktop application
├── native-host/                     # Chrome Native Messaging stdio host executable
├── tests/
│   └── RFL.DownloadSelector.Tests/  # xUnit unit, router, conflict, security tests
├── installer/                       # Inno Setup (.iss) & PowerShell installer/uninstaller
├── scripts/                         # Build and portable release packaging scripts
└── docs/                            # Technical documentation
```

## Building from Source

Requires **.NET 8+ SDK** and **Node.js** (for JS syntax validation).

```powershell
# Build entire solution in Release mode
dotnet build RFL.DownloadSelector.sln -c Release

# Run full automated test suite
dotnet test RFL.DownloadSelector.sln -c Release

# Run unified publish & portable bundle script
.\scripts\build.ps1
```

## Validating the Chrome Extension

```powershell
node -c extension/service-worker.js
node -c extension/content.js
node -c extension/chooser.js
node -c extension/popup.js
node -c extension/diagnostics.js
node -e "JSON.parse(require('fs').readFileSync('extension/manifest.json', 'utf8'));"
```

## Releasing & Code Signing

1. Run `.\scripts\build.ps1` to publish `RFL.DownloadSelector.exe` and `RFL.DownloadSelector.Host.exe` into `dist\app\`.
2. If Inno Setup 6 (`ISCC.exe`) is installed, compile `installer\RFLDownloadSelector.iss`.
3. Follow `installer\SIGNING.md` to Authenticode sign the executables and installer when a trusted code-signing certificate is available.
4. Never commit private certificates (`.pfx`), local extension ID overrides (`com.rfl.download_selector.json`), or build outputs (`bin/`, `obj/`, `dist/`).
