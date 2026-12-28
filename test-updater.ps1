# Automated 8-case safety, rollback & integrity test suite for SliceIt updater
# Verifies version parsing, URL tag checks, SHA-256, atomic rollback, disk guard & media safety.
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
    # === Scenario 1, 2, 3: Numeric version comparison, X.Y == X.Y.0, 1.9 -> 2.0, downgrade guard ===
    if ([SliceItShared.UpdateConfig]::CompareVersions('2.5', '2.5') -ne 0)     { throw "Expected 2.5 == 2.5" }
    if ([SliceItShared.UpdateConfig]::CompareVersions('2.5', '2.5.0') -ne 0)   { throw "Expected 2.5 == 2.5.0" }
    if ([SliceItShared.UpdateConfig]::CompareVersions('2.0', '1.9') -le 0)     { throw "Expected 2.0 > 1.9" }
    if ([SliceItShared.UpdateConfig]::CompareVersions('2.5', '2.4.1') -le 0)   { throw "Expected 2.5 > 2.4.1" }
    if ([SliceItShared.UpdateConfig]::CompareVersions('1.10', '1.9') -le 0)    { throw "Expected numeric 1.10 > 1.9" }
    if ([SliceItShared.UpdateConfig]::CompareVersions('1.9', '2.0') -ge 0)     { throw "Downgrade guard failed: 1.9 vs 2.0" }
    if ([SliceItShared.UpdateConfig]::CompareVersions('2.4.1', '2.5') -ge 0)   { throw "Downgrade guard failed: 2.4.1 vs 2.5" }
    if (-not [SliceItShared.UpdateConfig]::ExeMatchesVersion($appExe, '2.5'))  { throw "ExeMatchesVersion failed for SliceIt.exe 2.5" }
    if ([SliceItShared.UpdateConfig]::ExeMatchesVersion($appExe, '2.4.1'))     { throw "ExeMatchesVersion false positive for 2.4.1" }
    Write-Host "[1-3/8] Version parsing (2.5==2.5.0, 1.9->2.0, downgrade guard, FileVersion): OK" -ForegroundColor Green

    # === Scenario 4: Mixed version tag in manifest rejected BEFORE download ===
    $mf = [SliceItSetup.SmartUpdater]::TryFetchOnlineManifest($manPath, 3000)
    if ($null -eq $mf) { throw "Failed to parse docs/manifest.json" }
    $valErr = $null
    if (-not [SliceItSetup.SmartUpdater]::ValidateManifest($mf, $mf.version, $true, [ref]$valErr)) {
        throw "Valid manifest rejected: $valErr"
    }
    $badJson = (Get-Content $manPath -Raw -Encoding UTF8) -replace "/releases/download/v$($mf.version)/SliceIt.exe", '/releases/download/v1.9/SliceIt.exe'
    $badMf = [SliceItSetup.SmartUpdater]::ParseManifestJson($badJson)
    if ([SliceItSetup.SmartUpdater]::ValidateManifest($badMf, $mf.version, $true, [ref]$valErr)) {
        throw "Mixed-tag manifest (/v1.9/ inside v$($mf.version)) SHOULD have been rejected!"
    }
    if ([SliceItSetup.SmartUpdater]::ValidateManifest($mf, '9.9', $true, [ref]$valErr)) {
        throw "Target version mismatch (9.9 vs $($mf.version)) SHOULD have been rejected!"
    }
    Write-Host "[4/8] Strict manifest tag validation (mixed /v1.9/ & target mismatch rejected): OK" -ForegroundColor Green

    # === Scenario 5 & 8 Setup: Populate install folder with user media, settings, and obsolete files ===
    [System.IO.File]::WriteAllText((Join-Path $tmpDir 'SliceIt.exe'), 'old-binary-bytes')
    [System.IO.File]::WriteAllText((Join-Path $tmpDir 'settings.json'), '{"lang":"ru"}')
    [System.IO.File]::WriteAllText((Join-Path $tmpDir 'vacation_4k.mp4'), 'important-video')
    [System.IO.File]::WriteAllText((Join-Path $tmpDir 'family_photo.jpg'), 'important-photo')
    [System.IO.File]::WriteAllText((Join-Path $tmpDir 'podcast.mp3'), 'important-audio')
    [System.IO.File]::WriteAllText((Join-Path $tmpDir 'contract.pdf'), 'important-doc')
    [System.IO.File]::WriteAllText((Join-Path $tmpDir 'notes.txt'), 'important-text')
    [System.IO.File]::WriteAllText((Join-Path $tmpDir 'custom_project.xyz'), 'unknown-user-file')
    $sub = Join-Path $tmpDir '2026-12-26'
    New-Item -ItemType Directory -Force -Path $sub | Out-Null
    [System.IO.File]::WriteAllText((Join-Path $sub '2026-12-26_001.mp4'), 'sliced-video')

    # Obsolete SliceIt artifacts (MUST BE REMOVED!)
    [System.IO.File]::WriteAllText((Join-Path $tmpDir 'SliceIt_old.exe'), 'old')
    [System.IO.File]::WriteAllText((Join-Path $tmpDir 'SliceIt.pdb'), 'pdb')
    [System.IO.File]::WriteAllText((Join-Path $tmpDir 'sliceit_progress.txt'), 'tmp')
    [System.IO.File]::WriteAllText((Join-Path $tmpDir 'leftover.sliceit.tmp'), 'tmp')
    Copy-Item $appExe (Join-Path $tmpDir 'legacy_sliceit_copy.exe')

    $rep = [SliceItSetup.SmartUpdater]::AnalyzeFolder($tmpDir, $mf, $true)
    Write-Host ("Scan 1 -> UpToDate={0}, NeedUpdate={1}, Obsolete={2}, ProtectedFiles={3}, ProtectedDirs={4}" -f `
        $rep.UpToDateCount, $rep.NeedInstallCount, $rep.ObsoleteCount, $rep.ProtectedUserCount, $rep.ProtectedSubfolders)

    if ($rep.UpToDateCount -ne 0)      { throw "Expected 0 UpToDate, got $($rep.UpToDateCount)" }
    if ($rep.NeedInstallCount -ne 1)   { throw "Expected 1 NeedInstall, got $($rep.NeedInstallCount)" }
    if ($rep.ObsoleteCount -ne 5)      { throw "Expected 5 Obsolete, got $($rep.ObsoleteCount)" }
    if ($rep.ProtectedUserCount -ne 6) { throw "Expected 6 ProtectedUser files, got $($rep.ProtectedUserCount)" }
    if ($rep.ProtectedSubfolders -ne 1){ throw "Expected 1 ProtectedSubfolder, got $($rep.ProtectedSubfolders)" }

    # === Scenario 5: Corrupted SHA-256 rejects file, leaves 0 .part leftovers & live folder untouched ===
    $badSrc = Join-Path $tmpDir 'vacation_4k.mp4'
    $dstExe = Join-Path $tmpDir 'SliceIt.exe'
    $expectedSha = $mf.files[0].sha256
    $okBad = [SliceItSetup.SmartUpdater]::DownloadAndVerify($badSrc, $dstExe, $expectedSha, $null)
    if ($okBad) { throw "DownloadAndVerify should have REJECTED mismatched SHA-256!" }
    if (Get-ChildItem $tmpDir -Filter '*.sliceit.part') { throw "Temp .sliceit.part file was left behind!" }
    if ((Get-Content $dstExe -Raw) -ne 'old-binary-bytes') { throw "Live file was modified on bad SHA-256!" }
    Write-Host "[5/8] SHA-256 tamper rejection (0 .part leftovers, live file untouched): OK" -ForegroundColor Green

    # === Scenario 6: Simulated mid-swap failure (locked file) triggers FULL atomic rollback ===
    $swapLive = Join-Path $tmpDir '_swap_live'
    $swapStg  = Join-Path $tmpDir '_swap_stg'
    New-Item -ItemType Directory -Force -Path $swapLive, $swapStg | Out-Null
    [System.IO.File]::WriteAllText((Join-Path $swapLive 'a.bin'), 'OLD-A')
    [System.IO.File]::WriteAllText((Join-Path $swapLive 'b.bin'), 'OLD-B')
    [System.IO.File]::WriteAllText((Join-Path $swapStg  'a.bin'), 'NEW-A')
    [System.IO.File]::WriteAllText((Join-Path $swapStg  'b.bin'), 'NEW-B')

    # Hold exclusive lock on b.bin so Phase A moves a.bin to .rollback, then fails on b.bin
    $lockStream = [System.IO.File]::Open((Join-Path $swapLive 'b.bin'), [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
    $threw = $false
    try {
        [SliceItShared.UpdateConfig]::SwapWithRollback($swapLive, $swapStg, [string[]]@('a.bin', 'b.bin'), '2.4')
    } catch {
        $threw = $true
    } finally {
        $lockStream.Dispose()
    }
    if (-not $threw) { throw "SwapWithRollback should have failed when b.bin was locked!" }
    if ((Get-Content (Join-Path $swapLive 'a.bin') -Raw) -ne 'OLD-A' -or (Get-Content (Join-Path $swapLive 'b.bin') -Raw) -ne 'OLD-B') {
        throw "CRITICAL: Rollback left hybrid/corrupted files!"
    }
    if (Get-ChildItem $swapLive -Directory -Filter '.rollback-*') { throw "Rollback directory was not cleaned up!" }

    # Now retry swap with lock released -> must succeed atomically
    [SliceItShared.UpdateConfig]::SwapWithRollback($swapLive, $swapStg, [string[]]@('a.bin', 'b.bin'), '2.4')
    if ((Get-Content (Join-Path $swapLive 'a.bin') -Raw) -ne 'NEW-A' -or (Get-Content (Join-Path $swapLive 'b.bin') -Raw) -ne 'NEW-B') {
        throw "Clean SwapWithRollback did not move new files!"
    }
    Remove-Item $swapLive, $swapStg -Recurse -Force
    Write-Host "[6/8] Mid-swap failure rollback (locked file -> full restore -> clean retry): OK" -ForegroundColor Green

    # === Scenario 7: Disk space guard, WaitForProcessExit, and stale updates\* cleanup ===
    $avail = 0L
    if (-not [SliceItShared.UpdateConfig]::HasEnoughFreeSpace($tmpDir, 1024 * 1024, [ref]$avail)) { throw "HasEnoughFreeSpace false negative" }
    if ([SliceItShared.UpdateConfig]::HasEnoughFreeSpace($tmpDir, [long]::MaxValue, [ref]$avail))  { throw "HasEnoughFreeSpace false positive" }

    $updRoot = Join-Path $tmpDir '_updates_root'
    $staleDir = Join-Path $updRoot 'v2.4-stale1'
    $keepDir  = Join-Path $updRoot 'v2.5-active'
    New-Item -ItemType Directory -Force -Path $staleDir, $keepDir | Out-Null
    [SliceItShared.UpdateConfig]::CleanupOldUpdateDirs($updRoot, $keepDir)
    if (Test-Path $staleDir)       { throw "Stale update folder was not cleaned!" }
    if (-not (Test-Path $keepDir)) { throw "Active keepDir was mistakenly removed!" }
    Remove-Item $updRoot -Recurse -Force

    $child = Start-Process -FilePath 'cmd.exe' -ArgumentList '/c exit 0' -WindowStyle Hidden -PassThru
    [SliceItShared.UpdateConfig]::WaitForProcessExit($child.Id, 5000)
    if (-not $child.HasExited) { throw "WaitForProcessExit did not wait for child process!" }
    Write-Host "[7/8] Disk space 2.5x check, stale updates cleanup & WaitForProcessExit: OK" -ForegroundColor Green

    # === Scenario 8: Valid staging update, obsolete cleanup, user media/docs/settings 100% intact, Re-scan UpToDate ===
    $okGood = [SliceItSetup.SmartUpdater]::DownloadAndVerify($appExe, $dstExe, $expectedSha, $null)
    if (-not $okGood) { throw "DownloadAndVerify failed for valid SliceIt.exe!" }

    $removed = [SliceItSetup.SmartUpdater]::ApplyObsoleteCleanup($rep, $null)
    if ($removed -ne 5) { throw "Expected 5 obsolete files deleted, got $removed" }

    foreach ($keep in @('SliceIt.exe','settings.json','vacation_4k.mp4','family_photo.jpg','podcast.mp3','contract.pdf','notes.txt','custom_project.xyz','2026-12-26\2026-12-26_001.mp4')) {
        if (-not (Test-Path (Join-Path $tmpDir $keep))) { throw "CRITICAL: Protected file missing -> $keep" }
    }
    foreach ($gone in @('SliceIt_old.exe','SliceIt.pdb','sliceit_progress.txt','leftover.sliceit.tmp','legacy_sliceit_copy.exe')) {
        if (Test-Path (Join-Path $tmpDir $gone)) { throw "Obsolete file still exists -> $gone" }
    }

    $rep2 = [SliceItSetup.SmartUpdater]::AnalyzeFolder($tmpDir, $mf, $true)
    Write-Host ("Scan 2 -> UpToDate={0}, NeedUpdate={1}, Obsolete={2}, ProtectedFiles={3}" -f `
        $rep2.UpToDateCount, $rep2.NeedInstallCount, $rep2.ObsoleteCount, $rep2.ProtectedUserCount)
    if ($rep2.UpToDateCount -ne 1 -or $rep2.NeedInstallCount -ne 0 -or $rep2.ObsoleteCount -ne 0) {
        throw "Re-scan after update did not show clean UpToDate state!"
    }
    Write-Host "[8/8] Safe cleanup (media/docs/settings/folders intact, obsolete cleaned, UpToDate): OK" -ForegroundColor Green
    Write-Host "ALL 8 UPDATER MATRIX TESTS PASSED!" -ForegroundColor Green
}
finally {
    if (Test-Path $tmpDir) { Remove-Item $tmpDir -Recurse -Force -ErrorAction SilentlyContinue }
}
