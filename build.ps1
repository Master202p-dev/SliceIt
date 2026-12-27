# SliceIt build script (no Visual Studio needed)
# Builds SliceIt.exe, generates docs/manifest.json with SHA-256, and compiles SliceItSetup.exe with embedded manifest.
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

# Read version & repo metadata from src/UpdateConfig.cs
$cfgSrc = Get-Content (Join-Path $root 'src\UpdateConfig.cs') -Raw -Encoding UTF8
$ver   = if ($cfgSrc -match 'CurrentVersion\s*=\s*"([^"]+)"') { $Matches[1] } else { '2.1.0' }
$owner = if ($cfgSrc -match 'RepoOwner\s*=\s*"([^"]+)"')      { $Matches[1] } else { 'YOUR_GITHUB_USERNAME' }
$repo  = if ($cfgSrc -match 'RepoName\s*=\s*"([^"]+)"')       { $Matches[1] } else { 'SliceIt' }
$siteUrl = "https://$owner.github.io/$repo/"
$repoUrl = "https://github.com/$owner/$repo"
$relBase = "$repoUrl/releases/download/v$ver"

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
    @("$root\src\App.cs", "$root\src\DateIcon.cs", "$root\src\UpdateConfig.cs", "$root\src\Lang.cs", "$root\src\FfmpegHelper.cs")) 'SliceIt.exe'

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
        'Полировка macOS-анимаций: пружинная пилюля RU | EN, направленные слайды мастера, тряска при ошибке ввода, уважение «Уменьшить движение» Windows',
        'Исправлен контраст WCAG AA (кнопки и подписи), добавлены Specular Rim, концентрические скругления, табличные цифры и GPU-скроллбар без пересчёта Width',
        'Исправлены баги: атомарное копирование без гонки при отмене, мгновенный обрыв загрузки FFmpeg при закрытии окна, точечная вставка новых видео без мигания очереди и защита от гонки модалок/тостов'
    )
    notes_en        = @(
        'macOS motion polish: spring-sliding RU | EN pill, directional wizard transitions, input shake on invalid values, and Windows Reduced Motion support',
        'WCAG AA contrast upgrade across buttons and labels, Specular Rim glass borders, concentric corner radii, tabular numerals, and GPU-only scrollbar animation',
        'Bug fixes: atomic single-file copy (zero cancel/restart race), instant FFmpeg download abort on close, sorted queue insertion without re-flashing rows, and modal/toast rapid reopen race fix'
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
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText($manifestPath, ($manifestObj | ConvertTo-Json -Depth 6), $utf8NoBom)

if (-not $SkipSetup) {
    $setupExe = Join-Path $OutDir 'SliceItSetup.exe'
    Invoke-Csc (@('/target:winexe', "/out:$setupExe", "/win32icon:$root\build\setup.ico",
        "/win32manifest:$root\src\setup.manifest",
        "/resource:$appExe,SliceIt.exe",
        "/resource:$manifestPath,manifest.json",
        "/resource:$root\src\Installer.xaml,Installer.xaml",
        "/resource:$root\build\icon.ico,icon.ico",
        "/resource:$root\build\setup.ico,setup.ico") + $refs +
        @("$root\src\Installer.cs", "$root\src\UpdateConfig.cs", "$root\src\Lang.cs", "$root\src\FfmpegHelper.cs")) 'SliceItSetup.exe'

    # Update manifest.json on disk with installer size & SHA-256 for website display
    $manifestObj.installerSize   = (Get-Item $setupExe).Length
    $manifestObj.installerSha256 = (Get-FileHash $setupExe -Algorithm SHA256).Hash.ToLowerInvariant()
    [System.IO.File]::WriteAllText($manifestPath, ($manifestObj | ConvertTo-Json -Depth 6), $utf8NoBom)
    Write-Host ("  SliceIt.exe      SHA-256: " + $appHash) -ForegroundColor DarkGray
    Write-Host ("  SliceItSetup.exe SHA-256: " + $manifestObj.installerSha256) -ForegroundColor DarkGray
}
Write-Host "OK -> $OutDir" -ForegroundColor Green
