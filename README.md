<p align="center">
  <img src="assets/logo.svg" alt="" width="128" height="128">
</p>

<h1 align="center">Pagelet</h1>

A small, fast PDF reader for Windows with annotations and bookmarks, inspired by Adobe Acrobat Reader, Okular and SumatraPDF. One native exe on [MuPDF](https://mupdf.com), fully offline: no account, no telemetry.

**Windows only:** Windows 10 (version 1903 or later) or Windows 11, 64-bit (x64).

| | What you get |
|---|---|
| **Small and fast** | An 8 MB app that shows most PDFs in well under a second and is light on memory |
| **Tabs** | All PDFs in one window; reopen a closed tab with Ctrl+Shift+T |
| **Highlight and mark up** | Highlight, underline, strike out, draw, and add notes, text, boxes and arrows, with undo |
| **Works with other readers** | Annotations and bookmarks are saved in the PDF itself, so Okular, SumatraPDF, Edge and others show them |
| **Dark mode** | Dark pages as well as a dark window; pictures keep their colours |
| **Read your way** | One page, two side by side or an overview; zoom, rotate, full screen, or hide the toolbar |

![A page of Alice in Wonderland with a highlight, an underline, a rectangle, an arrow and an open note, and the list of notes beside it](docs/images/annotate.png)

![The same book in dark mode with the matches of a search marked and the contents beside it](docs/images/dark.png)

![Two pages of the book side by side, with page thumbnails in the sidebar and a second PDF in another tab](docs/images/tabs.png)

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
| **Files and tabs** | |
| Ctrl+O or Ctrl+T | Open |
| Ctrl+S / Ctrl+Shift+S | Save / save a copy |
| Ctrl+W or Ctrl+F4 / Ctrl+Shift+W | Close tab / all tabs |
| Ctrl+Shift+T | Reopen the closed tab |
| Ctrl+Tab / Ctrl+Shift+Tab | Next / previous tab |
| **Moving around** | |
| Space / Shift+Space | Page down / up |
| Home / End | Start / end of the document |
| Ctrl+G | Go to page |
| Ctrl+F, then F3 / Shift+F3 | Search, next / previous match |
| Alt+Left / Alt+Right | Back / forward after following a link |
| **View** | |
| Ctrl+wheel, Ctrl+plus / Ctrl+minus | Zoom |
| Ctrl+0 / Ctrl+1 / Ctrl+2 | Fit page / 100% / fit width |
| Ctrl+Shift+plus / Ctrl+Shift+minus | Rotate right / left |
| D | Dark mode |
| F9 / F11 | Sidebar / full screen |
| Ctrl+comma | Options |
| **Text and annotations** | |
| Ctrl+C / Ctrl+A | Copy / select all |
| F6 | Show the annotation tools |
| H / U / S / G | Highlight / underline / strikeout / squiggly |
| N / T / P | Note / text box / pen |
| R / F / A | Rectangle / filled rectangle / arrow |
| Ctrl+Enter | Finish typing a note or text box |
| Esc | Put the tool away |
| Delete | Delete the selected annotation |
| Ctrl+Z / Ctrl+Y | Undo / redo |
| Ctrl+B | Add or remove a bookmark |

With text selected, H, U, S, G and N apply to it at once.

Pagelet does not print, fill in forms, sign, or edit pages.

## Compared with other readers

| | Pagelet 1.0.0 | SumatraPDF 3.6.1 | Okular 26.12.0 |
|---|---|---|---|
| First page, 100 pages of text | **299 ms** | 312 ms | 3,276 ms |
| First page, 3,000 pages of text | 365 ms | **355 ms** | 3,526 ms |
| First page, drawing with 30,000 curves | **1,294 ms** | 2,724 ms | 4,748 ms |
| First page, colour scan at 300 dpi | **850 ms** | 919 ms | 4,968 ms |
| Memory, 100 pages of text | **13 MB** | 15 MB | 67 MB |
| Memory, 3,000 pages of text | **18 MB** | 35 MB | 81 MB |
| Memory, drawing | 21 MB | **20 MB** | 66 MB |
| Memory, colour scan | 66 MB | 73 MB | **65 MB** |
| App files on disk | **8 MB** | 28 MB | 816 MB |

SumatraPDF uses MuPDF too, which is why their speeds are close.

Memory is private memory just after opening. Left idle after scrolling, Pagelet used 10 to 19 MB and SumatraPDF 11 to 35 MB; on the 100 pages of text SumatraPDF used less.

<sub>Medians of 10 launches (Okular: 3) on one machine with generated PDFs, measured by `tools/compare-readers.ps1`. An illustration, not a proper benchmark.</sub>

## Build it yourself

You need Windows x64, the [.NET SDK 10](https://dotnet.microsoft.com/download), Git Bash, and Visual Studio or its [Build Tools](https://visualstudio.microsoft.com/downloads/) with **Desktop development with C++** (this brings CMake too).

```bash
./native/build.sh             # once: downloads and builds MuPDF
./publish.sh --version 1.0.0  # tests, exe, performance budgets, installer
```

The installer is then `artifacts/releases/Pagelet-win-Setup.exe`. The tests open windows, so leave mouse and keyboard alone while they run, or add `--skip-tests`.

## License

[AGPL-3.0](LICENSE), as MuPDF requires. The notices of everything built in come with the app in `THIRD-PARTY-NOTICES.txt`.