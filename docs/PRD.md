# Pagelet — Product Requirements

Status: v1 scope agreed · Owner: project author · Last updated: 2026-12-29

## 1. Overview

Pagelet is a small, fast, fully **offline** PDF reader for Windows. It opens a PDF, lets you read, search, select, bookmark and annotate it, and saves those changes into the PDF itself so other readers show them too. It replaces Okular and Adobe Reader for everyday reading, with only the features that get used.

One pointer does everything: drag over text to select it, drag anywhere else to move the page. There is no separate "browse" and "select text" tool.

- Platform: Windows 10 1903+ / Windows 11, x64.
- No network code: no accounts, cloud, telemetry or update check. A web link in a PDF opens in the default browser.
- Licence: AGPL-3.0, required by the PDF engine (MuPDF).

## 2. Goals and non-goals

### Goals (measurable)

Budgets were corrected after M1 measured a first version. A release that misses one fails.

| # | Goal | Budget |
|---|---|---|
| G1 | Launch → first page visible (second launch) | < 300 ms (M7: 45 ms with 100 pages, median of 5, in the footprint tests) |
| G2 | Private memory, 100-page text PDF open | < 40 MB (M6: 21 MB) |
| G3 | Private memory after scrolling the whole document | grows by at most the page cache (16 to 48 MB, by window size) and MuPDF's store (32 MB) (37 MB in total in a normal window; a minimized scan falls from 72 to 18 MB) |
| G4 | Idle CPU with a document open | ~0% (≤ 50 ms CPU per 10 s; M1: 0 ms) |
| G5 | Scroll and zoom | 95% of frames < 16 ms (M6: 4 ms scrolling, 4 ms with a full screen of text selected, 4 ms zooming); never waits for a page to render |
| G6 | Installed size | < 10 MB (M7: 7.2 MB for Pagelet and its licence texts; installed 17.9 MB, because Velopack keeps its updater and a packed copy beside it) |
| G7 | Saving | the original file survives any failure |

The same documents are also measured in Okular and SumatraPDF (§9). Pagelet must beat Okular on G1, G2 and G6. SumatraPDF is the hard target: it ships MuPDF as well, so similar page rendering speed is expected. Results go in the README, including the ones Pagelet loses.

### Non-goals (v1)

Printing, form filling, signing, editing or reordering pages, OCR, formats other than PDF, cloud, reading aloud, plugins, an in-app updater, cross-platform builds and localization (English only).

## 3. Technical constraints

- C# on .NET 10 with **Native AOT**. Raw Win32 through **CsWin32** with marshaling disabled. No WinForms, WPF or web view.
- PDF engine: **MuPDF**, built from a pinned release. PDF JavaScript is compiled out, as are formats other than PDF.
- MuPDF is reached only through a small C wrapper in `native/`. MuPDF reports errors with `longjmp`, and an uncaught one exits the process, so every wrapper function catches errors and returns a code.
- MuPDF is linked statically into one exe (6 MB). Debug runs and tests load the same code as a DLL.
- Only one thread at a time may use a document. One worker owns it; the UI thread never waits for it, and renders that are no longer needed are cancelled.
- No DI container, Generic Host or Microsoft.Extensions.Logging. Plain classes in feature folders, wired in `Program.cs`.
- Settings are JSON mapped by hand: in Darkshot even source-generated `System.Text.Json` serialization added 0.85 MB to the exe.
- Per-Monitor-V2 DPI awareness.

## 4. Functional requirements

### 4.1 Opening

- FR-O1: Open through Explorer, Ctrl+O, dropping files on the window, or the command line.
- FR-O2: Single instance. Opening another PDF adds a tab to the running window and brings it to the front. A PDF that is already open switches to its tab.
- FR-O2a: **Remember tabs** (default, can be switched off): starting Pagelet brings back the tabs that were open when the window was closed. A restored tab reads its file only when it is first shown, so many of them cost neither time nor memory.
- FR-O2c: The window opens with the size and place it had when it was closed, maximized if it was. The first time it is a normal window. A place on a screen that is gone is moved to one that is there.
- FR-O2b: A right click on a tab offers Close, Close others, Close tabs to the right, Close all and Reopen closed tab. A reopened tab returns to its old place and page.
- FR-O3: A PDF reopens at its last page, position, zoom and rotation.
- FR-O4: A password-protected PDF asks for the password in the window. It is never stored.
- FR-O5: The installer adds Pagelet to "Open with" for `.pdf`. Windows leaves the choice of default app to the user.
- FR-O6: A file that cannot be opened shows the reason in its tab; other tabs keep working.
- FR-O7: The PDF stays free for other programs to replace or delete while open. If it changes on disk, Pagelet reloads it at the same position; with unsaved changes it asks first.

### 4.2 Reading

- FR-R1: Continuous vertical scroll, pages centred. Wheel, touchpad, scroll bar, arrows, Space, PageUp/PageDown, Home/End. A wheel notch moves as many lines (16 px each) as Windows is set to, 48 px by default as in SumatraPDF. **Smooth scrolling** (default, can be switched off) spreads wheel and key steps over about 0.1 s, one step per frame of the screen; touchpads already send small steps and are followed at once.
- FR-R1a: **View mode**, for all documents: single page (default), facing pages, facing pages with the first one alone, or an overview of three in a row; each **continuous** (default) or one row at a time, where scrolling past the end turns to the next row.
- FR-R1b: **Middle button** on the pages: they scroll on their own, faster the further the mouse is from where it was pressed. A click keeps going until the next click, key or wheel step; holding the button ends it on release.
- FR-R2: Zoom 10–800%: Ctrl+wheel (keeps the point under the cursor in place), Ctrl+plus/minus, a zoom box, **Fit page** (default) and **Fit width**. Each notch or button press multiplies the zoom by 1.2; 100% is the size on paper.
- FR-R3: While a page renders, its previous image is shown stretched, then replaced by the sharp one. A page never seen before is a blank sheet, not a frozen window.
- FR-R4: Page box `12 / 340`: type a number and Enter to jump. PDFs with their own page labels (i, ii, iii) show the label too.
- FR-R5: Links inside the PDF jump to their target; Alt+Left / Alt+Right go back and forward. Web links show their address on hover and open in the default browser. Only `http`, `https` and `mailto` links open; others, such as links that launch a program, are ignored.
- FR-R6: **Dark mode**: dark paper and light text, switched from the top bar or with a key and remembered. Switching it on also chooses the dark theme, and off brings back the theme from before; a theme chosen meanwhile stays. Display only, never saved into the PDF. Pictures keep their normal colours, except one that covers the whole page (a scan), which is inverted because it is the paper.
- FR-R7: **Rotate** the view 90° left or right, all pages together. Remembered per document. Display only, never saved into the PDF. Selection, search and annotations work in every rotation.

### 4.3 Pointer and text selection

- FR-P1: As in SumatraPDF, what is under the cursor when a drag starts decides: on text it selects (I-beam cursor), anywhere else it moves the page (an arrow, and a closed hand while the button is down). No tool to switch, no key to hold.
- FR-P2: Scanned pages without text always move the page.
- FR-P3: Double-click selects a word, triple-click a line, Shift+click extends, Ctrl+A selects the whole document.
- FR-P4: A selection can cross pages, and dragging to the window edge scrolls.
- FR-P5: Ctrl+C copies plain text, joining lines wrapped within a paragraph.
- FR-P6: After selecting, a mini toolbar appears beside the text: Copy · Highlight · Underline · Strikeout · Squiggly · Note (only Copy when the file can't be annotated). It goes away on Esc, a click elsewhere, or scrolling.

### 4.4 Search

- FR-S1: Ctrl+F opens a search box in the top bar. Results appear while typing, starting from the current page.
- FR-S2: All matches are marked, the current one more strongly. Enter / Shift+Enter or F3 / Shift+F3 step through them, with a count (`3 / 41`).
- FR-S3: Ignores case by default, with a match-case button.
- FR-S4: Searching a large document never blocks reading and stops when the text changes. (M3: reading a page takes 0.7 ms, so 3,000 pages about 2 s, estimated from one page; each further letter typed searches texts already read.)

### 4.5 Sidebar

F9 shows or hides it; its width and last panel are remembered.

- FR-B1 **Contents**: the PDF's own contents tree, with the page of each entry and the current section marked. A double click on a section expands or collapses it, like the arrow beside it. A right click does so for a section or everything, and adds a bookmark to the page of the entry.
- FR-B2 **Bookmarks**: your bookmarks in page order: jump, rename, delete.
- FR-B3 **Thumbnails**: page previews, rendered only when scrolled into view.
- FR-B4 **Notes**: every annotation in the document, grouped by page and then by who made it (when the PDF names them), with its text: jump, delete. Pages and people can be folded.

### 4.6 Bookmarks

- FR-M1: Ctrl+B bookmarks the current position, or removes the bookmark on this page. The name starts as the selected text, else the current section, else "Page N".
- FR-M1a: While renaming, Enter or a click elsewhere keeps the new name; Esc gives up.
- FR-M2: A ribbon at the page corner marks a bookmarked page.
- FR-M3: Bookmarks are saved in the PDF's contents tree under one entry, "My bookmarks", so other readers show them. The PDF's own entries are never changed. Pagelet's own contents panel leaves that entry out.

### 4.7 Annotations and notes

- FR-A1 tools: **Highlight, Underline, Strikeout, Squiggly** (over text), **Note** (an icon on the page with text), **Pen**, **Text box**, **Rectangle**, **Filled rectangle** (it covers the text but does not remove it from the PDF), **Arrow**.
- FR-A1a: The cursor of the pen, rectangles and arrow is only a circle, as in Darkshot, exactly as wide as the line will be (only the thinnest get one that can still be seen).
- FR-A1b: Pen strokes are smoothed while drawn, as in Darkshot: hand tremor is averaged out (more for wider lines) and a curve runs through the result. The stroke always reaches the cursor and does not change shape on release.
- FR-A2: Choosing a tool changes what dragging does until Esc or another click on the tool returns to the normal pointer. The tools are in a second row under the top bar, shown by the pencil button or F6 and whenever a tool is in use. The row does not change the zoom. Opening it takes the pen.
- FR-A3: Hovering a note shows its text; clicking opens it for editing, on a card in its colour with the author on top and a cross that closes it and keeps the text. Text markup and drawings can carry note text too. A small note at their end shows that there is one, as in Adobe Reader, and opens it when clicked. It is only drawn by Pagelet, not written into the PDF.
- FR-A4: Click an annotation to select it, also with a tool in hand; a box appears around it. Drag anywhere in the box to move it, or a handle to change its size (not text markup; notes only move); change colour, delete with Del. One that is not selected stays where it is. A new rectangle, arrow or text box is selected at once, a pen stroke is not. An arrow has a handle at each end. A double click edits a text box.
- FR-A5: Six preset colours plus the Windows colour dialog; a field for the line width of pen, rectangle and arrow (0.25 to 100 pt) and for the text size of text boxes (4 to 100 pt), with buttons for a little less and more. Both also change the selected annotation, which has the field beside it while the row of tools is hidden. A text box grows when its text no longer fits. The last choice is remembered per tool.
- FR-A6: Ctrl+Z / Ctrl+Y undo and redo annotation and bookmark changes, back to the last save. If the change is off screen, its page is shown.
- FR-A6a: A button beside them discards all unsaved changes at once. What was saved stays, and Ctrl+Y still brings the rest back.
- FR-A7: Saved as standard PDF annotations, so other readers show them, with an author. As in Okular that is the full name of the Windows account (or its sign-in name) unless another one is set in the options. Supported annotations made in other readers can be edited and deleted too; other kinds are shown and left alone.
- FR-A7a: Nobody's name goes over a text they did not write: the text of an annotation with another author can be read, not changed. Adding a note to it makes a separate note with your own name in the margin beside it. Without an author the text can be changed.

### 4.8 Saving

Option **"Write changes into the PDF"**, on by default.

- FR-V1 **On**: changes are kept in memory until Ctrl+S. A dot on the tab marks unsaved changes. Closing the tab or window asks Save / Discard / Cancel.
- FR-V2 **Off**: changes are kept in `%APPDATA%\pagelet` as they are made. The PDF is never touched and nothing is asked on close. They are matched to the PDF by its content, so moving or renaming the file keeps them; if another program changes the PDF, they stay with the old content. What is stored are the bytes a save would have appended.
- FR-V3: Turning the option back on moves changes kept in app data into a PDF on its next save.
- FR-V4: A save is **incremental**: changes are appended and the original bytes stay as they were. Pagelet writes a temporary file beside the PDF, reopens it to check it, then swaps it in. On any failure the original stays, the changes stay in memory, and the reason is shown. If another program has changed the file since it was opened, Pagelet refuses to save over it.
- FR-V5: Ctrl+Shift+S saves a copy under another name. The tab stays on the original, with its changes still unsaved. Not offered when the PDF's permissions forbid annotating.
- FR-V6: Read-only files, and PDFs whose permissions forbid annotating, work as in FR-V2, with a one-line notice.
- FR-V7: A **signed** PDF warns before the first save that other readers may report the document as changed after signing.
- FR-V8: A damaged PDF that MuPDF had to repair cannot be saved incrementally. Pagelet asks before rewriting it in full and suggests saving a copy. Its changes cannot be kept in app data either, so they work as in FR-V1 even with the option off.

### 4.9 Options

| Setting | Default |
|---|---|
| Theme (Windows / dark / light) | Windows |
| Write changes into the PDF | on |
| Default zoom for new documents (fit page / fit width / 100%) | Fit page |
| Smooth scrolling (on / off) | On |
| Remember open tabs | On |
| Show toolbar, show sidebar, show scroll bars (also in the context menu) | On, off, on |
| Author (written into new annotations) | Name of the Windows user |
| View mode, continuous | Single page, on |

Options is a panel below its button (Ctrl+comma), with a tick beside everything that is on. Every change applies at once. Switching where changes are kept moves those of the open documents.

- FR-OP1: Settings live in `%APPDATA%\pagelet\settings.json`. A corrupt file falls back to the defaults and logs a warning. Writes go to a temporary file that is then swapped in.
- FR-OP2: Options shows the app version and links to the licence and source code.

## 5. UI

- One window: tabs in the title bar, one slim top bar, a collapsible sidebar, the page. No menu bar, no status bar.
- The window can't be made smaller than 640 x 480 (at 96 dpi).
- A thin grey line parts the tab row, the toolbars and the sidebar from the pages, with and without the toolbar.
- **Without the toolbar** ("Show toolbar" in the options or the context menu) only the tabs, the sidebar and the pages are left. It comes back while the search or the page box is in use; the options button moves beside the window buttons.
- Top bar: sidebar button · zoom · view mode · rotate at the left, previous page · page box · next page in the middle, annotate · dark mode · search · options at the right. Annotate opens a row with the tools, colours and widths, undo, redo and save.
- Both themes are neutral greys, like most desktop apps (dark: bar `#2B2B2B`, icons `#E4E4E4`). A plain blue marks only what is selected or switched on.
- Icons are drawn by Pagelet. Every button has a tooltip with its name and shortcut.
- A right click (or the menu key) on the pages opens a menu for the one thing that is there: an annotation, a link or selected text (copy, find it in the PDF, the same marks as on the toolbar beside it, select all, clear); elsewhere add a bookmark, select the page's text or all of it, show the toolbar, the sidebar, scroll bars or full screen (in full screen without the first two), save a copy. It is a Windows menu in the colours of the theme.
- Notices are one line under the top bar with a cross to close them, not dialogs. Dialogs are only for questions that could lose data, and are windows with a title bar, in the colours of the theme.
- With no document open: an Open button and "or drop a PDF here".

## 6. Keyboard map

| Key | Action |
|---|---|
| Ctrl+O or Ctrl+T | Open |
| Ctrl+W or Ctrl+F4 / Ctrl+Shift+W | Close tab / all tabs |
| Ctrl+Shift+T | Reopen the closed tab |
| Ctrl+Tab or Ctrl+PageDown / Ctrl+Shift+Tab or Ctrl+PageUp | Next / previous tab |
| Ctrl+S / Ctrl+Shift+S | Save / save a copy |
| Ctrl+F, F3 / Shift+F3 | Search, next / previous match |
| Ctrl+G | Go to page |
| Ctrl+plus / Ctrl+minus | Zoom in / out |
| Ctrl+0 / Ctrl+1 / Ctrl+2 | Fit page / 100% / fit width |
| Ctrl+Shift+plus / Ctrl+Shift+minus | Rotate right / left |
| Ctrl+C / Ctrl+A | Copy / select all |
| Ctrl+B | Add or remove bookmark |
| H U S G N P T R F A | Highlight, underline, strikeout, squiggly, note, pen, text box, rectangle, filled rectangle, arrow |
| Ctrl+Z / Ctrl+Y | Undo / redo |
| Alt+Left / Alt+Right | Back / forward |
| D | Dark mode |
| F6 / F9 / F11 | Annotation tools / sidebar / full screen |
| Del | Delete the selected annotation |
| Ctrl+Enter | Finish typing a note or text box |
| Ctrl+comma | Options |
| Esc | Drop the tool, selection or search; close the options |

With text selected, H, U, S and N apply to it at once.

## 7. Non-functional requirements

- NFR-1 Memory: rendered pages sit in one cache shared by all tabs, limited to 3.5 screens (16 to 48 MB). Two seconds after the last drawing the drawing buffer and pages that are not on screen or next to it are given back; after 30 seconds also decoded pictures, fonts and the pages of other tabs. A closed tab returns its memory.
- NFR-2 Idle: no polling; the only timers are the two that free memory once. File changes arrive as Windows notifications.
- NFR-3 Untrusted files: every PDF is treated as hostile. No scripts, no launching programs, sizes checked before allocating. MuPDF is updated when it has a security release.
- NFR-4 No admin rights to install or run.
- NFR-5 Logs: `%LOCALAPPDATA%\pagelet\logs`, newest 10 launches, Warning and above in release builds. No document text or passwords.

## 8. Edge cases

| Case | Expected behaviour |
|---|---|
| Fonts not embedded in the PDF, including Chinese, Japanese and Korean | Readable, using Windows fonts. Only the 14 standard PDF fonts are bundled |
| Thousands of pages | Opens as fast as a short one; page sizes load as needed |
| Mixed or huge page sizes | Each page fits by its own size; very large ones render only the visible part |
| One broken page | A placeholder for that page; the rest works |
| File deleted while open | Stays readable; saving says to use Ctrl+Shift+S for a copy |
| Changes kept in app data can't be read | The PDF opens without them, with a notice; the file is set aside as `.unreadable` |
| Disk full or folder not writable while saving | FR-V4: original untouched, changes kept |
| PDF open in another program that locks it | Opens if Windows allows reading; saving explains the lock |
| Network drive goes away | A notice; the window stays responsive |
| Windows shuts down with unsaved changes | Asks to save, like closing the window |

## 9. Quality and tests

- **Every warning is an error**: .NET analyzers at the Recommended level, SonarAnalyzer.CSharp, code style and nullable checks. The C wrapper builds with `/W4 /WX`. A disabled rule needs a reason in `.editorconfig`.
- NUnit 4 + Moq, same naming as Darkshot. `coverage.sh` requires **80%** line and branch coverage.

| Suite | Covers |
|---|---|
| Unit | Page layout, zoom and rotation, select-or-pan choice, search stepping, undo, page cache, settings |
| Integration | Real MuPDF and files: render, text, search, annotations, bookmarks, passwords, launching the exe |
| Saving | Original bytes unchanged at the start of the saved file, file reopens, existing bookmarks and annotations survive, failures injected at each step |
| Perf | G1–G6 against the published exe, micro-benchmarks |

Test PDFs are generated or freely licensed: long, scanned, encrypted, signed, damaged, no contents tree, no embedded fonts.

**Comparison** (`tools/compare-readers.ps1`): Pagelet, Okular and SumatraPDF open the same PDFs. Repeated runs, medians, child processes counted. Measured: launch → first page visible, memory after opening and after scrolling through, idle CPU, installed size. Versions and machine are stated with the results.

M1 baseline, medians of 3 runs on one machine, with Pagelet still a bare page view without toolbars, tabs or scrolling:

| PDF | Reader | First page | Private memory | Working set | On disk |
|---|---|---|---|---|---|
| 100 pages | Pagelet | 262 ms | 12.9 MB | 23.4 MB | 5.2 MB |
| | SumatraPDF | 446 ms | 16.5 MB | 40.5 MB | 27.5 MB |
| | Okular 26.12.0 | 2,869 ms | 49.2 MB | 107.5 MB | 816.3 MB |
| 3,000 pages | Pagelet | 291 ms | 16.2 MB | 26.7 MB | 5.2 MB |
| | SumatraPDF | 573 ms | 38.1 MB | 66.1 MB | 27.5 MB |
| | Okular 26.12.0 | 2,900 ms | 61.1 MB | 118.9 MB | 816.3 MB |

After M2, same machine and method, with the full viewer. The drawing has 30,000 curves per page; the scan is A4 in colour at 300 dpi:

| PDF | Reader | First page | Private memory |
|---|---|---|---|
| 100 pages | Pagelet | 181 ms | 18.0 MB |
| | SumatraPDF | 598 ms | 39.3 MB |
| | Okular | 3,024 ms | 48.1 MB |
| 3,000 pages | Pagelet | 200 ms | 21.9 MB |
| | SumatraPDF | 563 ms | 39.2 MB |
| | Okular | 3,044 ms | 62.3 MB |
| Drawing | Pagelet | 960 ms | 21.3 MB |
| | SumatraPDF | 2,107 ms | 45.8 MB |
| | Okular | 4,629 ms | 47.6 MB |
| Scan | Pagelet | 647 ms | 71.1 MB |
| | SumatraPDF | 4,668 ms | 106.5 MB |
| | Okular | 4,390 ms | 46.9 MB |

After M7, medians of 3 runs, same machine and method. Okular was 26.07.70 this time:

| PDF | Reader | First page | Private memory |
|---|---|---|---|
| 100 pages | Pagelet | 62 ms | 19.7 MB |
| | SumatraPDF | 225 ms | 41.9 MB |
| | Okular | 615 ms | 92.9 MB |
| 3,000 pages | Pagelet | 76 ms | 24.3 MB |
| | SumatraPDF | 294 ms | 43.1 MB |
| | Okular | 595 ms | 100.6 MB |
| Drawing | Pagelet | 874 ms | 27.4 MB |
| | SumatraPDF | 1,220 ms | 49.5 MB |
| | Okular | 1,787 ms | 90.2 MB |
| Scan | Pagelet | 424 ms | 72.3 MB |
| | SumatraPDF | 2,234 ms | 109.5 MB |
| | Okular | 1,537 ms | 90.1 MB |

0.3.0, medians of 3 runs, same machine and method, on a busier PC. Okular was 26.12.0:

| PDF | Reader | First page | Private memory |
|---|---|---|---|
| 100 pages | Pagelet | 317 ms | 13.3 MB |
| | SumatraPDF | 312 ms | 14.8 MB |
| | Okular | 3,276 ms | 66.7 MB |
| 3,000 pages | Pagelet | 363 ms | 18.6 MB |
| | SumatraPDF | 357 ms | 35.2 MB |
| | Okular | 3,526 ms | 80.5 MB |
| Drawing | Pagelet | 1,340 ms | 20.3 MB |
| | SumatraPDF | 1,604 ms | 19.6 MB |
| | Okular | 4,748 ms | 65.5 MB |
| Scan | Pagelet | 869 ms | 65.5 MB |
| | SumatraPDF | 897 ms | 73.3 MB |
| | Okular | 4,968 ms | 65.1 MB |

1.0.0, medians of 10 runs, same machine and method, without Okular. SumatraPDF's times for the drawing went from 1,513 to 2,859 ms:

| PDF | Reader | First page | Private memory |
|---|---|---|---|
| 100 pages | Pagelet | 299 ms | 13.0 MB |
| | SumatraPDF | 312 ms | 14.7 MB |
| 3,000 pages | Pagelet | 365 ms | 18.4 MB |
| | SumatraPDF | 355 ms | 35.2 MB |
| Drawing | Pagelet | 1,294 ms | 21.0 MB |
| | SumatraPDF | 2,724 ms | 19.6 MB |
| Scan | Pagelet | 850 ms | 65.5 MB |
| | SumatraPDF | 919 ms | 73.3 MB |

Memory while reading, a book and the 100-page PDF in a maximized window, 36 seconds after scrolling. Task Manager leaves out the shared memory SumatraPDF keeps its page pictures in, so it is given beside it. One run each:

| PDF | Reader | Task Manager | Shared pictures |
|---|---|---|---|
| Book | Pagelet | 16.2 MB (43.1 MB right after scrolling) | 0.3 MB |
| | SumatraPDF | 21.9 MB | 10.8 MB |
| 100 pages | Pagelet | 15.5 MB (36.6 MB right after scrolling) | 0.3 MB |
| | SumatraPDF | 6.6 MB | 3.5 MB |

## 10. Packaging

- Velopack as installer only, as in Darkshot: per user, no admin, Start menu shortcut, "Open with" entry. Uninstall removes the entry and leaves settings and notes. Logs go with it, and with each update: they are in the install folder.
- `./publish.sh --version X.Y.Z` tests, builds and packs. Releases come from GitHub Actions on push to `main`.
- Update = run a newer Setup.exe.
- The release carries the AGPL-3.0 text, MuPDF's notices and a link to the exact source, including the MuPDF version.

## 11. Milestones

| M | Scope | Done when |
|---|---|---|
| M0 ✅ | Repo, this PRD | PRD reviewed |
| M1 ✅ | Skeleton, strict checks, risk checks, baseline | MuPDF works from the AOT exe; a bookmark, note, text box and arrow saved into normal and encrypted PDFs show in Okular, SumatraPDF and Edge; budgets corrected |
| M2 ✅ | Viewer: open, scroll, zoom, page box, rotate, themes, dark pages | §4.2 except links; G4, G5 pass |
| M3 ✅ | Pointer, selection, copy, links, search | §4.3, §4.4, FR-R5 |
| M4 ✅ | Tabs, single instance, contents, thumbnails, last position, full screen; free decoded pictures while minimized or in a background tab | §4.1, FR-B1, FR-B3 |
| M5 ✅ | Annotations, notes panel, undo/redo, saving with Ctrl+S and asking on close | §4.7, FR-B4, FR-V1, FR-V4 |
| M6 ✅ | Bookmarks, saving a copy, app-data storage, signed and damaged files | §4.6, §4.8, FR-B2, G7 |
| M7 ✅ | Options, icon, installer, final comparison, README | All goals pass in `publish.sh` |

If a risk check in M1 fails, work stops until a different approach is agreed.

## 12. Open questions

None.

### Decided

- Form filling stays out of v1. Forms still open and show their contents.
- Signed PDFs: warn, then allow saving (FR-V7).
- A file changed on disk reloads by itself; Pagelet asks only with unsaved changes (FR-O7).
- Undo stops at the last save (FR-A6), because the file is reopened after saving.