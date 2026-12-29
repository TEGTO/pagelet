<p align="center">
  <img src="assets/logo.svg" alt="" width="128" height="128">
</p>

<h1 align="center">Pagelet</h1>

A small, fast PDF reader for Windows with annotations and bookmarks. One native exe on [MuPDF](https://mupdf.com), fully offline: no account, no telemetry, and scripts inside PDFs never run.

**Windows only:** Windows 10 (version 1903 or later) or Windows 11, 64-bit (x64).

| Feature | What it does |
|---|---|
| Read | Tabs, contents, thumbnails, search, links, zoom, rotation, one or more pages side by side, full screen, dark mode, smooth scrolling. Tabs and PDFs reopen where you left them |
| Annotate | Highlight, underline, strikeout, squiggly, note, pen, text box, rectangle, filled rectangle and arrow, with undo and redo |
| Bookmarks | Ctrl+B marks the place; they are listed in the sidebar |
| Works elsewhere | Annotations and bookmarks are saved the standard PDF way, so other readers show them |
| Safe saving | Changes are appended to the PDF and checked before the file is replaced. Or keep them outside the PDF and never touch it |

![A page of Alice in Wonderland with a highlight, an underline, a note and a rectangle, and the list of notes beside it](docs/images/light.png)

![The same page in dark mode, with the contents beside it](docs/images/dark.png)

## Install

1. Download `Pagelet-win-Setup.exe` from the [latest release](https://github.com/TEGTO/pagelet/releases/latest).
2. Run it. You need no admin rights, .NET or anything else.
3. If Windows SmartScreen warns about an unknown publisher (the installer is not code-signed), click **More info → Run anyway**.

Setup installs Pagelet for the current user, with a Start menu shortcut and an "Open with" entry for PDFs. To open PDFs with it by default: right-click a PDF → **Open with → Choose another app → Pagelet → Always**.

**Update:** save your work and close Pagelet first (Setup ends a running copy without asking), then run the `Pagelet-win-Setup.exe` of a newer release. Pagelet does not check for updates itself.

**Uninstall:** Windows Settings → Apps → Installed apps → Pagelet. Settings, and annotations kept outside PDFs, stay in `%APPDATA%\pagelet`; delete that folder too for a clean removal.

## Use

| Key | Action |
|---|---|
| Ctrl+O or Ctrl+T | Open |
| Ctrl+W / Ctrl+Shift+W | Close tab / all tabs |
| Ctrl+Shift+T | Reopen the closed tab |
| Ctrl+Tab / Ctrl+Shift+Tab | Next / previous tab |
| Ctrl+S / Ctrl+Shift+S | Save / save a copy |
| Ctrl+F, F3 / Shift+F3 | Search, next / previous match |
| Ctrl+G | Go to page |
| Ctrl+plus / Ctrl+minus | Zoom in / out |
| Ctrl+0 / Ctrl+1 / Ctrl+2 | Fit page / 100% / fit width |
| Ctrl+Shift+plus / Ctrl+Shift+minus | Rotate right / left |
| Ctrl+B | Add or remove a bookmark |
| H U S G N P T R F A | Highlight, underline, strikeout, squiggly, note, pen, text box, rectangle, filled rectangle, arrow |
| Ctrl+Z / Ctrl+Y | Undo / redo |
| Alt+Left / Alt+Right | Back / forward after following a link |
| D | Dark mode |
| F6 / F9 / F11 | Annotation tools / sidebar / full screen |
| Ctrl+comma | Options |

With text selected, H, U, S and N apply to it at once.

Pagelet does not print, fill in forms, sign, or edit pages.

## Compared with other readers

| | Pagelet | SumatraPDF 3.6.1 | Okular 26.07.70 |
|---|---|---|---|
| First page, 100 pages of text | 62 ms | 225 ms | 615 ms |
| First page, 3,000 pages of text | 76 ms | 294 ms | 595 ms |
| First page, drawing with 30,000 curves | 874 ms | 1,220 ms | 1,787 ms |
| First page, colour scan at 300 dpi | 424 ms | 2,234 ms | 1,537 ms |
| Private memory, 100 pages of text | 20 MB | 42 MB | 93 MB |
| Private memory, colour scan | 72 MB | 110 MB | 90 MB |
| App files on disk | 7.2 MB | 27.5 MB | 782 MB |

Installed with Setup, Pagelet takes 18 MB: the installer keeps its updater and a packed copy beside the app. Both other readers do far more: Okular reads many formats, and SumatraPDF, built on MuPDF too, also prints.

<sub>Medians of 3 launches on one machine (Intel Core i5-12400F, Windows 11) with generated PDFs, measured by `tools/compare-readers.ps1`. An illustration, not a proper benchmark.</sub>

## Build it yourself

You need Windows x64, the [.NET SDK 10](https://dotnet.microsoft.com/download), Git Bash, and Visual Studio or its [Build Tools](https://visualstudio.microsoft.com/downloads/) with **Desktop development with C++** (this brings CMake too).

```bash
./native/build.sh             # once: downloads and builds MuPDF
./publish.sh --version 1.0.0  # tests, exe, performance budgets, installer
```

The installer is then `artifacts/releases/Pagelet-win-Setup.exe`. The tests open windows, so leave mouse and keyboard alone while they run, or add `--skip-tests`.

## License

[AGPL-3.0](LICENSE), as MuPDF requires. The notices of everything built in come with the app in `THIRD-PARTY-NOTICES.txt`.