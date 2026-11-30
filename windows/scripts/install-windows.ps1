param(
    [string]$SourceDir = "",
    [switch]$PauseOnExit
)

$ErrorActionPreference = "Stop"

try {
    $OutputEncoding = [System.Text.Encoding]::UTF8
    [Console]::OutputEncoding = [System.Text.Encoding]::UTF8
} catch {}

$InstallDir = Join-Path $env:LOCALAPPDATA "AntigravityHub"
$HubExeDst = Join-Path $InstallDir "AntigravityHub.exe"
$RouterExeDst = Join-Path $InstallDir "AntigravityRouter.exe"

Write-Host ""
Write-Host "=== Antigravity Hub Windows Installer ===" -ForegroundColor Cyan

# 1. Resolve source directory (local folder next to script or GitHub Release download)
$TempExtractDir = $null
if ([string]::IsNullOrWhiteSpace($SourceDir)) {
    if ($PSScriptRoot -and (Test-Path (Join-Path $PSScriptRoot "AntigravityHub.exe"))) {
        $SourceDir = $PSScriptRoot
    } elseif ($PSScriptRoot -and (Test-Path (Join-Path (Split-Path -Parent $PSScriptRoot) "dist\AntigravityHub.exe"))) {
        $SourceDir = Join-Path (Split-Path -Parent $PSScriptRoot) "dist"
    }
}

try {
    if ([string]::IsNullOrWhiteSpace($SourceDir) -or -not (Test-Path (Join-Path $SourceDir "AntigravityHub.exe"))) {
        Write-Host "[1/4] Fetching latest AntigravityHub-win-x64.zip from GitHub Releases..."
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        $headers = @{ "User-Agent" = "AntigravityHub-Windows-Installer" }
        $release = Invoke-RestMethod -Uri "https://api.github.com/repos/Xkongai/antigravity-hub/releases/latest" -Headers $headers
        $asset = $release.assets | Where-Object { $_.name -eq "AntigravityHub-win-x64.zip" } | Select-Object -First 1
        if (-not $asset) {
            throw "Could not find AntigravityHub-win-x64.zip in latest GitHub Release."
        }
        $TempExtractDir = Join-Path $env:TEMP ("ahub_install_" + [Guid]::NewGuid().ToString("N"))
        New-Item -ItemType Directory -Force -Path $TempExtractDir | Out-Null
        $zipPath = Join-Path $TempExtractDir "AntigravityHub-win-x64.zip"
        Invoke-WebRequest -Uri $asset.browser_download_url -OutFile $zipPath -Headers $headers
        Expand-Archive -Path $zipPath -DestinationPath $TempExtractDir -Force
        $SourceDir = $TempExtractDir
    }

    $HubExeSrc = Join-Path $SourceDir "AntigravityHub.exe"
    $RouterExeSrc = Join-Path $SourceDir "AntigravityRouter.exe"
    if (-not (Test-Path $HubExeSrc)) {
        throw "AntigravityHub.exe not found in '$SourceDir'."
    }

    Write-Host "[2/4] Stopping any running AntigravityHub process..."
    Get-Process -Name "AntigravityHub" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 600

    Write-Host "[3/4] Installing to $InstallDir ..."
    New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
    Copy-Item -Path $HubExeSrc -Destination $HubExeDst -Force
    if (Test-Path $RouterExeSrc) {
        Copy-Item -Path $RouterExeSrc -Destination $RouterExeDst -Force
    }

    Write-Host "[4/4] Binding to Antigravity shortcuts & registering uninstaller..."
    $bindProc = Start-Process -FilePath $HubExeDst -ArgumentList "--install-bind" -Wait -PassThru -WindowStyle Hidden
    if ($bindProc.ExitCode -ne 0) {
        Write-Warning "AntigravityHub --install-bind returned exit code $($bindProc.ExitCode)."
    }

    $agRunning = Get-Process -Name "Antigravity" -ErrorAction SilentlyContinue
    if ($agRunning) {
        Write-Host "Detected running Antigravity desktop window -> starting Hub HUD immediately..." -ForegroundColor Green
        Start-Process -FilePath $HubExeDst -ArgumentList "--launched-from-sandbox"
    }

    Write-Host ""
    Write-Host "[DONE] Antigravity Hub is installed and bound to Antigravity!" -ForegroundColor Green
    Write-Host " - Open Antigravity normally: Hub launches automatically with it."
    Write-Host " - Close all Antigravity windows: Hub exits cleanly (zero idle background process)."
    Write-Host " - Uninstall anytime via Windows Settings -> Apps, or run:"
    Write-Host "   $InstallDir\Uninstall-AntigravityHub.cmd"
}
finally {
    if ($TempExtractDir -and (Test-Path $TempExtractDir)) {
        Remove-Item -Path $TempExtractDir -Recurse -Force -ErrorAction SilentlyContinue
    }
    if ($PauseOnExit) {
        Write-Host ""
        Read-Host "Press Enter to exit" | Out-Null
    }
}
