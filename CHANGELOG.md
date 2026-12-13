# Changelog

All notable changes to **ImgSeek** are documented in this file.

## [3.0.0] - 2026-12-13

### Added
- **Full Cross-Platform Support (Windows, macOS, Linux)** by porting the desktop UI from WPF to **Avalonia 11** and multi-targeting `net8.0-windows10.0.19041.0` + `net8.0`.
- **Cross-Platform OCR Backend** in `OcrScannerCore.cs`: uses native `Windows.Media.Ocr` on Windows and `tesseract` CLI on macOS & Linux.
- **Cross-Platform CI Matrix** in `.github/workflows/build.yml` (`windows-latest`, `macos-latest`, `ubuntu-latest`).

## [2.6.0] - 2026-12-13

### Added
- **Inline `&` (AND) operator** in both GUI and CLI (`Aadi & Nyte; Reze` matches images containing both `Aadi` and `Nyte`, or `Reze`).
- **In-app Quick-Preview Lightbox** with `Prev` / `Next` navigation (`←` / `→`), `Copy Path`, and `Open Default App`.
- **Drag-and-drop folder overlay** and inline **Clear** buttons on folder and keyword inputs.
- **Keyboard shortcuts**: `Ctrl+F` (search), `Ctrl+O` (browse), `Enter`/`Space` (preview card), `Esc` (close preview / cancel scan / dismiss banner).
- **Auto-dismissing info toasts** (3.5s) and full keyboard focus rings (`IsKeyboardFocused`) with `AutomationProperties.Name`.
- **GitHub Actions CI**, `.editorconfig`, `CONTRIBUTING.md`, and `CHANGELOG.md`.

### Changed
- Overhauled UI to a cohesive dark-slate theme (`#8B5CF6` violet accent) with crisp vector `Path` icons and WCAG AA text contrast.
- Fixed CLI flags documentation in `README.md` and `ImgSeek.csproj` typo in `SearchImagesByName.bat`.

## [2.5.1] - 2026-07-19
- Previous portable WPF + CLI release with grouped keyword results, regex timeout protection, and HTML gallery export.
