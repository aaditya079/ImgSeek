# ImgSeek

![ImgSeek Banner](imgseek_github_banner.png)

<div align="center">

[![Download ImgSeek.exe](https://img.shields.io/badge/Download-ImgSeek.exe%20(v2.6.0)-8B5CF6?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/aaditya079/ImgSeek/releases/latest)
[![Platform](https://img.shields.io/badge/Windows-10%20%2F%2011-0F172A?style=for-the-badge)](https://github.com/aaditya079/ImgSeek)
[![Offline](https://img.shields.io/badge/100%25%20Offline-Windows%20OCR-10B981?style=for-the-badge)](https://github.com/aaditya079/ImgSeek)

</div>

**ImgSeek** is a fast, 100% offline Windows desktop & CLI utility that searches local folders of images (screenshots, receipts, scanned docs, photos) for any name, keyword, or regex using the native **`Windows.Media.Ocr`** engine.

Zero cloud uploads. Zero API keys. Single portable `.exe`.

---

## Features

- **100% Offline Hardware OCR** — Powered by Windows `Windows.Media.Ocr` with multi-threaded scanning.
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

Requires **.NET 8 SDK** on Windows 10/11 (SDK `10.0.19041.0+`):

```powershell
git clone https://github.com/aaditya079/ImgSeek.git
cd ImgSeek
dotnet publish -c Release -r win-x64 --self-contained true
```

---

## Project Structure

| File | Purpose |
| :--- | :--- |
| `Program.cs` | Hybrid entry point (CLI argument parser + WPF boot) |
| `MainWindow.xaml` / `.cs` | WPF dark UI, preview lightbox, drag-and-drop, exports |
| `OcrScannerCore.cs` | Multi-threaded `Windows.Media.Ocr` scanner & HTML gallery builder |
| `SearchImagesByName.bat` | Interactive CLI wrapper script |
| `ImgSeek.csproj` | .NET 8 single-file Windows x64 build config |

---

## License

MIT License — see [LICENSE](LICENSE).
