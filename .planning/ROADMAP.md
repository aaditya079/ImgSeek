# Roadmap: ImgSeek

## Overview

Release and engineering roadmap for the offline Windows OCR desktop and CLI image search utility.

---

### Milestone: v2.5.1 Portable WPF & CLI Baseline (Completed)

Goal: Deliver a single-file `.NET 8` WPF + CLI OCR search application with grouped keyword sections, ReDoS-safe regex matching, and HTML gallery export.

#### Phase 1: Core OCR & Gallery Engine
- [x] **CORE-01**: Multi-threaded `Windows.Media.Ocr` scanner (`OcrScannerCore.cs`) with grouped results, `500ms` regex timeout guard, and standalone HTML gallery generation.
- [x] **CLI-01**: Hybrid `Program.cs` CLI mode (`-c`, `-r`, `-a`, `-l`, `-t`) and `SearchImagesByName.bat` launcher.

---

### Milestone: v2.6.0 UX Overhaul, Inline AND Operator & Repo Professionalization (Completed)

Goal: Modernize the WPF UI with an accessible dark theme and in-app lightbox, add inline `&` AND query semantics across GUI and CLI, and establish professional documentation and CI.

#### Phase 2: UI/UX, Accessibility & Preview Lightbox
- [x] **UI-01**: Overhaul UI to cohesive dark-slate + `#8B5CF6` violet theme with crisp vector `Path` icons and WCAG AA contrast (`95a2cb3`).
- [x] **UI-02**: Add in-app Quick-Preview Lightbox (`←` / `→` navigation, `Copy Path`, `Open Default App`), drag-and-drop overlay, inline Clear buttons, and 3.5s auto-dismissing toasts (`95a2cb3`).
- [x] **A11Y-01**: Add keyboard focus rings (`IsKeyboardFocused`), `AutomationProperties.Name`, and keyboard shortcuts (`Ctrl+F`, `Ctrl+O`, `Enter`/`Space`, `Esc`) (`95a2cb3`).

#### Phase 3: Query Engine & Versioning
- [x] **QUERY-01**: Add inline `&` (AND) operator for multi-term matching within a single image in both GUI and CLI (`4ac0fd7`).
- [x] **REL-01**: Bump `ImgSeek.csproj` version to `2.6.0` (`d430814`).

#### Phase 4: Documentation & Repository Standards
- [x] **DOC-01**: Document inline `&` AND operator and overhaul `README.md` for `v2.6.0` with accurate CLI flags, syntax table, and keyboard shortcuts (`93f6f04`, `6a0edb2`).
- [x] **REPO-01**: Add `.editorconfig`, `.github/workflows/build.yml`, `CHANGELOG.md`, `CONTRIBUTING.md`, and complete `ImgSeek.csproj` package metadata (`90fed9a`).

---

### Milestone: v2.6.1+ Distribution & Automated Testing (Next)

Goal: Publish signed/portable `v2.6.0` release binaries and introduce unit/integration tests for query parsing and CLI options.

- [ ] **Phase 5: Release Tag & Artifact Publish** - Publish self-contained `win-x64` `ImgSeek.exe` release for `v2.6.0` on GitHub Releases and verify CI green on `windows-latest`.
- [ ] **Phase 6: Query & CLI Test Suite** - Add xUnit/MSTest tests covering `;`/`,` OR + `&` AND clause parsing, regex timeout handling, and CLI flag parsing.
