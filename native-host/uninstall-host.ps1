# ==============================================================================
# RFL Download Selector - Windows Native Messaging Host Uninstallation Script
# RADIANFORGELABS / RFL Studios - GPL-3.0-only
# ==============================================================================

$ErrorActionPreference = "SilentlyContinue"

$hostName = "com.rfl.download_selector"
$registryKey = "HKCU:\Software\Google\Chrome\NativeMessagingHosts\$hostName"

Write-Host "Removing RFL Native Messaging registration for $hostName..." -ForegroundColor Yellow
if (Test-Path $registryKey) {
    Remove-Item -Path $registryKey -Recurse -Force
    Write-Host "Removed registry key: $registryKey" -ForegroundColor Green
} else {
    Write-Host "Registry key not present." -ForegroundColor Gray
}

$manifestPath = Join-Path $PSScriptRoot "$hostName.json"
if (Test-Path $manifestPath) {
    Remove-Item -Path $manifestPath -Force
    Write-Host "Removed manifest file: $manifestPath" -ForegroundColor Green
}

Write-Host "RFL Download Selector Native Messaging registration uninstalled cleanly." -ForegroundColor Green
