# Bump project version in VERSION strictly using X.Y format (after 1.9 -> 2.0)
# Usage:
#   powershell -ExecutionPolicy Bypass -File .\bump-version.ps1 -Type minor   # 2.5 -> 2.6, 2.9 -> 3.0
#   powershell -ExecutionPolicy Bypass -File .\bump-version.ps1 -Type major   # 2.5 -> 3.0
param(
    [ValidateSet('minor','major')]
    [string]$Type = 'minor',
    [string]$VersionFile = (Join-Path $PSScriptRoot 'VERSION')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path $VersionFile)) { throw "VERSION file not found: $VersionFile" }
$raw = (Get-Content $VersionFile -Raw -Encoding UTF8).Trim()
if ($raw -notmatch '^(\d+)\.(\d)$') {
    throw "Invalid VERSION format: '$raw'. Expected X.Y with one digit after dot (e.g. 1.4 or 2.5)."
}
$major = [int]$Matches[1]
$minor = [int]$Matches[2]
if ($Type -eq 'major') {
    $major++
    $minor = 0
} else {
    if ($minor -ge 9) { $major++; $minor = 0 }
    else { $minor++ }
}
$next = "$major.$minor"
[System.IO.File]::WriteAllText($VersionFile, $next, (New-Object System.Text.UTF8Encoding($false)))
Write-Host "VERSION: $raw -> $next" -ForegroundColor Green
