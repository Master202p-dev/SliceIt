# SliceIt automated open-source release script (GitHub + GitHub Pages + GitHub Releases)
# Works via GitHub CLI (`gh`) REST Git Data API — does NOT even require local git.exe!
# Usage:
#   powershell -ExecutionPolicy Bypass -File .\release.ps1 [-Owner Master202p-dev] [-Repo SliceIt] [-Message "Release v2.2.0"] [-CleanHistory] [-SkipPush]
param(
    [string]$Owner   = '',
    [string]$Repo    = 'SliceIt',
    [string]$Message = '',
    [switch]$CleanHistory,
    [switch]$SkipPush
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
Set-Location $root

# Resolve gh CLI (prefer Antigravity GitHub plugin wrapper so connected account is always used)
$pluginGh = Join-Path $env:USERPROFILE '.gemini\config\plugins\github\skills\github\scripts\gh.cmd'
$gh = if (Test-Path $pluginGh) { $pluginGh } else {
    $cmd = Get-Command gh -ErrorAction SilentlyContinue
    if ($cmd) { $cmd.Source } else { $null }
}

# 1. Sync src/UpdateConfig.cs if Owner supplied
$cfgPath = Join-Path $root 'src\UpdateConfig.cs'
$cfgText = Get-Content $cfgPath -Raw -Encoding UTF8
if (-not [string]::IsNullOrWhiteSpace($Owner)) {
    $cfgText = [regex]::Replace($cfgText, 'public const string RepoOwner = "[^"]*";', "public const string RepoOwner = `"$Owner`";")
    $cfgText = [regex]::Replace($cfgText, 'public const string RepoName = "[^"]*";',  "public const string RepoName = `"$Repo`";")
    [System.IO.File]::WriteAllText($cfgPath, $cfgText, (New-Object System.Text.UTF8Encoding($false)))
    Write-Host "Updated src/UpdateConfig.cs -> $Owner/$Repo" -ForegroundColor Cyan
} else {
    if ($cfgText -match 'RepoOwner\s*=\s*"([^"]+)"') { $Owner = $Matches[1] }
    if ($cfgText -match 'RepoName\s*=\s*"([^"]+)"')  { $Repo  = $Matches[1] }
}
$verPath = Join-Path $root 'VERSION'
$ver = if (Test-Path $verPath) { (Get-Content $verPath -Raw -Encoding UTF8).Trim() } else { '1.0' }
if ($ver -notmatch '^\d+\.\d$') { throw "VERSION must strictly match X.Y, got: '$ver'" }
if ([string]::IsNullOrWhiteSpace($Message)) { $Message = "Release v$ver" }

# 2. Build SliceIt.exe, docs/manifest.json, and SliceItSetup.exe
powershell -ExecutionPolicy Bypass -File (Join-Path $root 'build.ps1')
if ($LASTEXITCODE -ne 0) { throw "Build failed!" }

# 3. Verify smart updater safety classifier before publishing
powershell -ExecutionPolicy Bypass -File (Join-Path $root 'test-updater.ps1')
if ($LASTEXITCODE -ne 0) { throw "SmartUpdater safety test failed!" }

if ($SkipPush) {
    Write-Host "SkipPush specified — local build & tests verified for v$ver." -ForegroundColor Yellow
    exit 0
}

if (-not $gh) { throw "GitHub CLI (gh) not found. Connect the GitHub plugin first." }
if ([string]::IsNullOrWhiteSpace($Owner) -or $Owner -eq 'YOUR_GITHUB_USERNAME') {
    throw "Pass -Owner <your-github-username> to publish to GitHub!"
}

$repoFull = "$Owner/$Repo"
$siteUrl  = "https://$Owner.github.io/$Repo/"

# Helper to call gh api with a JSON payload file (avoids Windows command-line length & quoting issues)
function Invoke-GhApiJson([string]$Method, [string]$Endpoint, $BodyObj) {
    $tmp = [System.IO.Path]::GetTempFileName()
    $prev = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $json = $BodyObj | ConvertTo-Json -Depth 8 -Compress
        [System.IO.File]::WriteAllText($tmp, $json, (New-Object System.Text.UTF8Encoding($false)))
        $out = & $gh api -X $Method $Endpoint --input $tmp 2>&1
        if ($LASTEXITCODE -ne 0) { throw "gh api $Method $Endpoint failed: $out" }
        return ($out | Out-String | ConvertFrom-Json)
    } finally {
        $ErrorActionPreference = $prev
        if (Test-Path $tmp) { Remove-Item $tmp -Force }
    }
}

function Test-GhOk([string[]]$GhArgs) {
    $prev = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & $gh @GhArgs 2>$null | Out-Null
        return ($LASTEXITCODE -eq 0)
    } finally {
        $ErrorActionPreference = $prev
    }
}

# 4. Create public repository if it doesn't exist yet (with auto_init so default branch exists for Git Data API)
$repoExists = Test-GhOk @('api', "repos/$repoFull")

if (-not $repoExists) {
    Write-Host "== Creating public GitHub repository $repoFull..." -ForegroundColor Cyan
    $repoObj = Invoke-GhApiJson 'POST' 'user/repos' @{
        name        = $Repo
        description = 'SliceIt — fast native lossless video splitter, calendar date folders & open-source smart updater'
        homepage    = $siteUrl
        private     = $false
        auto_init   = $true
    }
    Start-Sleep -Seconds 2
} else {
    Write-Host "== Updating repository metadata for $repoFull..." -ForegroundColor Cyan
    $repoObj = Invoke-GhApiJson 'PATCH' "repos/$repoFull" @{
        description = 'SliceIt — fast native lossless video splitter, calendar date folders & open-source smart updater'
        homepage    = $siteUrl
    }
}
$branch = if ($repoObj -and $repoObj.default_branch) { $repoObj.default_branch } else { 'main' }

# 5. Collect clean open-source file list (explicitly excluding backups, scratch, internal notes, and large .exe binaries)
$publishFiles = New-Object System.Collections.Generic.List[string]
foreach ($top in @('VERSION','bump-version.ps1','README.md','README.en.md','LICENSE','CHANGELOG.md','CHANGELOG.en.md','RELEASE_MANUAL.md','.gitignore','build.ps1','release.ps1','test-updater.ps1')) {
    if (Test-Path (Join-Path $root $top)) { $publishFiles.Add($top) }
}
foreach ($dir in @('src','build','docs')) {
    $fullDir = Join-Path $root $dir
    if (Test-Path $fullDir) {
        Get-ChildItem $fullDir -Recurse -File | ForEach-Object {
            $rel = $_.FullName.Substring($root.Length + 1).Replace('\','/')
            $publishFiles.Add($rel)
        }
    }
}

# 6. Create atomic Git commit on default branch via GitHub Git Data API with private noreply author
Write-Host ("== Uploading " + $publishFiles.Count + " files to branch '$branch' in a single atomic commit...") -ForegroundColor Cyan
$me        = (& $gh api user | Out-String | ConvertFrom-Json)
$authorName  = if ($me.name) { $me.name } else { $me.login }
$authorEmail = "$($me.id)+$($me.login)@users.noreply.github.com"
$authorObj   = @{ name = $authorName; email = $authorEmail }

$refInfo   = (& $gh api "repos/$repoFull/git/ref/heads/$branch" | Out-String | ConvertFrom-Json)
$parentSha = $refInfo.object.sha
$treeItems = @()
foreach ($rel in $publishFiles) {
    $abs = Join-Path $root ($rel.Replace('/','\'))
    $b64 = [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($abs))
    $blob = Invoke-GhApiJson 'POST' "repos/$repoFull/git/blobs" @{
        content  = $b64
        encoding = 'base64'
    }
    $treeItems += @{
        path = $rel
        mode = '100644'
        type = 'blob'
        sha  = $blob.sha
    }
    Write-Host ("  + " + $rel) -ForegroundColor DarkGray
}

$tree = Invoke-GhApiJson 'POST' "repos/$repoFull/git/trees" @{ tree = $treeItems }
$commitPayload = @{
    message   = $Message
    tree      = $tree.sha
    author    = $authorObj
    committer = $authorObj
}
if (-not $CleanHistory) {
    $commitPayload['parents'] = @($parentSha)
} else {
    $commitPayload['parents'] = (New-Object System.Collections.ArrayList)
}
$commit = Invoke-GhApiJson 'POST' "repos/$repoFull/git/commits" $commitPayload
[void](Invoke-GhApiJson 'PATCH' "repos/$repoFull/git/refs/heads/$branch" @{
    sha   = $commit.sha
    force = [bool]$CleanHistory
})
Write-Host ("Commit pushed: " + $commit.sha.Substring(0,8) + " (author: " + $authorName + " <" + $authorEmail + ">)") -ForegroundColor Green

# 7. Enable GitHub Pages on $branch /docs
Write-Host "== Configuring GitHub Pages ($branch /docs)..." -ForegroundColor Cyan
$pagesOn = Test-GhOk @('api', "repos/$repoFull/pages")
if (-not $pagesOn) {
    [void](Invoke-GhApiJson 'POST' "repos/$repoFull/pages" @{
        source = @{ branch = $branch; path = '/docs' }
    })
} else {
    [void](Invoke-GhApiJson 'PUT' "repos/$repoFull/pages" @{
        source = @{ branch = $branch; path = '/docs' }
    })
}

# 8. Publish GitHub Release with binaries + manifest.json
$tag = "v$ver"
Write-Host "== Publishing GitHub Release $tag..." -ForegroundColor Cyan
$relExists = Test-GhOk @('release', 'view', $tag, '-R', $repoFull)

$notesFile = [System.IO.Path]::GetTempFileName()
try {
    $mfObj = Get-Content (Join-Path $root 'docs\manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $ruBullets = if ($mfObj.notes)    { ($mfObj.notes    | ForEach-Object { "- $_" }) -join "`n" } else { "" }
    $enBullets = if ($mfObj.notes_en) { ($mfObj.notes_en | ForEach-Object { "- $_" }) -join "`n" } else { "" }
    $notes = @"
## SliceIt $tag (Русский / English)

### Русский
$ruBullets

- **Сайт и влог обновлений:** $siteUrl
- **Умный open-source установщик / апдейтер:** ``SliceItSetup.exe`` — работает без прав администратора (``%LOCALAPPDATA%\SliceIt``), выбор языка на первом шаге (RU / EN), проверка SHA-256, докачка только изменённых файлов, автозагрузка FFmpeg, 100% защита личных видео, фото, документов и папок.
- **Портативный файл:** ``SliceIt.exe`` (эффект воронки Funnel Warp, перетаскивание 1:1 за курсором, выбор языка RU / EN и автозагрузка FFmpeg в 1 клик).
- **История изменений:** [CHANGELOG.md](https://github.com/$repoFull/blob/main/CHANGELOG.md)

---

### English
$enBullets

- **Website & Devlog:** ${siteUrl}?lang=en
- **Smart open-source installer & updater:** ``SliceItSetup.exe`` — installs without admin rights (``%LOCALAPPDATA%\SliceIt``), Step-1 language selector (Russian / English), SHA-256 verification, delta updates, built-in direct FFmpeg download, guaranteed protection of personal videos, photos, documents & subfolders.
- **Portable binary:** ``SliceIt.exe`` (Funnel Warp window motion, crisp 1:1 cursor dragging, bilingual RU / EN UI & built-in 1-click FFmpeg download).
- **Changelog:** [CHANGELOG.en.md](https://github.com/$repoFull/blob/main/CHANGELOG.en.md)
"@
    [System.IO.File]::WriteAllText($notesFile, $notes, (New-Object System.Text.UTF8Encoding($false)))
    if (-not $relExists) {
        & $gh release create $tag SliceItSetup.exe SliceIt.exe docs\manifest.json -R $repoFull --title "SliceIt $tag" --notes-file $notesFile
    } else {
        & $gh release edit $tag -R $repoFull --title "SliceIt $tag" --notes-file $notesFile
        & $gh release upload $tag SliceItSetup.exe SliceIt.exe docs\manifest.json -R $repoFull --clobber
    }
    if ($LASTEXITCODE -ne 0) { throw "gh release command failed!" }
} finally {
    if (Test-Path $notesFile) { Remove-Item $notesFile -Force }
}

Write-Host ""
Write-Host "Published SliceIt $tag!" -ForegroundColor Green
Write-Host "  Site & Vlog: $siteUrl" -ForegroundColor Cyan
Write-Host "  Repository : https://github.com/$repoFull" -ForegroundColor Cyan
Write-Host "  Release    : https://github.com/$repoFull/releases/tag/$tag" -ForegroundColor Cyan
