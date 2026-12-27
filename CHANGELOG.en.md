# SliceIt Changelog

> [🇷🇺 Русский](CHANGELOG.md) | 🇬🇧 **English**

All notable changes to **SliceIt** and the open-source **SliceItSetup** updater.
Interactive Devlog with filters: https://Master202p-dev.github.io/SliceIt/?lang=en#vlog

## [2.3.0] — 2026-12-27
### Apple macOS / iOS Motion, Geometry & Color Polish
- **Spring-sliding `RU | EN` pill** in both `SliceIt.exe` and `SliceItSetup.exe` title bars, directional horizontal wizard transitions in the installer, and **macOS horizontal shake** on invalid part size or folder name input.
- **WCAG AA contrast & Apple geometry:** upgraded Primary button gradient (`#1C82F5` → `#0066D6`) and caption opacities to WCAG AA (`≥ 4.5:1`), added top **Specular Rim** glass borders, concentric corner radii, and **tabular numerals** (`tabular-nums`) across all live counters and progress labels.
- **Accessibility & GPU smoothness:** added Windows Reduced Motion support (`ClientAreaAnimation`), switched scrollbar thumb hover from layout `Width` to GPU `ScaleX`, and added `prefers-reduced-motion`, hidden-tab orb pause, and subtle 3D window tilt on the website.

### Fixed
- **Atomic single-file copy:** copies to run-scoped `.sliceit.<runId>.part` before atomic `File.Move`, eliminating cancel-and-restart file collisions.
- **Instant FFmpeg download abort:** closing the app or cancelling immediately aborts the active `HttpWebRequest` and removes temp zip files.
- **Non-destructive queue insertion:** adding videos inserts into sorted positions instead of `_items.Clear()`, preserving selection and avoiding re-flashing existing rows.
- **Rapid reopen race fix** on modals, HUD toasts, and pin badge (`Tag`-guarded `Completed` callbacks + `EaseIn` exits).
- **Full queue status relocalization** on `RU | EN` switch, GDI `try/finally` disposal in `DateIcon.cs`, removal of obsolete `winget` dead code, and proper pluralization on the website.

## [2.2.1] — 2026-12-26
### Fixed & Improved
- **Fixed `"ffprobe not found"` / `"ffmpeg not found"`** error after installation or when launching portable `SliceIt.exe`.
- **Deep FFmpeg auto-discovery (`src/FfmpegHelper.cs`):** checks app folder, `%APPDATA%\SliceIt\bin`, fresh Windows Registry `PATH` (`HKCU` / `HKLM`, fixing stale inherited `PATH` after setup), `WinGet Links` / `WinGet Packages`, `Scoop`, `Chocolatey`, and common install locations.
- **Built-in 1-click direct FFmpeg downloader (zero `winget` dependency):** both `SliceItSetup.exe` and `SliceIt.exe` can download the official static FFmpeg archive over HTTPS (with GitHub mirror fallback), extract only `ffmpeg.exe` + `ffprobe.exe` with live progress, and immediately continue your queue (no admin rights needed inside `SliceIt.exe`).

## [2.2.0] — 2026-12-26
### New
- Full bilingual support: **Russian (primary default)** + **English** across the entire ecosystem.
- **Step-1 Language Picker** in `SliceItSetup.exe` (plus top-bar `RU | EN` toggle) that automatically persists and forwards the selected language to SliceIt.
- Live `RU | EN` segmented toggle in the `SliceIt.exe` title bar — translates the entire UI, modals, folder picker, statuses, and toasts instantly with zero restart.
- Calendar folder icons support English month headers (`JAN…DEC`) when English is selected.
- Bilingual Apple-style website & devlog (`RU | EN` header toggle, `?lang=en` support) and English GitHub docs (`README.en.md`, `CHANGELOG.en.md`).

## [2.1.0] — 2026-12-26
### New
- Complete Apple macOS/iOS redesign: macOS traffic lights (close, minimize, always-on-top pin), animated iOS switches, spring segmented preset control, floating HUD toasts, and a sticky bottom action dock.
- Open-source smart incremental installer & updater (`SliceItSetup.exe`): SHA-256 verification, delta downloads, obsolete SliceIt artifact cleanup, and strict protection for personal videos, photos, audio, documents, and subfolders.
- Built-in update checker in the About card.
- Row hover `×` removal, double-click reveal in Explorer, Open Output Folder button, hotkeys (`Ctrl+O`, `Ctrl+V`, `Ctrl+Enter`, `Esc`), Windows taskbar progress, and completion sound/flash.
- Animated landing page & devlog (`docs/`).

### Performance
- 4-thread parallel `ffprobe` queue scanning.
- Faster single-file copying (`SequentialScan`, 4 MB buffer, pre-allocation, live MB/s speed).
- `-hwaccel auto` GPU decoding with automatic CPU decode fallback.
- Input debouncing for smooth typing.

### Fixed
- Critical bug where cancelling a subsequent video could delete completed parts from an earlier video in the same date folder.
- UI freezes during keyframe probing and part duration measurement (moved to background threads).
- Partial file leaks and race conditions when cancelling/closing during copy.
- `h264_nvenc` crash on 10-bit input videos (`-pix_fmt yuv420p`).
- `ffprobe` hang protection, real `ffmpeg` stderr error display, safe folder recursion, and `DateIcon.cs` GDI handle disposal.

## [2.0.0] — 2026-03-05
- First native C# / WPF release with Acrylic/Mica styling.
- Automatic date folders with custom seasonal calendar icons.
- Greedy fill-to-limit splitting and pre-flight free disk space check.
- `SliceItSetup.exe` installer.
