# Contributing to ImgSeek

Thanks for your interest in contributing to **ImgSeek**!

## Prerequisites

- **Windows 10 or 11** (required for `Windows.Media.Ocr` WinRT APIs and WPF)
- **.NET 8 SDK** (`10.0.19041.0` Windows SDK target)
- At least one Windows OCR language pack installed (*Settings → Time & Language → Language & Region*)

## Local Development

```powershell
git clone https://github.com/aaditya079/ImgSeek.git
cd ImgSeek
dotnet build ImgSeek.csproj -c Release
```

To build the standalone portable executable:

```powershell
dotnet publish ImgSeek.csproj -c Release -r win-x64 --self-contained true
```

## Pull Request Guidelines

1. Follow the formatting rules in `.editorconfig`.
2. Ensure `dotnet build ImgSeek.csproj -c Release` passes with **0 warnings and 0 errors**.
3. Keep all OCR processing 100% offline—do not introduce external network calls or telemetry.
4. Update `README.md` and `CHANGELOG.md` if you add or change user-facing flags or shortcuts.
