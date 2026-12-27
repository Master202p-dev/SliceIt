<p align="right">
  <a href="README.md">🇷🇺 Русский</a> &nbsp;|&nbsp; <strong>🇬🇧 English</strong>
</p>

# SliceIt

**Fast native Windows app with frosted glassmorphism and 144+ FPS spring physics** (open source) for lossless video splitting to a target GB limit, automatic date-based calendar folders, and smart SHA-256 incremental updates.

- **Website & Devlog (English):** https://Master202p-dev.github.io/SliceIt/?lang=en
- **Download Smart Installer / Updater (RU / EN):** https://github.com/Master202p-dev/SliceIt/releases/latest

![SliceIt](docs/assets/preview-app-en.png)

## Features

- **Bilingual UI (Russian primary + English)** — choose your language on Step 1 of `SliceItSetup.exe` (cards + header segment) or switch live anytime inside `SliceIt.exe` (including calendar folder icons: `JAN…DEC` / `ЯНВ…ДЕК`).
- **144+ FPS Motion & Spring Follow Window Physics** — unlocked 60 FPS cap, silky Spring Follow dragging, smooth open/minimize/close lifecycle, and right-aligned `Glass Circles` (`28×28 px`) window controls.
- **Lossless stream-copy splitting (`-c copy`)** — packs parts tightly under your chosen GB limit (0.5 / 1 / 2 / 3.5 / 4 GB or custom) in seconds with 100% original quality.
- **Custom Date Calendar Folders** — automatically groups clips by recording date and renders a seasonal calendar icon (`folder.ico` + `desktop.ini`) directly in Windows Explorer.
- **Exact GPU Mode (NVENC)** — hardware-accelerated decoding (`-hwaccel auto`) with 10-bit input support (`-pix_fmt yuv420p`) and automatic software decode fallback.
- **Originals Never Modified** — source videos are read-only; free disk space is verified before processing begins.
- **Smart Open-Source Installer & Updater (`SliceItSetup.exe`)**:
  - Verifies **SHA-256** of installed files and downloads only missing or changed binaries.
  - Classifies extra files in the target folder with safety-first rules: **personal videos, photos, audio, documents, unknown files, and subfolders are strictly protected** and never touched.
  - Cleans **only** verified obsolete artifacts from previous SliceIt versions.
  - Works both online (via `manifest.json`) and 100% offline.

## Build from Source (No Visual Studio Required)

Works out of the box on Windows 10/11 using the built-in .NET Framework 4.x compiler:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Run the automated updater safety & SHA-256 test suite:

```powershell
powershell -ExecutionPolicy Bypass -File .\test-updater.ps1
```

## Links & Transparency

- Live website & Devlog: https://Master202p-dev.github.io/SliceIt/?lang=en
- Changelog: [CHANGELOG.en.md](CHANGELOG.en.md) · [Русский Changelog](CHANGELOG.md)
- Smart updater & file safety classifier source: [src/Installer.cs](src/Installer.cs)

## License

[MIT License](LICENSE)
