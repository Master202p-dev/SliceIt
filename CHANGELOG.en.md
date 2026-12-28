# SliceIt Changelog

> [🇷🇺 Русский](CHANGELOG.md) | 🇬🇧 **English**

All notable changes to **SliceIt** and the open-source **SliceItSetup** updater.
Interactive Devlog: https://Master202p-dev.github.io/SliceIt/?lang=en#vlog

## [2.5] — 2026-12-28
### New
- **GPU Funnel Warp window motion (380 ms, `src/FunnelWindowAnimator.cs`):** smooth S-curve funnel minimize into the taskbar and reverse emergence on open/restore (`Viewport3D` + `16×24` `MeshGeometry3D` over a DPI-aware snapshot with rounded dark glass backing matching Mica/Acrylic, `0%` idle CPU).
- **Zero-mix safe updater architecture:** glass update modal with 6 button states, no-cache manifest fetch (`?t=`, `NoCacheNoStore`) with strict `/vX.Y/` URL tag checks, numeric version comparison (`2.5 == 2.5.0`, downgrade guard), isolated `SliceItSetup.exe` download to `%LOCALAPPDATA%\SliceIt\updates\` with instant `req.Abort()`, `--dir`/`--pid`/`--target-ver` hand-off, `.staging-vX.Y` preparation, atomic `SwapWithRollback` with full automatic rollback on error, and post-swap `SHA-256` + `FileVersionInfo` verification.
- **Zero-admin installer (`asInvoker`):** `SliceItSetup.exe` now installs per-user into `%LOCALAPPDATA%\SliceIt`, creates user Start Menu / Desktop shortcuts, registers in `HKCU`, and checks free disk space (`2.5×`).
- **Unified `X.Y` versioning:** added single root `VERSION` file and `bump-version.ps1` (automatic `1.9 → 2.0` rollover); `build.ps1` and `release.ps1` read version strictly from `VERSION`.

### Improved
- **Native `1:1` cursor-locked window dragging (`DragMove`):** eliminated spring drag lag while keeping title bar controls cleanly clickable.
- **Smooth `150 ms` inactive-window fade (`0.45`) on right-aligned `Glass Circles`**, respecting Windows Reduced Motion across both C# and XAML.

## [2.4.1] — 2026-12-27
### Improved
- **Smooth `Alt+F4` and taskbar close (`src/SmoothWindowPhysics.cs`):** intercepts `Window.Closing` to run `AnimateClose()` (150 ms ease-in), blocks accidental close during active installation, and exits immediately on Windows `SessionEnding`.
- **Reduced Motion for XAML triggers (`LoadXamlWithMotion`):** automatically collapses hardcoded `ControlTemplate.Triggers` durations to `1 ms` when Windows animations are disabled.

### Fixed
- Refined devlog em-dash spacing (`padding-left: 20px`), cancelled overlapping timers on rapid clicks in `replayScan()`, and flattened the demo window's 3D tilt while hovering buttons in `docs/index.html`.
- Removed all remaining legacy third-party brand mentions in `RELEASE_MANUAL.md` (zero matches across the entire repository).

## [2.4.0] — 2026-12-27
### New
- **Unlocked 60 FPS cap → 144+ FPS (`src/SmoothWindowPhysics.cs`):** all transitions and **Spring Follow** window dragging (240 Hz substep, 0% idle CPU) run natively at the monitor's refresh rate.
- **Right-aligned `Glass Circles` (`28×28 px`) window controls** with crisp vector icons and colored hover glow, plus smooth open, minimize, restore, and close animations.
- **100% interactive buttons** across the app and installer: 5-phase spring physics, keyboard focus rings, and cursor-tracking `PointerSpotlight`.
- **Cleaner main header:** moved the `Russian | English` language toggle out of the main title bar into a quiet bottom row; upgraded `SliceItSetup.exe` header toggle to a concentric `28 px` neutral glass segment synchronized with Step-1 cards.
- **Editorial Master-Detail Devlog on the website:** clean single-release view with left version navigation and grouped lists (New / Improved / Fixed).

### Fixed
- Automatic system language detection on first launch when `settings.json` does not exist yet.
- Removed all third-party OS/brand references across docs, website, and changelogs.

## [2.3.0] — 2026-12-27
### Motion, Geometry & Color Polish
- Directional horizontal wizard step transitions in the installer and horizontal error shake (`ShakeElement`) on invalid part size or folder name input.
- **WCAG AA contrast & glass geometry:** upgraded Primary button gradient (`#1C82F5` → `#0066D6`) and caption opacities to WCAG AA (`≥ 4.5:1`), added top **Specular Rim** glass borders, concentric corner radii, and **tabular numerals** (`tabular-nums`).
- Windows Reduced Motion support (`ClientAreaAnimation`), scrollbar thumb switched from layout `Width` to GPU `ScaleX`, plus `prefers-reduced-motion` and hidden-tab ambient pause on the website.

### Fixed
- **Atomic single-file copy:** copies to run-scoped `.sliceit.<runId>.part` before atomic `File.Move`, eliminating cancel-and-restart file collisions.
- **Instant FFmpeg download abort:** closing the app or cancelling immediately aborts the active `HttpWebRequest` and removes temp zip files.
- **Non-destructive sorted queue insertion** instead of `_items.Clear()`, preserving selection and preventing row re-flash.
- Rapid reopen race fix on modals, HUD toasts, and pin badge (`Tag`-guarded `Completed` + `EaseIn` exits).
- Full queue status relocalization on language switch, GDI `try/finally` disposal in `DateIcon.cs`, and removal of dead `winget` code.

## [2.2.1] — 2026-12-26
### Fixed & Improved
- **Fixed `"ffprobe not found"` / `"ffmpeg not found"`** error after installation or portable runs.
- **Deep FFmpeg auto-discovery (`src/FfmpegHelper.cs`):** checks app folder, `%APPDATA%\SliceIt\bin`, fresh Windows Registry `PATH` (`HKCU` / `HKLM`), `WinGet Links` / `WinGet Packages`, `Scoop`, `Chocolatey`, and common install locations.
- **Built-in 1-click direct FFmpeg downloader (zero `winget` dependency):** both `SliceItSetup.exe` and `SliceIt.exe` download official static FFmpeg over HTTPS (with GitHub mirror fallback) and extract only `ffmpeg.exe` + `ffprobe.exe` without admin rights.

## [2.2.0] — 2026-12-26
### New
- Full bilingual support: **Russian (primary)** + **English** across the entire ecosystem.
- Step-1 language picker in `SliceItSetup.exe` automatically carried over to SliceIt.
- Live UI translation (modals, folder picker, statuses, toasts) with zero restart.
- Calendar folder icons support English month headers (`JAN…DEC`) when English is active.
- Bilingual website, devlog (`?lang=en`), and GitHub docs (`README.en.md`, `CHANGELOG.en.md`).

## [2.1.0] — 2026-12-26
### New
- Frosted glass UI redesign with spring toggle switches, segmented preset control with sliding pill, floating HUD toasts, and a sticky bottom action dock.
- Open-source smart incremental installer & updater (`SliceItSetup.exe`): SHA-256 verification, delta downloads, obsolete SliceIt artifact cleanup, and strict protection for personal videos, photos, audio, documents, and subfolders.
- Built-in update checker, row hover `×` removal, double-click reveal in Explorer, Open Output Folder button, hotkeys (`Ctrl+O`, `Ctrl+V`, `Ctrl+Enter`, `Esc`), Windows taskbar progress, and completion sound/flash.
- Landing page & update devlog (`docs/`).

### Performance
- 4-thread parallel `ffprobe` queue scanning.
- Faster single-file copying (`SequentialScan`, 4 MB buffer, pre-allocation, live MB/s speed).
- `-hwaccel auto` GPU decoding with automatic CPU decode fallback.

### Fixed
- Critical bug where cancelling a subsequent video could delete completed parts from an earlier video in the same date folder.
- UI freezes during keyframe probing, `h264_nvenc` crash on 10-bit inputs (`-pix_fmt yuv420p`), `ffprobe` timeouts, real `ffmpeg` stderr display, and `DateIcon.cs` GDI handle disposal.

## [2.0.0] — 2026-03-05
- First native C# / WPF release with Acrylic/Mica styling.
- Automatic date folders with custom seasonal calendar icons.
- Greedy fill-to-limit splitting and pre-flight free disk space check.
- `SliceItSetup.exe` installer.
