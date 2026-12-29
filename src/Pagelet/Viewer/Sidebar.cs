using Pagelet.Annotations;
using Pagelet.Native;
using Pagelet.Navigation;
using Pagelet.Settings;
using System.Drawing;
using System.Globalization;
using Windows.Win32.Graphics.Gdi;

namespace Pagelet.Viewer;

// The strip left of the pages, for one document. Holds nothing itself: the scroll positions belong to the document.
// Points are relative to the window.
internal sealed class Sidebar
{
    public const int MinWidth = 180;

    private const int HeaderHeight = 38;
    private const int Button = 30;
    private const int Gap = 4;
    private const int EntryHeight = 26;
    private const int NoteHeight = 32;
    private const int NoteEnd = 44;
    private const int Indent = 14;
    private const int Chevron = 20;
    private const int PreviewWidth = 140;
    private const int PreviewHeight = 182;
    private const int LabelHeight = 22;
    private const int PreviewGap = 10;
    private const int EdgeReach = 4;
    private const int ScrollReach = 12;

    private readonly DocumentView _view;
    private readonly SidebarPanel _panel;
    private readonly Rectangle _area;
    private readonly float _dpiScale;

    public Sidebar(DocumentView view, SidebarPanel panel, Rectangle area, float dpiScale)
    {
        (_view, _panel, _area, _dpiScale) = (view, panel, area, dpiScale);
        var (rows, height) = panel switch
        {
            SidebarPanel.Contents => (view.Contents?.RowCount ?? 0, EntryHeight),
            SidebarPanel.Bookmarks => (view.Bookmarks.Count, NoteHeight),
            SidebarPanel.Notes => (view.NoteList.Rows(view.Annotations.All).Count, NoteHeight),
            SidebarPanel.Thumbnails or _ => (view.Viewport.Layout.PageCount, PreviewHeight + LabelHeight + PreviewGap),
        };
        Rows.Layout(rows, Scaled(height), ListArea.Height);
    }

    public RowList Rows => _panel switch
    {
        SidebarPanel.Contents => _view.ContentsRows,
        SidebarPanel.Bookmarks => _view.BookmarkRows,
        SidebarPanel.Notes => _view.NoteRows,
        SidebarPanel.Thumbnails or _ => _view.ThumbnailRows,
    };

    public Rectangle ListArea => Rectangle.FromLTRB(_area.Left, Math.Min(_area.Top + Scaled(HeaderHeight), _area.Bottom), _area.Right, _area.Bottom);

    public ScrollBar ScrollBar => Rows.ScrollBar(Scaled(32));

    public static IReadOnlyList<BarItem> Items(Rectangle area, float dpiScale)
    {
        int side = (int)(Button * dpiScale), gap = (int)(Gap * dpiScale);
        var first = new Rectangle(area.Left + gap, area.Top + gap, side, side);
        (ViewCommand Command, string Tip)[] items =
            [(ViewCommand.ShowContents, "Contents"), (ViewCommand.ShowBookmarks, "Bookmarks"), (ViewCommand.ShowThumbnails, "Thumbnails"), (ViewCommand.ShowNotes, "Notes")];
        return [.. items.Select((item, i) => new BarItem(item.Command, first with { X = first.X + (i * (side + gap)) }, item.Tip))];
    }

    public bool IsOnEdge(Point at) => at.Y >= _area.Top && Math.Abs(at.X - _area.Right) <= Scaled(EdgeReach);

    public bool IsOnScrollBar(Point at) => ScrollBar.Needed && ListArea.Contains(at) && at.X >= _area.Right - Scaled(ScrollReach);

    public int? RowAt(Point at) => ListArea.Contains(at) && !IsOnScrollBar(at) ? Rows.RowAt(at.Y - ListArea.Top) : null;

    public void Click(Point at, bool isDouble)
    {
        if (RowAt(at) is not { } row)
        {
            return;
        }

        if (_panel == SidebarPanel.Thumbnails)
        {
            _view.Jump(v => v.GoTo(row));
            return;
        }

        if (_panel == SidebarPanel.Notes)
        {
            var item = NoteItems[row];
            if (item.Note is { } note)
            {
                ClickNote(note, BinOf(row).Contains(at));
            }
            else
            {
                _view.NoteList.Toggle(item);
            }

            return;
        }

        if (_panel == SidebarPanel.Bookmarks)
        {
            var bookmark = _view.Bookmarks[row];
            if (CanEdit && BinOf(row).Contains(at))
            {
                _view.Annotations.Edit(bookmark.Page, d => d.DeleteBookmark(bookmark.Id));
            }
            else
            {
                _view.Jump(v => v.GoTo(bookmark.Page, new PointF(0, bookmark.Y)));
            }

            return;
        }

        var contents = _view.Contents!;
        var entry = contents[row];
        // Without a page the first click has done it, and the second must not take it back.
        if (contents.HasChildren(row) && (ChevronOf(row).Contains(at) || isDouble == entry.Page >= 0))
        {
            contents.Toggle(row);
        }
        else if (entry.Page >= 0 && entry.Page < _view.Viewport.Layout.PageCount)
        {
            _view.Jump(v => v.GoTo(entry.Page, entry.Target));
        }
    }

    // The bookmark whose pencil is there, and where to type its name.
    public (Bookmark Bookmark, Rectangle Field)? RenameAt(Point at) =>
        _panel == SidebarPanel.Bookmarks && CanEdit && RowAt(at) is { } row && PencilOf(row).Contains(at) ? (_view.Bookmarks[row], TitleOf(row, PencilOf(row).Left)) : null;

    // The pencil or the bin of a row.
    public ViewCommand? ButtonAt(Point at)
    {
        if (RenameAt(at) != null)
        {
            return ViewCommand.RenameBookmark;
        }

        var canDelete = RowAt(at) is { } row && BinOf(row).Contains(at) && _panel switch
        {
            SidebarPanel.Bookmarks => CanEdit,
            SidebarPanel.Notes => NoteItems[row].Note is { } note && CanDelete(note),
            SidebarPanel.Contents or SidebarPanel.Thumbnails or _ => false,
        };
        return canDelete ? ViewCommand.Delete : null;
    }

    private void ClickNote(Annotation note, bool onBin)
    {
        if (onBin && CanDelete(note))
        {
            _view.Annotations.Delete(note);
        }
        else
        {
            _view.Jump(v => v.Reveal(note.Page, note.Area));
            _view.Annotations.Select(note);
        }
    }

    // Returns the previews that still have to be rendered.
    public List<TileRequest> Draw(DibSurface frame, Palette palette, bool darkPages, int? hoveredRow, ViewCommand? hoveredButton, bool isScrolling, TextPainter text)
    {
        frame.Fill(_area, palette.Bar);
        var missing = new List<TileRequest>();
        if (_panel == SidebarPanel.Contents)
        {
            _view.WantContents();
            DrawContents(frame, palette, hoveredRow, text);
        }
        else if (_panel == SidebarPanel.Bookmarks)
        {
            DrawBookmarks(frame, palette, hoveredRow, hoveredButton, text);
        }
        else if (_panel == SidebarPanel.Notes)
        {
            _view.Annotations.List();
            DrawNotes(frame, palette, hoveredRow, hoveredButton, text);
        }
        else
        {
            DrawThumbnails(frame, palette, darkPages, hoveredRow, text, missing);
        }

        if (ScrollBar is { Needed: true } bar)
        {
            int width = Scaled(6), inset = Scaled(3);
            frame.Fill(new Rectangle(_area.Right - inset - width, ListArea.Top + bar.ThumbStart, width, bar.ThumbLength), isScrolling ? palette.Muted : palette.Thumb);
        }

        // Last, over the top of a row that is scrolled halfway out.
        frame.Fill(Rectangle.FromLTRB(_area.Left, _area.Top, _area.Right, ListArea.Top), palette.Bar);
        var line = Math.Max(1, Scaled(1));
        frame.Fill(_area with { X = _area.Right - line, Width = line }, palette.Line);
        return missing;
    }

    public static void DrawItems(DibSurface frame, Rectangle area, float dpiScale, Palette palette, SidebarPanel panel, ViewCommand? hovered)
    {
        foreach (var (command, bounds, _) in Items(area, dpiScale))
        {
            if (command == hovered)
            {
                frame.Fill(bounds, palette.Hover);
            }

            var isActive = command == panel switch
            {
                SidebarPanel.Contents => ViewCommand.ShowContents,
                SidebarPanel.Bookmarks => ViewCommand.ShowBookmarks,
                SidebarPanel.Notes => ViewCommand.ShowNotes,
                SidebarPanel.Thumbnails or _ => ViewCommand.ShowThumbnails,
            };
            Icons.Draw(command, frame.Pixels(), frame.Size.Width, area, bounds, dpiScale, isActive ? palette.Accent : palette.Icon);
        }
    }

    private void DrawContents(DibSurface frame, Palette palette, int? hoveredRow, TextPainter text)
    {
        if (_view.Contents is not { RowCount: > 0 } contents)
        {
            if (_view.Contents != null)
            {
                DrawEmpty(frame, palette, text, "No contents in this PDF");
            }

            return;
        }

        var current = _view.CurrentSection;
        Rows.Follow(current);
        for (var (row, last) = Rows.Visible; row <= last; row++)
        {
            var bounds = RowBounds(row);
            if (row == current || row == hoveredRow)
            {
                frame.Fill(Rectangle.Intersect(bounds, ListArea), palette.Hover);
            }

            if (row == current)
            {
                frame.Fill(Rectangle.Intersect(bounds with { Width = Scaled(3) }, ListArea), palette.Accent);
            }

            var chevron = ChevronOf(row);
            if (contents.HasChildren(row))
            {
                Icons.DrawChevron(contents.IsOpen(row), frame.Pixels(), frame.Size.Width, ListArea, chevron, _dpiScale * 0.7f, palette.Muted);
            }

            // Without a page it is only a heading, or a link the PDF got wrong.
            var hasPage = contents[row].Page >= 0;
            text.Draw(frame.Dc, contents[row].Title, Rectangle.FromLTRB(chevron.Right, bounds.Top, hasPage ? BinOf(row).Left : bounds.Right - Scaled(ScrollReach), bounds.Bottom), palette.Icon, DRAW_TEXT_FORMAT.DT_LEFT);
            if (hasPage)
            {
                DrawEnd(frame, palette, text, row, _view.LabelOf(contents[row].Page));
            }
        }
    }

    private IReadOnlyList<NoteRow> NoteItems => _view.NoteList.Rows(_view.Annotations.All);

    // One line for each: its colour and its text or else what it is, with a bin under the mouse.
    private void DrawNotes(DibSurface frame, Palette palette, int? hoveredRow, ViewCommand? hoveredButton, TextPainter text)
    {
        var notes = NoteItems;
        if (notes.Count == 0)
        {
            if (_view.Annotations.IsListed)
            {
                DrawEmpty(frame, palette, text, "No notes in this PDF");
            }

            return;
        }

        var selected = _view.Annotations.Selected;
        for (var (row, last) = Rows.Visible; row <= last; row++)
        {
            if (notes[row].Note is not { } note)
            {
                DrawNoteHeader(frame, palette, notes[row], row, row == hoveredRow, text);
                continue;
            }

            var indent = Scaled(note.Author.Length == 0 ? Indent : 2 * Indent);
            DrawRow(frame, palette, row, row == hoveredRow || note == selected, note.Color, indent);
            var title = note.Text.AsSpan().TrimStart();
            var line = title.IndexOf('\n') is >= 0 and var end ? title[..end] : title;
            text.Draw(frame.Dc, line.IsEmpty ? note.Kind.Name() : line.ToString(), TitleOf(row, BinOf(row).Left, indent), line.IsEmpty ? palette.Muted : palette.Icon, DRAW_TEXT_FORMAT.DT_LEFT);
            if (row == hoveredRow && CanDelete(note))
            {
                DrawButton(frame, palette, ViewCommand.Delete, BinOf(row), hoveredButton);
            }
        }
    }

    // A page or a person: how many notes are below it, and a chevron that hides them.
    private void DrawNoteHeader(DibSurface frame, Palette palette, NoteRow item, int row, bool isHovered, TextPainter text)
    {
        var bounds = RowBounds(row);
        if (isHovered)
        {
            frame.Fill(Rectangle.Intersect(bounds, ListArea), palette.Hover);
        }

        var chevron = new Rectangle(bounds.Left + Scaled(Gap) + (item.Author == null ? 0 : Scaled(Indent)), bounds.Top, Scaled(Chevron), bounds.Height);
        Icons.DrawChevron(_view.NoteList.IsOpen(item), frame.Pixels(), frame.Size.Width, ListArea, chevron, _dpiScale * 0.7f, palette.Muted);
        text.Draw(frame.Dc, item.Author ?? $"Page {_view.LabelOf(item.Page)}", Rectangle.FromLTRB(chevron.Right, bounds.Top, BinOf(row).Left, bounds.Bottom), palette.Icon, DRAW_TEXT_FORMAT.DT_LEFT);
        DrawEnd(frame, palette, text, row, item.Count.ToString(CultureInfo.CurrentCulture));
    }

    private void DrawBookmarks(DibSurface frame, Palette palette, int? hoveredRow, ViewCommand? hoveredButton, TextPainter text)
    {
        if (_view.Bookmarks.Count == 0)
        {
            DrawEmpty(frame, palette, text, "Ctrl+B adds a bookmark");
            return;
        }

        for (var (row, last) = Rows.Visible; row <= last; row++)
        {
            var bookmark = _view.Bookmarks[row];
            var isHovered = row == hoveredRow && CanEdit;
            DrawRow(frame, palette, row, row == hoveredRow, palette.Accent);
            text.Draw(frame.Dc, bookmark.Title, TitleOf(row, (isHovered ? PencilOf(row) : BinOf(row)).Left), palette.Icon, DRAW_TEXT_FORMAT.DT_LEFT);
            if (isHovered)
            {
                DrawButton(frame, palette, ViewCommand.RenameBookmark, PencilOf(row), hoveredButton);
                DrawButton(frame, palette, ViewCommand.Delete, BinOf(row), hoveredButton);
            }
            else
            {
                DrawEnd(frame, palette, text, row, _view.LabelOf(bookmark.Page));
            }
        }
    }

    private void DrawEmpty(DibSurface frame, Palette palette, TextPainter text, string message) =>
        text.Draw(frame.Dc, message, ListArea with { Height = Math.Min(ListArea.Height, Scaled(2 * EntryHeight)) }, palette.Muted, DRAW_TEXT_FORMAT.DT_CENTER);

    private void DrawRow(DibSurface frame, Palette palette, int row, bool isActive, uint color, int indent = 0)
    {
        var bounds = RowBounds(row);
        if (isActive)
        {
            frame.Fill(Rectangle.Intersect(bounds, ListArea), palette.Hover);
        }

        frame.Fill(Rectangle.Intersect(new Rectangle(bounds.X + Scaled(8) + indent, bounds.Y + Scaled(8), Scaled(4), bounds.Height - Scaled(16)), ListArea), color);
    }

    private void DrawButton(DibSurface frame, Palette palette, ViewCommand command, Rectangle bounds, ViewCommand? hovered) =>
        Icons.Draw(command, frame.Pixels(), frame.Size.Width, ListArea, bounds, _dpiScale * 0.85f, command == hovered ? palette.Accent : palette.Muted);

    private void DrawEnd(DibSurface frame, Palette palette, TextPainter text, int row, string label)
    {
        var (bounds, left) = (RowBounds(row), BinOf(row).Left);
        text.Draw(frame.Dc, label, Rectangle.FromLTRB(left, bounds.Top, bounds.Right - Scaled(ScrollReach + Gap), bounds.Bottom), palette.Muted, DRAW_TEXT_FORMAT.DT_RIGHT);
    }

    private bool CanEdit => _view.Annotations.Obstacle == null;

    private bool CanDelete(Annotation note) => note.IsEditable && CanEdit;

    private Rectangle TitleOf(int row, int right, int indent = 0)
    {
        var bounds = RowBounds(row);
        return Rectangle.FromLTRB(bounds.Left + Scaled(20) + indent, bounds.Top, right, bounds.Bottom);
    }

    private Rectangle PencilOf(int row)
    {
        var bin = BinOf(row);
        return bin with { X = bin.X - bin.Width };
    }

    private Rectangle BinOf(int row)
    {
        var bounds = RowBounds(row);
        return Rectangle.FromLTRB(bounds.Right - Scaled(NoteEnd), bounds.Top, bounds.Right - Scaled(ScrollReach), bounds.Bottom);
    }

    private void DrawThumbnails(DibSurface frame, Palette palette, bool darkPages, int? hoveredRow, TextPainter text, List<TileRequest> missing)
    {
        if (_view.Viewport.IsEmpty)
        {
            return;
        }

        var current = _view.Viewport.CurrentPage;
        Rows.Follow(current);
        for (var (row, last) = Rows.Visible; row <= last; row++)
        {
            var bounds = RowBounds(row);
            var room = new Rectangle(bounds.X + ((bounds.Width - Scaled(PreviewWidth)) / 2), bounds.Y + (Scaled(PreviewGap) / 2), Scaled(PreviewWidth), Scaled(PreviewHeight));
            var size = _view.ThumbnailSize(row, room.Size);
            var paper = new Rectangle(room.X + ((room.Width - size.Width) / 2), room.Y + ((room.Height - size.Height) / 2), size.Width, size.Height);
            var border = paper;
            var thickness = Scaled(row == current ? 2 : 1);
            border.Inflate(thickness, thickness);
            var edge = row == hoveredRow ? palette.Icon : palette.Thumb;
            frame.Fill(Rectangle.Intersect(border, ListArea), row == current ? palette.Accent : edge);
            _view.DrawThumbnail(frame, ListArea, row, paper, darkPages, missing);
            var label = Rectangle.FromLTRB(bounds.Left, room.Bottom, bounds.Right, room.Bottom + Scaled(LabelHeight));
            text.Draw(frame.Dc, _view.LabelOf(row), label, row == current ? palette.Icon : palette.Muted, DRAW_TEXT_FORMAT.DT_CENTER);
        }
    }

    private Rectangle RowBounds(int row) => new(_area.Left, ListArea.Top + Rows.Top(row), _area.Width, Rows.RowHeight);

    // Deeply nested entries stop moving right, so their titles stay readable.
    private Rectangle ChevronOf(int row)
    {
        var bounds = RowBounds(row);
        var indent = Math.Min(_view.Contents![row].Level * Scaled(Indent), _area.Width / 2);
        return new Rectangle(bounds.Left + Scaled(Gap) + indent, bounds.Top, Scaled(Chevron), bounds.Height);
    }

    private int Scaled(int length) => (int)(length * _dpiScale);
}