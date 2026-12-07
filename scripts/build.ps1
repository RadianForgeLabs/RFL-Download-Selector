# ==============================================================================
# RFL Download Selector - Unified Build & Release Packaging Script
# RADIANFORGELABS / RFL Studios - GPL-3.0-only
# ==============================================================================

param(
    [string]$Configuration = "Release",
    [switch]$SkipTests,
    [switch]$SkipInstaller
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot

try {
    Write-Host "[1/5] Building & validating solution ($Configuration)..." -ForegroundColor Cyan
    & dotnet build "RFL.DownloadSelector.sln" -c $Configuration
    if ($LASTEXITCODE -ne 0) { throw "Solution build failed." }

    if (-not $SkipTests) {
        Write-Host "[2/5] Running automated tests..." -ForegroundColor Cyan
        & dotnet test "RFL.DownloadSelector.sln" -c $Configuration --no-build
        if ($LASTEXITCODE -ne 0) { throw "Automated tests failed." }
    } else {
        Write-Host "[2/5] Skipping tests (--SkipTests specified)." -ForegroundColor Yellow
    }

    Write-Host "[3/5] Validating Chrome extension scripts & manifest..." -ForegroundColor Cyan
    if (Get-Command node -ErrorAction SilentlyContinue) {
        foreach ($js in @("extension/config.js", "extension/service-worker.js", "extension/content.js", "extension/chooser.js", "extension/popup.js", "extension/diagnostics.js")) {
            & node -c $js
            if ($LASTEXITCODE -ne 0) { throw "Syntax check failed for $js" }
        }
        & node -e "JSON.parse(require('fs').readFileSync('extension/manifest.json', 'utf8'));"
        if ($LASTEXITCODE -ne 0) { throw "manifest.json validation failed." }
    }

    $distApp = Join-Path $repoRoot "dist\app"
    $distExt = Join-Path $distApp "extension"
    if (Test-Path $distApp) { Remove-Item $distApp -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $distApp, $distExt | Out-Null

    Write-Host "[4/5] Publishing Windows App and Native Messaging Host..." -ForegroundColor Cyan
    & dotnet publish "src\RFL.DownloadSelector.App\RFL.DownloadSelector.App.csproj" -c $Configuration -r win-x64 --self-contained false -o $distApp
    if ($LASTEXITCODE -ne 0) { throw "Desktop app publish failed." }

    & dotnet publish "native-host\RFL.DownloadSelector.Host.csproj" -c $Configuration -r win-x64 --self-contained false -o $distApp
    if ($LASTEXITCODE -ne 0) { throw "Native host publish failed." }

    Copy-Item "extension\*" $distExt -Recurse -Force
    Copy-Item "LICENSE", "COPYRIGHT", "THIRD-PARTY-NOTICES.md", "README.md" $distApp -Force
    Copy-Item "installer\Install-RFLDownloadSelector.ps1", "installer\Uninstall-RFLDownloadSelector.ps1" $distApp -Force

    $zipPath = Join-Path $repoRoot "dist\RFL-Download-Selector-v1.0.0-win-x64-portable.zip"
    if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
    Compress-Archive -Path "$distApp\*" -DestinationPath $zipPath -Force
    Write-Host "      Portable package created: $zipPath" -ForegroundColor Green

    Write-Host "[5/5] Checking Inno Setup compiler..." -ForegroundColor Cyan
    $isccCmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    $iscc = if ($isccCmd) { $isccCmd.Source } else { $null }

    if (-not $iscc) {
        $regPath = ([Environment]::GetEnvironmentVariable("Path", "Machine") + ";" + [Environment]::GetEnvironmentVariable("Path", "User"))
        foreach ($dir in $regPath.Split(";", [System.StringSplitOptions]::RemoveEmptyEntries)) {
            $cand = Join-Path $dir.Trim() "ISCC.exe"
            if (Test-Path $cand) { $iscc = $cand; break }
        }
    }

    if (-not $iscc) {
        $iscc = @(
            "E:\Program_Files\Inno Setup 7\ISCC.exe",
            "E:\Program_Files\Inno Setup 6\ISCC.exe",
            "${env:ProgramFiles(x86)}\Inno Setup 7\ISCC.exe",
            "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
            "${env:ProgramFiles}\Inno Setup 7\ISCC.exe",
            "${env:ProgramFiles}\Inno Setup 6\ISCC.exe"
        ) | Where-Object { Test-Path $_ } | Select-Object -First 1
    }

    if (-not $SkipInstaller -and $iscc) {
        Write-Host "      Found Inno Setup compiler: $iscc" -ForegroundColor Gray
        & $iscc (Join-Path $repoRoot "installer\RFLDownloadSelector.iss")
        if ($LASTEXITCODE -ne 0) { throw "Inno Setup compilation failed." }
        Write-Host "      Setup executable built in dist\installer\!" -ForegroundColor Green
    } else {
        Write-Host "      Inno Setup compiler (ISCC.exe) not found. Portable package + PowerShell installer ready in dist\." -ForegroundColor Yellow
    }
}
finally {
    Pop-Location
}
