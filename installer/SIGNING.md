# Code Signing Documentation — RFL Download Selector

Unsigned development and CI builds are **not** digitally signed. Never represent an unsigned executable or installer as signed.

## Requirements for Signed Public Releases

Before distributing signed binaries (`RFL.DownloadSelector.exe`, `RFL.DownloadSelector.Host.exe`, and `RFLDownloadSelector-Setup-*.exe`), obtain an Authenticode Code Signing certificate (OV or EV) from a trusted Windows Certificate Authority.

## Signing Steps (Windows SDK `signtool.exe`)

1. Publish binaries cleanly:
   ```powershell
   .\scripts\build.ps1 -SkipInstaller
   ```
2. Sign the executables before building the installer:
   ```powershell
   signtool sign /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 /sha1 <CERT_THUMBPRINT> `
     "dist\app\RFL.DownloadSelector.exe" `
     "dist\app\RFL.DownloadSelector.Host.exe"
   ```
3. Compile the Inno Setup installer:
   ```powershell
   "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" installer\RFLDownloadSelector.iss
   ```
4. Sign the generated installer executable:
   ```powershell
   signtool sign /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 /sha1 <CERT_THUMBPRINT> `
     "dist\installer\RFLDownloadSelector-Setup-1.0.0-win-x64.exe"
   ```
5. Verify signatures:
   ```powershell
   signtool verify /pa "dist\installer\RFLDownloadSelector-Setup-1.0.0-win-x64.exe"
   ```
