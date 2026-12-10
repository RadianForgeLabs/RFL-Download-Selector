# ==============================================================================
# RFL Download Selector - Windows Native Messaging Host Registration Script
# RADIANFORGELABS / RFL Studios - GPL-3.0-only
# ==============================================================================

param(
    [Parameter(Mandatory = $false)]
    [string]$ExtensionId = "",

    [Parameter(Mandatory = $false)]
    [ValidateSet("Development", "Production")]
    [string]$Channel = "Development"
)

$ErrorActionPreference = "Stop"

$hostName = "com.rfl.download_selector"
$projectDir = $PSScriptRoot
$project = Join-Path $projectDir "RFL.DownloadSelector.Host.csproj"
$publishDir = Join-Path $projectDir "publish"
$manifestPath = Join-Path $projectDir "$hostName.json"

Write-Host ""
Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host "   RFL Download Selector -- Native Messaging Host Setup   " -ForegroundColor Cyan
Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host ""

# Step 1: Check .NET SDK
Write-Host "[1/5] Checking .NET SDK installation..." -ForegroundColor Yellow
try {
    $dotnetVer = & dotnet --version
    Write-Host "      Found .NET SDK version: $dotnetVer" -ForegroundColor Green
} catch {
    throw ".NET SDK is not installed or not in PATH. Please install .NET 8 SDK or newer from https://dotnet.microsoft.com/download"
}

# Step 2: Build and publish companion host executable
Write-Host "[2/5] Building and publishing companion host..." -ForegroundColor Yellow
& dotnet publish $project -c Release -r win-x64 --self-contained false -o $publishDir
if ($LASTEXITCODE -ne 0) {
    throw "Failed to publish RFL.DownloadSelector.Host."
}

$hostExe = Join-Path $publishDir "RFL.DownloadSelector.Host.exe"
if (!(Test-Path $hostExe)) {
    throw "Published host executable not found: $hostExe"
}
Write-Host "      Published host executable: $hostExe" -ForegroundColor Green

# Step 3: Validate Extension ID
Write-Host "[3/5] Verifying Chrome Extension ID ($Channel channel)..." -ForegroundColor Yellow
if ([string]::IsNullOrWhiteSpace($ExtensionId)) {
    Write-Host "      1. Open Google Chrome and go to: chrome://extensions" -ForegroundColor Gray
    Write-Host "      2. Enable Developer mode (or install the published listing)" -ForegroundColor Gray
    Write-Host "      3. Copy the 32-character Extension ID for RFL Download Selector" -ForegroundColor Gray
    Write-Host ""
    $ExtensionId = Read-Host "Paste the 32-character Chrome Extension ID"
}

$ExtensionId = $ExtensionId.Trim().ToLowerInvariant()
if ($ExtensionId -notmatch '^[a-p]{32}$') {
    throw "Invalid Chrome Extension ID: '$ExtensionId'. Must be exactly 32 lowercase characters between 'a' and 'p'."
}

# Step 4: Generate Native Messaging manifest (strict single origin, no wildcards)
Write-Host "[4/5] Writing Native Messaging manifest JSON..." -ForegroundColor Yellow
$manifest = [ordered]@{
    name            = $hostName
    description     = "RFL Download Selector Windows Native Messaging Host (RadianForgeLabs / RFL Studios)"
    path            = $hostExe
    type            = "stdio"
    allowed_origins = @("chrome-extension://$ExtensionId/")
} | ConvertTo-Json -Depth 4

[System.IO.File]::WriteAllText($manifestPath, $manifest, [System.Text.UTF8Encoding]::new($false))
Write-Host "      Manifest written: $manifestPath" -ForegroundColor Green

# Step 5: Register host in Windows Registry for Google Chrome & Microsoft Edge (HKCU)
Write-Host "[5/5] Registering host in Windows Registry (HKCU Chrome & Edge)..." -ForegroundColor Yellow
foreach ($registryKey in @(
    "HKCU:\Software\Google\Chrome\NativeMessagingHosts\$hostName",
    "HKCU:\Software\Microsoft\Edge\NativeMessagingHosts\$hostName"
)) {
    if (!(Test-Path $registryKey)) {
        New-Item -Path $registryKey -Force | Out-Null
    }
    Set-Item -Path $registryKey -Value $manifestPath
    Write-Host "      Registry key created: $registryKey -> $manifestPath" -ForegroundColor Green
}

Write-Host ""
Write-Host "Setup complete ($Channel channel): chrome-extension://$ExtensionId/" -ForegroundColor Green
Write-Host ""
