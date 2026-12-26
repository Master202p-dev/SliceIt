# SliceIt Changelog

> [🇷🇺 Русский](CHANGELOG.md) | 🇬🇧 **English**

All notable changes to **SliceIt** and the open-source **SliceItSetup** updater.
Interactive Devlog with filters: https://Master202p-dev.github.io/SliceIt/?lang=en#vlog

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
