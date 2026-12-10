# ==============================================================================
# RFL Download Selector - Windows Installer Script (Per-User Installation)
# RADIANFORGELABS / RFL Studios - GPL-3.0-only
# ==============================================================================

param(
    [string]$InstallDir = "$env:LOCALAPPDATA\Programs\RFL Download Selector",
    [string]$ExtensionId = "necpkebhplaolkapnohkkdmncjoegdde",
    [string]$WebStoreExtensionId = "",
    [bool]$CreateDesktopShortcut = $true,
    [switch]$SetupChromeExtension,
    [switch]$Silent
)

$ErrorActionPreference = "Stop"

function Resolve-SourcePackageDir {
    $scriptDir = $PSScriptRoot
    $repoRoot = Split-Path -Parent $scriptDir
    $distApp = Join-Path $repoRoot "dist\app"
    if (Test-Path (Join-Path $distApp "RFL.DownloadSelector.exe")) {
        return $distApp
    }
    if (Test-Path (Join-Path $scriptDir "RFL.DownloadSelector.exe")) {
        return $scriptDir
    }
    throw "Published package not found. Run '.\scripts\build.ps1' first."
}

$sourceDir = Resolve-SourcePackageDir
Write-Host ""
Write-Host "Installing RFL Download Selector v1.0.0 to: $InstallDir" -ForegroundColor Cyan

New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
Copy-Item "$sourceDir\*" $InstallDir -Recurse -Force

# Register Chrome Native Messaging Host cleanly with exact origin (never wildcard, never modifying third-party manifests)
$hostName = "com.rfl.download_selector"
$hostExe = Join-Path $InstallDir "RFL.DownloadSelector.Host.exe"
$manifestPath = Join-Path $InstallDir "$hostName.json"

if ($ExtensionId -and ($ExtensionId -match '^[a-p]{32}$')) {
    $manifest = [ordered]@{
        name            = $hostName
        description     = "RFL Download Selector Windows Native Messaging Host (RadianForgeLabs / RFL Studios)"
        path            = $hostExe
        type            = "stdio"
        allowed_origins = @("chrome-extension://$($ExtensionId.ToLowerInvariant())/")
    } | ConvertTo-Json -Depth 4
    [System.IO.File]::WriteAllText($manifestPath, $manifest, [System.Text.UTF8Encoding]::new($false))

    $nmKey = "HKCU:\Software\Google\Chrome\NativeMessagingHosts\$hostName"
    if (!(Test-Path $nmKey)) { New-Item -Path $nmKey -Force | Out-Null }
    Set-Item -Path $nmKey -Value $manifestPath

    $edgeNmKey = "HKCU:\Software\Microsoft\Edge\NativeMessagingHosts\$hostName"
    if (!(Test-Path $edgeNmKey)) { New-Item -Path $edgeNmKey -Force | Out-Null }
    Set-Item -Path $edgeNmKey -Value $manifestPath
}

# Create Start Menu & optional Desktop shortcut
$wsh = New-Object -ComObject WScript.Shell
$appExe = Join-Path $InstallDir "RFL.DownloadSelector.exe"
$startMenuDir = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\RFL Download Selector"
New-Item -ItemType Directory -Force -Path $startMenuDir | Out-Null

$sc = $wsh.CreateShortcut((Join-Path $startMenuDir "RFL Download Selector.lnk"))
$sc.TargetPath = $appExe
$sc.WorkingDirectory = $InstallDir
$sc.IconLocation = $appExe
$sc.Description = "RFL Download Selector — RadianForgeLabs / RFL Studios"
$sc.Save()

if ($CreateDesktopShortcut) {
    $dsc = $wsh.CreateShortcut((Join-Path ([Environment]::GetFolderPath("Desktop")) "RFL Download Selector.lnk"))
    $dsc.TargetPath = $appExe
    $dsc.WorkingDirectory = $InstallDir
    $dsc.IconLocation = $appExe
    $dsc.Save()
}

# Register Windows Apps & Features Uninstall Entry (HKCU)
$uninstallKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\RFLDownloadSelector"
New-Item -Path $uninstallKey -Force | Out-Null
$uninstallScript = Join-Path $InstallDir "Uninstall-RFLDownloadSelector.ps1"
Set-ItemProperty -Path $uninstallKey -Name "DisplayName" -Value "RFL Download Selector"
Set-ItemProperty -Path $uninstallKey -Name "DisplayVersion" -Value "1.0.0"
Set-ItemProperty -Path $uninstallKey -Name "Publisher" -Value "RadianForgeLabs — RFL Studios"
Set-ItemProperty -Path $uninstallKey -Name "InstallLocation" -Value $InstallDir
Set-ItemProperty -Path $uninstallKey -Name "DisplayIcon" -Value $appExe
Set-ItemProperty -Path $uninstallKey -Name "UninstallString" -Value "powershell.exe -ExecutionPolicy Bypass -File `"$uninstallScript`""
Set-ItemProperty -Path $uninstallKey -Name "NoModify" -Value 1 -Type DWord
Set-ItemProperty -Path $uninstallKey -Name "NoRepair" -Value 1 -Type DWord

Write-Host "Installation complete. Existing user settings were preserved." -ForegroundColor Green

$extDir = Join-Path $InstallDir "extension"
if ($WebStoreExtensionId -and ($WebStoreExtensionId -match '^[a-p]{32}$')) {
    $extKey = "HKCU:\Software\Google\Chrome\Extensions\$($WebStoreExtensionId.ToLowerInvariant())"
    New-Item -Path $extKey -Force | Out-Null
    Set-ItemProperty -Path $extKey -Name "update_url" -Value "https://clients2.google.com/service/update2/crx"
    Write-Host "Registered Chrome Web Store extension auto-install policy ($WebStoreExtensionId)." -ForegroundColor Cyan
} elseif (-not $Silent) {
    $openNow = $SetupChromeExtension
    if (-not $openNow) {
        $answer = Read-Host "Browser extension files (Chrome & Edge) are bundled at '$extDir'. Open extensions page & extension folder now? (Y/n)"
        $openNow = [string]::IsNullOrWhiteSpace($answer) -or $answer.Trim().ToLowerInvariant().StartsWith("y")
    }
    if ($openNow) {
        $chromeCandidates = @(
            "$env:LOCALAPPDATA\Google\Chrome\Application\chrome.exe",
            "$env:ProgramFiles\Google\Chrome\Application\chrome.exe",
            "${env:ProgramFiles(x86)}\Google\Chrome\Application\chrome.exe"
        )
        $edgeCandidates = @(
            "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe",
            "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe",
            "$env:LOCALAPPDATA\Microsoft\Edge\Application\msedge.exe"
        )
        $chromeExe = $chromeCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
        $edgeExe = $edgeCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
        if ($chromeExe) {
            Start-Process $chromeExe -ArgumentList "chrome://extensions"
        } elseif ($edgeExe) {
            Start-Process $edgeExe -ArgumentList "edge://extensions"
        }
        Start-Process "explorer.exe" -ArgumentList "`"$extDir`""
        Write-Host "In Chrome (chrome://extensions) or Microsoft Edge (edge://extensions): enable 'Developer mode', click 'Load unpacked', and select '$extDir'." -ForegroundColor Yellow
    }
}
