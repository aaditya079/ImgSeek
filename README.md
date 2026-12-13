# ImgSeek

![ImgSeek Banner](imgseek_github_banner.png)

<div align="center">

[![Download ImgSeek](https://img.shields.io/badge/Download-ImgSeek%20(v3.1.0)-8B5CF6?style=for-the-badge)](https://github.com/aaditya079/ImgSeek/releases/latest)
[![Platforms](https://img.shields.io/badge/Windows%20%7C%20macOS%20%7C%20Linux-0F172A?style=for-the-badge)](https://github.com/aaditya079/ImgSeek)
[![Offline](https://img.shields.io/badge/100%25%20Offline-Local%20OCR-10B981?style=for-the-badge)](https://github.com/aaditya079/ImgSeek)

</div>

**ImgSeek** is a fast, 100% offline **Windows, macOS, and Linux** desktop & CLI utility (built with **Avalonia UI** & .NET 8) that searches local folders of images (screenshots, receipts, scanned docs, photos) for any name, keyword, or regex.

Zero cloud uploads. Zero API keys.

---

## Features

- **Cross-Platform Native UI & CLI** — Runs on **Windows 10/11** (`Windows.Media.Ocr`), **macOS** (native **Apple Vision** `VNRecognizeTextRequest` + `tesseract` fallback), and **Linux** (`tesseract`).
- **SQLite OCR Index Cache & Recent Folders** — Caches OCR text in `index.db` keyed by `(path, size, mtime, lang)` for instant repeat searches, plus quick-pick chips for your last 5 scanned folders.
- **PDF Search & OCR Snippets** — Searches `.pdf` files alongside images (including scanned PDFs on Windows) and shows matched text snippets on cards and in the Quick-Preview Lightbox.
- **Lazy Thumbnail Decoding & Paging** — Bounded async thumbnail decoding and 60-card section paging keep RAM flat on thousands of matches.
- **Flexible Query Syntax** — Combine **OR** (`;`, `,`) and **AND** (`&`) operators in the same search, or switch to **Regex** (`500ms` ReDoS timeout protected) and **Match Case**.
- **In-App Quick-Preview Lightbox** — Click any result card to inspect full-size inside ImgSeek, step through matches with `←` / `→`, copy the path, or open in your default viewer.
- **Drag & Drop + Multi-Folder** — Drop folders directly onto the window (with live dropzone overlay) or enter multiple `;`-separated paths.
- **Export & Bulk Actions** — Copy all paths, bulk-copy matched images to a destination folder, export to **CSV** / **JSON**, or generate a standalone **HTML Gallery** (with one-click copy `.bat`).
- **Accessible Dark UI** — Unified `#8B5CF6` violet/slate interface with vector icons, WCAG AA contrast, keyboard navigation, and auto-dismissing status toasts.

---

## Query Syntax

| Query | Behavior |
| :--- | :--- |
| `invoice` | Images containing `invoice` (case-insensitive by default) |
| `invoice; receipt` | Images containing `invoice` **OR** `receipt` (grouped into separate sections) |
| `Aadi & Nyte` | Images where **both** `Aadi` **AND** `Nyte` appear in the same image |
| `Aadi & Nyte; Reze` | Images containing (`Aadi` **AND** `Nyte`) **OR** `Reze` |
| `INV-\d{4}` *(with Use Regex)* | Matches regex pattern with 500ms timeout guard |

---

## Keyboard Shortcuts

| Shortcut | Action |
| :--- | :--- |
| `Ctrl + F` | Focus search box |
| `Ctrl + O` | Browse for folder |
| `Enter` *(in search box)* | Start scan |
| `Enter` / `Space` *(on card)* | Open in-app preview lightbox |
| `←` / `→` *(in preview)* | Previous / Next matched image |
| `Esc` | Close preview → Cancel active scan → Dismiss banner |

---

## Quick Start

### 1. Desktop App (Portable `.exe`)
1. Download **`ImgSeek.exe`** from the [**Latest Release**](https://github.com/aaditya079/ImgSeek/releases/latest).
2. Double-click `ImgSeek.exe` (no `.NET` runtime install required).
3. Drag & drop a folder (or click **Browse**), type your query, and press **Enter**.

### 2. Command-Line Mode (CLI)
`ImgSeek.exe` automatically runs in CLI mode when arguments are passed:

```powershell
ImgSeek.exe "<image-folder>" "<search-term>" [output.html] [options]
```

**Options:**
- `-c`, `--case-sensitive` — Case-sensitive matching
- `-r`, `--regex` — Treat search term as a regular expression
- `-a`, `--match-all` — Require all keywords to match (global AND)
- `-l`, `--lang <tag>` — OCR language tag (e.g. `en-US`, `de-DE`)
- `-t`, `--threads <num>` — Max concurrent OCR worker threads

**Examples:**
```powershell
# Search a folder for "Aadi & Nyte" and export an HTML gallery
ImgSeek.exe "C:\Users\me\Pictures" "Aadi & Nyte" matches.html

# Search multiple folders with regex, case-sensitive, 8 threads
ImgSeek.exe "D:\Receipts;D:\Invoices" "INV-\d{4}" -r -c -t 8
```

You can also run **`SearchImagesByName.bat`** for an interactive terminal prompt.

---

## Build from Source

Requires **.NET 8 SDK**:

```bash
git clone https://github.com/aaditya079/ImgSeek.git
cd ImgSeek

# Windows (GUI + CLI with built-in Windows OCR)
dotnet publish ImgSeek.csproj -f net8.0-windows10.0.19041.0 -c Release -r win-x64 --self-contained true

# macOS (Apple Silicon) — requires: brew install tesseract
dotnet publish ImgSeek.csproj -f net8.0 -c Release -r osx-arm64 --self-contained true

# Linux (x64) — requires: sudo apt install tesseract-ocr
dotnet publish ImgSeek.csproj -f net8.0 -c Release -r linux-x64 --self-contained true
```

---

## Project Structure

| File | Purpose |
| :--- | :--- |
| `Program.cs` | Hybrid entry point (CLI argument parser + Avalonia boot) |
| `App.axaml` / `.cs` | Avalonia 11 application startup & Fluent dark theme |
| `MainWindow.axaml` / `.cs` | Cross-platform dark UI, preview lightbox, drag-and-drop, exports |
| `OcrScannerCore.cs` | Multi-threaded OCR scanner (`Windows.Media.Ocr` on Windows, `tesseract` on macOS/Linux) |
| `SearchImagesByName.bat` | Interactive Windows CLI wrapper script |
| `ImgSeek.csproj` | Multi-target .NET 8 Avalonia build config |

---

## License

MIT License — see [LICENSE](LICENSE).
