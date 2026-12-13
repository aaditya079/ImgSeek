# ImgSeek

## What This Is

A fast, 100% offline Windows 10/11 desktop (WPF) and CLI utility built on `.NET 8` that searches local image folders (screenshots, receipts, scanned documents, photos) for names, keywords, or regular expressions using the native `Windows.Media.Ocr` engine—packaged as a single portable `win-x64` executable with zero cloud uploads and zero external API keys.

## Core Value

- **100% Offline Hardware OCR**: Multi-threaded local scanning via `Windows.Media.Ocr` with configurable language tags (`--lang`) and worker concurrency (`--threads`).
- **Expressive Query Engine**: Supports **OR** (`;`, `,`), inline **AND** (`&`, e.g. `Aadi & Nyte; Reze`), global `--match-all`, case sensitivity, and ReDoS-protected Regex (`500ms` timeout).
- **Hybrid Desktop + CLI**: Double-clicking launches the accessible dark-slate WPF UI (`#8B5CF6` violet accent, drag-and-drop overlay, quick-preview lightbox, keyboard shortcuts); passing arguments runs headless CLI mode.
- **Rich Local Exports**: Copy matched paths, bulk-copy matched files, export CSV/JSON, or generate a standalone HTML gallery (with one-click copy `.bat`).

## Architecture

```
ImgSeek/
├── Program.cs                 # Hybrid entry point (CLI argument parser + WPF bootstrap)
├── App.xaml / App.xaml.cs     # WPF Application lifecycle
├── MainWindow.xaml / .cs      # Dark UI, drag-drop zone, quick-preview lightbox, shortcuts, exports
├── OcrScannerCore.cs          # Multi-threaded Windows.Media.Ocr scanner & HTML gallery generator
├── SearchImagesByName.bat     # Interactive terminal CLI wrapper
├── ImgSeek.csproj             # .NET 8 (net8.0-windows10.0.19041.0) single-file win-x64 config
└── .github/workflows/build.yml # Windows CI build (dotnet restore + Release build)
```

### Key Technologies
- **Framework**: `.NET 8` (`net8.0-windows10.0.19041.0`, WPF `UseWPF=true`)
- **OCR Engine**: Built-in `Windows.Media.Ocr`
- **Packaging**: `PublishSingleFile=true`, `RuntimeIdentifier=win-x64`, `IncludeNativeLibrariesForSelfExtract=true`
- **CI**: GitHub Actions (`windows-latest` Release build on `main` pushes/PRs)

## License & Attribution

- **License**: MIT
- **Author**: Aaditya Srinivasan (`aaditya079`)
- **Repository**: `https://github.com/aaditya079/ImgSeek`
