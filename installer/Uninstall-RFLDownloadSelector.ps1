# ==============================================================================
# RFL Download Selector - Windows Uninstaller Script
# RADIANFORGELABS / RFL Studios - GPL-3.0-only
# Removes ONLY RFL-owned files, shortcuts, and RFL registry entries.
# Never modifies FDM, IDM, Chrome, or unrelated extensions.
# ==============================================================================

param(
    [string]$InstallDir = "$env:LOCALAPPDATA\Programs\RFL Download Selector",
    [switch]$RemoveUserData
)

$ErrorActionPreference = "SilentlyContinue"

Write-Host "Uninstalling RFL Download Selector..." -ForegroundColor Yellow

# 1. Remove RFL Native Messaging Registry entries (Chrome & Microsoft Edge)
foreach ($nmKey in @(
    "HKCU:\Software\Google\Chrome\NativeMessagingHosts\com.rfl.download_selector",
    "HKCU:\Software\Microsoft\Edge\NativeMessagingHosts\com.rfl.download_selector"
)) {
    if (Test-Path $nmKey) {
        Remove-Item -Path $nmKey -Recurse -Force
        Write-Host "Removed Native Messaging host key: $nmKey" -ForegroundColor Green
    }
}

# 2. Remove RFL Startup Run value if present
$runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
if (Test-Path $runKey) {
    Remove-ItemProperty -Path $runKey -Name "RFLDownloadSelector" -ErrorAction SilentlyContinue
}

# 3. Remove RFL Add/Remove Programs Uninstall Entry
$uninstallKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\RFLDownloadSelector"
if (Test-Path $uninstallKey) {
    Remove-Item -Path $uninstallKey -Recurse -Force
}

# 4. Remove RFL Start Menu and Desktop shortcuts
$startMenuDir = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\RFL Download Selector"
if (Test-Path $startMenuDir) {
    Remove-Item -Path $startMenuDir -Recurse -Force
}
$desktopShortcut = Join-Path ([Environment]::GetFolderPath("Desktop")) "RFL Download Selector.lnk"
if (Test-Path $desktopShortcut) {
    Remove-Item -Path $desktopShortcut -Force
}

# 5. Remove RFL installed application directory
if (Test-Path $InstallDir) {
    Remove-Item -Path $InstallDir -Recurse -Force
    Write-Host "Removed installed RFL directory: $InstallDir" -ForegroundColor Green
}

# 6. User settings & logs preserved unless explicitly requested
$userDataDir = Join-Path $env:LOCALAPPDATA "RADIANFORGELABS\RFLDownloadSelector"
if ($RemoveUserData -and (Test-Path $userDataDir)) {
    Remove-Item -Path $userDataDir -Recurse -Force
    Write-Host "Removed user configuration and logs at user request." -ForegroundColor Green
} elseif (Test-Path $userDataDir) {
    Write-Host "Preserved user preferences at: $userDataDir (pass -RemoveUserData to delete)." -ForegroundColor Gray
}

Write-Host "RFL Download Selector uninstallation complete." -ForegroundColor Green
