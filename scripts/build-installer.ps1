# GameServer Blocker - Automated Installer Build Pipeline
# Developer: Talal
# Application: GameServer Blocker
# Solution: GameServerBlocker.sln

[CmdletBinding()]
param(
    [switch]$SkipTests = $false,
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Definition
$RootDir = Split-Path -Parent $ScriptDir
$PublishDir = Join-Path $RootDir "publish"
$DistDir = Join-Path $RootDir "dist"
$InstallerScript = Join-Path $RootDir "installer\GameServerBlocker.iss"

Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host " GameServer Blocker - Installer Build Pipeline" -ForegroundColor Cyan
Write-Host " Developer: Talal" -ForegroundColor Cyan
Write-Host "==========================================================" -ForegroundColor Cyan

# 1. Run Unit Tests (unless explicitly skipped)
if (-not $SkipTests) {
    Write-Host "`n[1/4] Running test suite (GameServerBlocker.sln)..." -ForegroundColor Yellow
    dotnet test (Join-Path $RootDir "GameServerBlocker.sln") -c $Configuration --nologo
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Unit tests failed. Aborting installer build."
        exit $LASTEXITCODE
    }
    Write-Host "All unit tests passed successfully." -ForegroundColor Green
} else {
    Write-Host "`n[1/4] Skipping tests (-SkipTests specified)." -ForegroundColor DarkGray
}

# 2. Check and terminate any running instance of GameServerBlocker
Write-Host "`n[2/4] Ensuring no running processes before publishing..." -ForegroundColor Yellow
$running = Get-Process -Name "GameServerBlocker", "GameServerBlocker.Elevated", "GameServer Blocker*" -ErrorAction SilentlyContinue
if ($running) {
    Write-Host "Stopping running GameServer Blocker process..." -ForegroundColor DarkYellow
    $running | Stop-Process -Force
    Start-Sleep -Milliseconds 500
}

# 3. Publish self-contained win-x64 binaries into a clean publish/ directory
Write-Host "`n[3/4] Publishing self-contained win-x64 release binaries to publish/..." -ForegroundColor Yellow
if (Test-Path $PublishDir) {
    Remove-Item -Path $PublishDir -Recurse -Force
}
New-Item -ItemType Directory -Path $PublishDir -Force | Out-Null

$appCsproj = Join-Path $RootDir "src\GameServerBlocker.App\GameServerBlocker.App.csproj"
$elevatedCsproj = Join-Path $RootDir "src\GameServerBlocker.Elevated\GameServerBlocker.Elevated.csproj"

dotnet publish $appCsproj -c $Configuration -r win-x64 --self-contained true -p:SatelliteResourceLanguages=en -o $PublishDir --nologo
if ($LASTEXITCODE -ne 0) {
    Write-Error "Failed to publish GameServerBlocker.App."
    exit $LASTEXITCODE
}

dotnet publish $elevatedCsproj -c $Configuration -r win-x64 --self-contained true -p:SatelliteResourceLanguages=en -o $PublishDir --nologo
if ($LASTEXITCODE -ne 0) {
    Write-Error "Failed to publish GameServerBlocker.Elevated."
    exit $LASTEXITCODE
}
Write-Host "Self-contained win-x64 publish outputs refreshed in $PublishDir." -ForegroundColor Green

# 4. Locate Inno Setup Compiler (ISCC.exe)
Write-Host "`n[4/4] Compiling installer with Inno Setup..." -ForegroundColor Yellow

$isccPath = $null
$candidatePaths = @(
    "iscc.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
)

foreach ($candidate in $candidatePaths) {
    if (Get-Command $candidate -ErrorAction SilentlyContinue) {
        $isccPath = $candidate
        break
    }
    if (Test-Path $candidate) {
        $isccPath = $candidate
        break
    }
}

# Check registry if still not located
if (-not $isccPath) {
    $regPaths = @(
        "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*",
        "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*",
        "HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*"
    )
    $innoEntry = Get-ItemProperty $regPaths -ErrorAction SilentlyContinue | Where-Object { $_.DisplayName -like "*Inno Setup*" } | Select-Object -First 1
    if ($innoEntry -and $innoEntry.InstallLocation) {
        $candidate = Join-Path $innoEntry.InstallLocation "ISCC.exe"
        if (Test-Path $candidate) {
            $isccPath = $candidate
        }
    }
}

if (-not $isccPath) {
    Write-Host "Inno Setup not detected. Attempting automatic installation via winget..." -ForegroundColor Yellow
    winget install --id JRSoftware.InnoSetup -e --silent --accept-source-agreements --accept-package-agreements
    $isccPath = "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    if (-not (Test-Path $isccPath)) {
        Write-Error "Inno Setup compiler (ISCC.exe) could not be located. Please install Inno Setup 6."
        exit 1
    }
}

Write-Host "Using Inno Setup compiler: $isccPath" -ForegroundColor DarkGray

if (Test-Path $DistDir) {
    Get-ChildItem -Path $DistDir -Filter "GameServer*.exe" | Remove-Item -Force
} else {
    New-Item -ItemType Directory -Path $DistDir -Force | Out-Null
}

& $isccPath $InstallerScript
if ($LASTEXITCODE -ne 0) {
    Write-Error "Inno Setup compilation failed with code $LASTEXITCODE."
    exit $LASTEXITCODE
}

$outputExe = Get-ChildItem -Path $DistDir -Filter "GameServer*.exe" | Sort-Object LastWriteTime -Descending | Select-Object -First 1

if ($outputExe) {
    $sizeMb = [math]::Round($outputExe.Length / 1MB, 2)
    $hash = (Get-FileHash -Path $outputExe.FullName -Algorithm SHA256).Hash
    Write-Host "`n==========================================================" -ForegroundColor Green
    Write-Host " Installer created successfully!" -ForegroundColor Green
    Write-Host " File:   $($outputExe.FullName)" -ForegroundColor White
    Write-Host " Size:   $sizeMb MB ($($outputExe.Length) bytes)" -ForegroundColor White
    Write-Host " SHA256: $hash" -ForegroundColor White
    Write-Host "==========================================================" -ForegroundColor Green
} else {
    Write-Error "Setup executable not found in $DistDir."
    exit 1
}
