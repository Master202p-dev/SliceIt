# Automated safety & integrity test for SliceItSetup SmartUpdater
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$setupExe = Join-Path $root 'SliceItSetup.exe'
$appExe   = Join-Path $root 'SliceIt.exe'
$manPath  = Join-Path $root 'docs\manifest.json'

if (-not (Test-Path $setupExe)) { throw "SliceItSetup.exe not found; run build.ps1 first." }
[void][System.Reflection.Assembly]::LoadFrom($setupExe)

$tmpDir = Join-Path ([System.IO.Path]::GetTempPath()) ("sliceit_updater_test_" + [Guid]::NewGuid().ToString('N').Substring(0,8))
New-Item -ItemType Directory -Force -Path $tmpDir | Out-Null

try {
    $mf = [SliceItSetup.SmartUpdater]::TryFetchOnlineManifest($manPath, 3000)
    if ($null -eq $mf) { throw "Failed to parse docs/manifest.json" }

    # 1) Outdated SliceIt.exe (wrong bytes -> must trigger UpdateChanged)
    [System.IO.File]::WriteAllText((Join-Path $tmpDir 'SliceIt.exe'), 'old-binary-bytes')
    # 2) User personal media & docs & unknown file & date subfolder (MUST NEVER BE TOUCHED!)
    [System.IO.File]::WriteAllText((Join-Path $tmpDir 'vacation_4k.mp4'), 'important-video')
    [System.IO.File]::WriteAllText((Join-Path $tmpDir 'family_photo.jpg'), 'important-photo')
    [System.IO.File]::WriteAllText((Join-Path $tmpDir 'podcast.mp3'), 'important-audio')
    [System.IO.File]::WriteAllText((Join-Path $tmpDir 'contract.pdf'), 'important-doc')
    [System.IO.File]::WriteAllText((Join-Path $tmpDir 'notes.txt'), 'important-text')
    [System.IO.File]::WriteAllText((Join-Path $tmpDir 'custom_project.xyz'), 'unknown-user-file')
    $sub = Join-Path $tmpDir '2026-12-26'
    New-Item -ItemType Directory -Force -Path $sub | Out-Null
    [System.IO.File]::WriteAllText((Join-Path $sub '2026-12-26_001.mp4'), 'sliced-video')

    # 3) Obsolete SliceIt artifacts (MUST BE REMOVED!)
    [System.IO.File]::WriteAllText((Join-Path $tmpDir 'SliceIt_old.exe'), 'old')
    [System.IO.File]::WriteAllText((Join-Path $tmpDir 'SliceIt.pdb'), 'pdb')
    [System.IO.File]::WriteAllText((Join-Path $tmpDir 'sliceit_progress.txt'), 'tmp')
    [System.IO.File]::WriteAllText((Join-Path $tmpDir 'leftover.sliceit.tmp'), 'tmp')
    Copy-Item $appExe (Join-Path $tmpDir 'legacy_sliceit_copy.exe')

    # --- Test 1: AnalyzeFolder ---
    $rep = [SliceItSetup.SmartUpdater]::AnalyzeFolder($tmpDir, $mf, $true)
    Write-Host ("Scan 1 -> UpToDate={0}, NeedUpdate={1}, Obsolete={2}, ProtectedFiles={3}, ProtectedDirs={4}" -f `
        $rep.UpToDateCount, $rep.NeedInstallCount, $rep.ObsoleteCount, $rep.ProtectedUserCount, $rep.ProtectedSubfolders)

    if ($rep.UpToDateCount -ne 0)      { throw "Expected 0 UpToDate, got $($rep.UpToDateCount)" }
    if ($rep.NeedInstallCount -ne 1)   { throw "Expected 1 NeedInstall, got $($rep.NeedInstallCount)" }
    if ($rep.ObsoleteCount -ne 5)      { throw "Expected 5 Obsolete, got $($rep.ObsoleteCount)" }
    if ($rep.ProtectedUserCount -ne 6) { throw "Expected 6 ProtectedUser files, got $($rep.ProtectedUserCount)" }
    if ($rep.ProtectedSubfolders -ne 1){ throw "Expected 1 ProtectedSubfolder, got $($rep.ProtectedSubfolders)" }

    # --- Test 2: DownloadAndVerify rejects tampered file (wrong SHA-256) ---
    $badSrc = Join-Path $tmpDir 'vacation_4k.mp4'
    $dstExe = Join-Path $tmpDir 'SliceIt.exe'
    $expectedSha = $mf.files[0].sha256
    $okBad = [SliceItSetup.SmartUpdater]::DownloadAndVerify($badSrc, $dstExe, $expectedSha, $null)
    if ($okBad) { throw "DownloadAndVerify should have REJECTED mismatched SHA-256!" }
    if (Test-Path ($dstExe + '.sliceit.part')) { throw "Temp .sliceit.part file was left behind!" }
    Write-Host "SHA-256 tamper rejection: OK" -ForegroundColor Green

    # --- Test 3: DownloadAndVerify accepts valid binary & replaces outdated SliceIt.exe ---
    $okGood = [SliceItSetup.SmartUpdater]::DownloadAndVerify($appExe, $dstExe, $expectedSha, $null)
    if (-not $okGood) { throw "DownloadAndVerify failed for valid SliceIt.exe!" }
    Write-Host "SHA-256 valid update: OK" -ForegroundColor Green

    # --- Test 4: ApplyObsoleteCleanup removes ONLY obsolete SliceIt files ---
    $removed = [SliceItSetup.SmartUpdater]::ApplyObsoleteCleanup($rep, $null)
    if ($removed -ne 5) { throw "Expected 5 obsolete files deleted, got $removed" }

    foreach ($keep in @('SliceIt.exe','vacation_4k.mp4','family_photo.jpg','podcast.mp3','contract.pdf','notes.txt','custom_project.xyz','2026-12-26\2026-12-26_001.mp4')) {
        if (-not (Test-Path (Join-Path $tmpDir $keep))) { throw "CRITICAL: Protected file missing -> $keep" }
    }
    foreach ($gone in @('SliceIt_old.exe','SliceIt.pdb','sliceit_progress.txt','leftover.sliceit.tmp','legacy_sliceit_copy.exe')) {
        if (Test-Path (Join-Path $tmpDir $gone)) { throw "Obsolete file still exists -> $gone" }
    }
    Write-Host "Safe cleanup (media/docs/folders protected, old SliceIt cleaned): OK" -ForegroundColor Green

    # --- Test 5: Re-scan confirms UpToDate -> zero redundant download ---
    $rep2 = [SliceItSetup.SmartUpdater]::AnalyzeFolder($tmpDir, $mf, $true)
    Write-Host ("Scan 2 -> UpToDate={0}, NeedUpdate={1}, Obsolete={2}, ProtectedFiles={3}" -f `
        $rep2.UpToDateCount, $rep2.NeedInstallCount, $rep2.ObsoleteCount, $rep2.ProtectedUserCount)
    if ($rep2.UpToDateCount -ne 1 -or $rep2.NeedInstallCount -ne 0 -or $rep2.ObsoleteCount -ne 0) {
        throw "Re-scan after update did not show clean UpToDate state!"
    }
    Write-Host "ALL SMART UPDATER TESTS PASSED!" -ForegroundColor Green
}
finally {
    if (Test-Path $tmpDir) { Remove-Item $tmpDir -Recurse -Force }
}
