---
name: pagelet-dev
description: Pagelet repo layout, architecture constraints, conventions, build/test/perf commands. Trigger when writing, reviewing, building or testing Pagelet code.
---

# Pagelet development

Native AOT + raw Win32 PDF reader on MuPDF. Requirements, budgets and milestones: `docs/PRD.md`.

## Layout

```
native/                        C wrapper around MuPDF; build.sh downloads the pinned release and builds both
  pagelet_mupdf.h              the whole surface the app sees; Native/MuPdf.cs mirrors it
src/Pagelet/                   the app (single WinExe project, feature folders)
tests/Pagelet.Tests/           unit tests
tests/Pagelet.Integration.Tests/  real MuPDF and files
tests/Pagelet.Perf.Tests/      BenchmarkDotNet benchmarks + footprint budget tests
tests/Shared/                  TestPdf writes PDFs by hand; Pdfs/ holds fixtures it can't make (encrypted)
tools/compare-readers.ps1      Pagelet vs Okular vs SumatraPDF
tools/make-icons.ps1          assets/icon.ico from assets/logo.svg
```

## Rules

- Every MuPDF call sits inside `fz_try` in the C wrapper and returns a status. An error outside `fz_try` exits the process; one crossing C# frames corrupts it.
- One thread at a time per `PdfDocument`: `DocumentWorker` owns it. The UI only calls `Want` (tiles, most important first) and `Collect`, and never waits.
- `Viewer/`: `PageLayout`, `Viewport`, `TileGrid`, `TileCache`, `RowList` are plain logic without Win32; `MainWindow` routes messages (`.Tabs.cs`: tabs, reloading, passwords; `.Frame.cs`: title bar, full screen); `DocumentView` is one document, shown as a tab.
- Restored tabs have a deferred `DocumentWorker`: it starts with `Load`, when the tab is first activated.
- All tabs share one `TileCache`; `TileKey.Document` tells them apart. Painting starts two timers that free memory once nothing was drawn for a while (`FreeMemory`). Call `DocumentView.Rest` when a document goes out of sight, so its worker drops decoded pictures.
- `TitleBar`, `TopBar`, `Sidebar` compute their layout from sizes alone, for drawing and hit-testing alike. The window has no Windows title bar: `HitTest` tells Windows which part is which.
- A changed file (`FileWatch`) opens in a second `DocumentView` that replaces the old one once it is readable.
- `App/SingleInstance`: a second copy hands its paths to the first and exits. `PAGELET_HOME` gives a copy its own settings, logs and instance; anything that starts the exe in a test or script must set it.
- `Selection/`, `Search/`, `Navigation/`: `PageText` (letters and boxes of a page), `TextMatcher`, `SearchResults`, `History` are plain logic; `TextLayer` ties them to one document. `PagePointer` decides between selecting and moving the page.
- Changes to a document go through `DocumentWorker.Edit`: a queue of its own, served before everything else and never interrupted. Each is one step of MuPDF's journal, which is the undo history. `AnnotationLayer` ties annotations to one document.
- An edited page raises `TileKey.Edition`; its old picture stays on screen until the new one is ready.
- The worker serves requests (`Want`) next; long jobs (copy, measure, search) are iterators that run one small step at a time in between and repeat a step that was interrupted.
- Only addresses that pass `PageLink.IsSafe` may reach `Shell.OpenInBrowser`. Tests must not open a browser or a dialog or touch the user's clipboard: `MainWindow` gets them as `WindowActions`.
- `dark_paper` in `native/page_render.c` must match `Palette.DarkPaper`.
- Saving never touches the original until a verified copy replaces it (`Saving/PdfSaver.cs`).
- Changes kept outside the PDF (`Saving/ChangeStore.cs`) are the bytes an incremental save would append, keyed by the PDF's length and hash. `native/file_stream.c` opens PDF + bytes as one file. MuPDF ends the undo history on every write, so `native/saving.c` writes inside an operation it abandons and restores the document's save state.
- The worker decides per edit where changes go (`KeepsOutside`) and says so in `PagesEdited.IsKept`. A risky save answers `SaveNeedsConsent`; the window asks and calls `Save` again.
- Buttons are `BarItem`s with a `ViewCommand`, also in `OptionsPanel`; `BarItems` lists what is on top first.
- `App/InstallerHooks`: Velopack starts the exe with `--veloapp-*`; without its library. Never run `--veloapp-install` in a test: it writes to the real registry.
- `NativeAotVersion` in `Directory.Build.targets` pins the compiler and runtime that go into the exe. A push to `main` with `feat`, `fix` or `perf` commits publishes a release.
- No DI container, Generic Host or Microsoft.Extensions.Logging. Win32 through CsWin32 (`NativeMethods.txt`).
- Every analyzer recommendation is an error. Turning a rule off needs a reason in `.editorconfig`.
- Tests: NUnit 4 + Moq, `<Subject>Tests`, `Method_Condition_Result`, `Assert.EnterMultipleScope()`.
- Comments explain *why*, never *what*.

## Commands

```bash
./native/build.sh                                     # once, and after changing native/ (~30 s)
dotnet build Pagelet.slnx                             # must be zero warnings
dotnet run --project src/Pagelet -- file.pdf
dotnet test tests/Pagelet.Tests
dotnet test tests/Pagelet.Integration.Tests          # window tests want the foreground: one run at a time
./coverage.sh                                         # fails below 80%

./publish.sh --version 1.0.0                          # tests, AOT publish, footprint budgets, installer in artifacts/releases
dotnet run -c Release --project tests/Pagelet.Perf.Tests -- --filter '*'

# Sample PDFs for the comparison and for checking saved files in other readers
dotnet test tests/Pagelet.Integration.Tests --filter "FullyQualifiedName=Pagelet.Integration.Tests.Samples.Write"
powershell -File tools/compare-readers.ps1 -Runs 3
```