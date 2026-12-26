# Extracts the changelog section matching a release tag into release-notes.md
# for GitHub Releases, optionally appending installer download checksum details.

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Tag,
    [string]$ChangelogPath = "CHANGELOG.md",
    [string]$OutputPath = "release-notes.md",
    [string]$InstallerGlob = "dist/GameServer-Blocker-*.exe"
)

$ErrorActionPreference = "Stop"

$escapedTag = [regex]::Escape($Tag)
$sectionPattern = "^##\s+$escapedTag(?:\s|$)"
$nextSectionPattern = "^##\s+"

$extractedLines = New-Object System.Collections.Generic.List[string]
$foundSection = $false

if (Test-Path $ChangelogPath) {
    $lines = Get-Content -Path $ChangelogPath
    $inSection = $false
    foreach ($line in $lines) {
        if (-not $inSection) {
            if ($line -match $sectionPattern) {
                $inSection = $true
                $foundSection = $true
            }
        }
        else {
            if ($line -match $nextSectionPattern) {
                break
            }
            $extractedLines.Add($line)
        }
    }
}

$outputLines = New-Object System.Collections.Generic.List[string]
$outputLines.Add("### What's New in $Tag")
$outputLines.Add("")

if ($foundSection) {
    $trimmedBody = ($extractedLines -join "`n").Trim()
    if (-not [string]::IsNullOrWhiteSpace($trimmedBody)) {
        $outputLines.Add($trimmedBody)
    }
    else {
        Write-Host "::warning::Changelog section for $Tag in $ChangelogPath is empty."
        $outputLines.Add("Maintenance and reliability release for GameServer Blocker.")
    }
}
else {
    Write-Host "::warning::No changelog section matching '$Tag' was found in $ChangelogPath."
    $outputLines.Add("Maintenance and reliability release for GameServer Blocker.")
}

$installerFile = Get-ChildItem -Path $InstallerGlob -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1

if ($installerFile) {
    $sizeMb = [math]::Round($installerFile.Length / 1MB, 2)
    $sha256 = (Get-FileHash -Path $installerFile.FullName -Algorithm SHA256).Hash

    $outputLines.Add("")
    $outputLines.Add("### Downloads")
    $outputLines.Add("")
    $outputLines.Add("- **Windows 10/11 (64-bit) Installer:** ``$($installerFile.Name)`` ($sizeMb MB, self-contained - no separate .NET install required)")
    $outputLines.Add("- **SHA-256:** ``$sha256``")
}

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText($OutputPath, ($outputLines -join "`n") + "`n", $utf8NoBom)
Write-Host "Release notes written to $OutputPath (matchedSection=$foundSection)."
