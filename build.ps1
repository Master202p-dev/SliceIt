# SliceIt build script (no Visual Studio needed)
# Reads version strictly from root VERSION (X.Y), builds SliceIt.exe, generates docs/manifest.json with SHA-256,
# and compiles zero-admin SliceItSetup.exe with embedded manifest.
# Usage: powershell -ExecutionPolicy Bypass -File .\build.ps1 [-OutDir <dir>] [-SkipSetup]
param(
    [string]$OutDir = $PSScriptRoot,
    [switch]$SkipSetup
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$fw   = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path "$fw\csc.exe")) { $fw = 'C:\Windows\Microsoft.NET\Framework\v4.0.30319' }
$csc  = "$fw\csc.exe"
$wpf  = "$fw\WPF"
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$docsDir = Join-Path $root 'docs'
New-Item -ItemType Directory -Force -Path $docsDir | Out-Null

# Read version strictly from root VERSION (single source of truth, X.Y)
$verPath = Join-Path $root 'VERSION'
if (-not (Test-Path $verPath)) { throw "VERSION file not found in $root" }
$ver = (Get-Content $verPath -Raw -Encoding UTF8).Trim()
if ($ver -notmatch '^\d+\.\d$') { throw "VERSION must strictly match X.Y (e.g. 2.5), got: '$ver'" }
$asmVer = "$ver.0.0"

# Read repo metadata from src/UpdateConfig.cs
$cfgSrc = Get-Content (Join-Path $root 'src\UpdateConfig.cs') -Raw -Encoding UTF8
$owner = if ($cfgSrc -match 'RepoOwner\s*=\s*"([^"]+)"') { $Matches[1] } else { 'YOUR_GITHUB_USERNAME' }
$repo  = if ($cfgSrc -match 'RepoName\s*=\s*"([^"]+)"')  { $Matches[1] } else { 'SliceIt' }
$siteUrl = "https://$owner.github.io/$repo/"
$repoUrl = "https://github.com/$owner/$repo"
$relBase = "$repoUrl/releases/download/v$ver"

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$tmpDir = Join-Path ([System.IO.Path]::GetTempPath()) ("sliceit_build_" + [Guid]::NewGuid().ToString('N').Substring(0,8))
New-Item -ItemType Directory -Force -Path $tmpDir | Out-Null

try {
    # Generate VersionInfo.g.cs in temp so VERSION is the single source of truth
    $verCs = Join-Path $tmpDir 'VersionInfo.g.cs'
    $verCode = @"
using System.Reflection;
[assembly: AssemblyVersion("$asmVer")]
[assembly: AssemblyFileVersion("$asmVer")]
namespace SliceItShared
{
    public static class VersionInfo
    {
        public const string Current = "$ver";
    }
}
"@
    [System.IO.File]::WriteAllText($verCs, $verCode, $utf8NoBom)

    # Generate versioned setup.manifest in temp (patch ONLY assemblyIdentity version, never <?xml version="1.0"?>)
    $manifestTpl = Get-Content (Join-Path $root 'src\setup.manifest') -Raw -Encoding UTF8
    $genManifest = [regex]::Replace($manifestTpl, '(<assemblyIdentity\s+version=")[^"]+(")', "`${1}$asmVer`$2")
    $tmpSetupManifest = Join-Path $tmpDir 'setup.manifest'
    [System.IO.File]::WriteAllText($tmpSetupManifest, $genManifest, $utf8NoBom)

    $refs = @(
        "/r:$wpf\PresentationCore.dll",
        "/r:$wpf\PresentationFramework.dll",
        "/r:$wpf\WindowsBase.dll",
        "/r:$fw\System.Xaml.dll",
        "/r:$fw\System.IO.Compression.dll",
        "/r:$fw\System.IO.Compression.FileSystem.dll",
        "/r:System.dll", "/r:System.Core.dll", "/r:System.Drawing.dll", "/r:System.Web.Extensions.dll"
    )

    function Invoke-Csc([string[]]$csArgs, [string]$what) {
        Write-Host "== Building $what (v$ver)" -ForegroundColor Cyan
        & $csc /nologo /optimize+ /platform:anycpu /utf8output @csArgs
        if ($LASTEXITCODE -ne 0) { throw "Build of $what failed (exit $LASTEXITCODE)" }
    }

    $appExe = Join-Path $OutDir 'SliceIt.exe'
    Invoke-Csc (@('/target:winexe', "/out:$appExe", "/win32icon:$root\build\icon.ico",
        "/resource:$root\src\MainWindow.xaml,MainWindow.xaml",
        "/resource:$root\build\icon.ico,icon.ico") + $refs +
        @($verCs, "$root\src\App.cs", "$root\src\DateIcon.cs", "$root\src\UpdateConfig.cs", "$root\src\Lang.cs", "$root\src\FfmpegHelper.cs", "$root\src\FunnelWindowAnimator.cs")) 'SliceIt.exe'

    $appHash = (Get-FileHash $appExe -Algorithm SHA256).Hash.ToLowerInvariant()
    $appSize = (Get-Item $appExe).Length

    # Build manifest.json (used both by GitHub Pages site and embedded inside SliceItSetup.exe)
    $manifestPath = Join-Path $docsDir 'manifest.json'
    $manifestObj = [ordered]@{
        app             = 'SliceIt'
        version         = $ver
        released        = (Get-Date -Format 'yyyy-MM-dd')
        siteUrl         = $siteUrl
        repoUrl         = $repoUrl
        installerUrl    = "$relBase/SliceItSetup.exe"
        installerSize   = 0
        installerSha256 = ''
        notes           = @(
            'Эффект воронки (Funnel Warp, 380 мс) при сворачивании, развороте и открытии окна + нативное перетаскивание 1:1 за курсором',
            'Безопасное обновление без смешивания версий: no-cache манифест, проверка тегов URL и SHA-256, изолированная загрузка нового Setup.exe с отменой, staging + автоматический rollback',
            'Установщик SliceItSetup.exe работает без прав администратора (%LOCALAPPDATA%\SliceIt, регистрация в HKCU) и проверяет место на диске (2.5×)',
            'Плавное 150 мс затухание Glass Circles в неактивном окне, единый файл VERSION (X.Y) и bump-version.ps1 (1.9 → 2.0)'
        )
        notes_en        = @(
            'GPU Funnel Warp animation (380 ms) on window minimize, restore and open, plus crisp native 1:1 cursor dragging',
            'Zero-mix safe updater: no-cache manifest, strict URL version-tag & SHA-256 checks, isolated Setup.exe download with instant abort, plus .staging & automatic .rollback',
            'Zero-admin SliceItSetup.exe (%LOCALAPPDATA%\SliceIt, HKCU registration) with 2.5× free disk space pre-check',
            'Smooth 150 ms inactive-window fade on Glass Circles, unified single-source X.Y VERSION file and bump-version.ps1 (1.9 → 2.0)'
        )
        files           = @(
            [ordered]@{
                name     = 'SliceIt.exe'
                sha256   = $appHash
                size     = $appSize
                url      = "$relBase/SliceIt.exe"
                required = $true
            }
        )
        obsoleteFiles   = @(
            'SliceIt.exe.old', 'SliceIt.pdb', 'SliceIt.exe.config',
            'SliceIt.vshost.exe', 'SliceIt.vshost.exe.config',
            'SliceIt_old.exe', 'sliceit_progress.txt', 'update.tmp'
        )
        obsoletePatterns = @(
            'SliceIt_*.exe', 'SliceItSetup_*.exe',
            '*.sliceit.tmp', '*.sliceit.part', '*.sliceit.bak'
        )
    }
    [System.IO.File]::WriteAllText($manifestPath, ($manifestObj | ConvertTo-Json -Depth 6), $utf8NoBom)

    if (-not $SkipSetup) {
        $setupExe = Join-Path $OutDir 'SliceItSetup.exe'
        Invoke-Csc (@('/target:winexe', "/out:$setupExe", "/win32icon:$root\build\setup.ico",
            "/win32manifest:$tmpSetupManifest",
            "/resource:$appExe,SliceIt.exe",
            "/resource:$manifestPath,manifest.json",
            "/resource:$root\src\Installer.xaml,Installer.xaml",
            "/resource:$root\build\icon.ico,icon.ico",
            "/resource:$root\build\setup.ico,setup.ico") + $refs +
            @($verCs, "$root\src\Installer.cs", "$root\src\UpdateConfig.cs", "$root\src\Lang.cs", "$root\src\FfmpegHelper.cs", "$root\src\FunnelWindowAnimator.cs")) 'SliceItSetup.exe'

        # Update manifest.json on disk with installer size & SHA-256 for website display
        $manifestObj.installerSize   = (Get-Item $setupExe).Length
        $manifestObj.installerSha256 = (Get-FileHash $setupExe -Algorithm SHA256).Hash.ToLowerInvariant()
        [System.IO.File]::WriteAllText($manifestPath, ($manifestObj | ConvertTo-Json -Depth 6), $utf8NoBom)
        Write-Host ("  SliceIt.exe      SHA-256: " + $appHash) -ForegroundColor DarkGray
        Write-Host ("  SliceItSetup.exe SHA-256: " + $manifestObj.installerSha256) -ForegroundColor DarkGray
    }
    Write-Host "OK -> $OutDir" -ForegroundColor Green
}
finally {
    if (Test-Path $tmpDir) { Remove-Item $tmpDir -Recurse -Force -ErrorAction SilentlyContinue }
}
