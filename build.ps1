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
    @("$root\src\App.cs", "$root\src\DateIcon.cs", "$root\src\UpdateConfig.cs", "$root\src\Lang.cs", "$root\src\FfmpegHelper.cs", "$root\src\SmoothWindowPhysics.cs")) 'SliceIt.exe'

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
        'Снят лимит 60 FPS: все анимации и перетаскивание окна по физике Spring Follow работают на частоте 144+ FPS',
        'Новые стеклянные кнопки окна Glass Circles (28×28 px) справа с чётким вектором и цветной подсветкой при наведении',
        '100% интерактивные кнопки с 5-фазным пружинным откликом, кольцом фокуса и живым бликом Pointer Spotlight за курсором',
        'Переключатель языка перенесён из верхней шапки главного окна в спокойный блок внизу, а в установщике обновлён до концентрического 28 px сегмента'
    )
    notes_en        = @(
        'Unlocked 60 FPS cap: all animations and Spring Follow window dragging now run natively at 144+ FPS',
        'New right-aligned Glass Circles window controls (28×28 px) with crisp vector icons and colored hover glow',
        '100% interactive buttons with 5-phase spring physics, keyboard focus rings, and cursor-tracking Pointer Spotlight',
        'Moved RU / EN switcher out of the main title bar into a clean settings row, and upgraded the installer header switcher to a concentric 28 px glass segment'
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
        @("$root\src\Installer.cs", "$root\src\UpdateConfig.cs", "$root\src\Lang.cs", "$root\src\FfmpegHelper.cs", "$root\src\SmoothWindowPhysics.cs")) 'SliceItSetup.exe'

    # Update manifest.json on disk with installer size & SHA-256 for website display
    $manifestObj.installerSize   = (Get-Item $setupExe).Length
    $manifestObj.installerSha256 = (Get-FileHash $setupExe -Algorithm SHA256).Hash.ToLowerInvariant()
    [System.IO.File]::WriteAllText($manifestPath, ($manifestObj | ConvertTo-Json -Depth 6), $utf8NoBom)
    Write-Host ("  SliceIt.exe      SHA-256: " + $appHash) -ForegroundColor DarkGray
    Write-Host ("  SliceItSetup.exe SHA-256: " + $manifestObj.installerSha256) -ForegroundColor DarkGray
}
Write-Host "OK -> $OutDir" -ForegroundColor Green
