# Changelog

All notable changes to **ImgSeek** are documented in this file.

## [3.2.0] - 2026-12-13

### Added
- **SQLite FTS5 (`tokenize='trigram'`) Instant Search**: debounced search-as-you-type against indexed folders with BM25 relevance ranking.
- **Lightbox Word Bounding-Box Highlighting**: highlights matched words directly on the preview image (`Windows.Media.Ocr` bounding rects).
- **Live Folder Watch (`FolderWatchService`) & System Tray**: debounced `FileSystemWatcher` (`64KB` buffer) auto-indexes new/modified files in the background, plus `TrayIcon` menu.
- **Type, Date & Sort Controls**: filter by `All Types` / `Images` / `PDFs`, `Any Date` / `Last 7 Days` / `Last 30 Days`, and sort by `Relevance`, `Newest First`, or `Name A-Z`.
- **Index & Cache Manager Modal**: view `index.db` size & indexed count, **Prune Missing**, **Clear Cache**, ignored folder rules, and optional CLIP ONNX model status.

## [3.1.0] - 2026-12-13

### Added
- **Local SQLite OCR Index Cache** (`OcrCacheStore.cs`): caches `(path, size, mtime, lang, text)` in `index.db` so repeat searches run in milliseconds.
- **OCR Text Snippets**: displays matched context snippets directly on result cards, in CSV exports, and inside the Quick-Preview Lightbox.
- **Zero-Install macOS Apple Vision OCR**: uses `VNRecognizeTextRequest` via `/usr/bin/swift` on macOS (falling back to `tesseract` if unavailable).
- **PDF Support**: extracts embedded text from `.pdf` files cross-platform (`PdfPig`) and falls back to `Windows.Data.Pdf` + `Windows.Media.Ocr` for scanned PDFs on Windows.
- **Recent Folders & Lazy Paging**: quick-pick chips for the last 5 scanned folders, async bounded thumbnail decoding, and 60-card section paging for large result sets.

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
