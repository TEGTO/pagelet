using System.Drawing;
using Pagelet.Annotations;
using Pagelet.Native;
using Pagelet.Settings;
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
            SidebarPanel.Notes => (view.Annotations.All.Count, NoteHeight),
            _ => (view.Viewport.Layout.PageCount, PreviewHeight + LabelHeight + PreviewGap),
        };
        Rows.Layout(rows, Scaled(height), ListArea.Height);
    }

    public RowList Rows => _panel switch
    {
        SidebarPanel.Contents => _view.ContentsRows,
        SidebarPanel.Notes => _view.NoteRows,
        _ => _view.ThumbnailRows,
    };

    public Rectangle ListArea => Rectangle.FromLTRB(_area.Left, Math.Min(_area.Top + Scaled(HeaderHeight), _area.Bottom), _area.Right, _area.Bottom);

    public ScrollBar ScrollBar => Rows.ScrollBar(Scaled(32));

    public static IReadOnlyList<BarItem> Items(Rectangle area, float dpiScale)
    {
        int side = (int)(Button * dpiScale), gap = (int)(Gap * dpiScale);
        var first = new Rectangle(area.Left + gap, area.Top + gap, side, side);
        return [new(ViewCommand.ShowContents, first, "Contents"), new(ViewCommand.ShowThumbnails, first with { X = first.Right + gap }, "Thumbnails"),
            new(ViewCommand.ShowNotes, first with { X = first.Right + side + (2 * gap) }, "Notes")];
    }

    public bool IsOnEdge(Point at) => at.Y >= _area.Top && Math.Abs(at.X - _area.Right) <= Scaled(EdgeReach);

    public bool IsOnScrollBar(Point at) => ScrollBar.Needed && ListArea.Contains(at) && at.X >= _area.Right - Scaled(ScrollReach);

    public int? RowAt(Point at) => ListArea.Contains(at) && !IsOnScrollBar(at) ? Rows.RowAt(at.Y - ListArea.Top) : null;

    public void Click(Point at)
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
            ClickNote(_view.Annotations.All[row], BinOf(row).Contains(at));
            return;
        }

        var contents = _view.Contents!;
        var entry = contents[row];
        if (contents.HasChildren(row) && (entry.Page < 0 || ChevronOf(row).Contains(at)))
        {
            contents.Toggle(row);
        }
        else if (entry.Page >= 0 && entry.Page < _view.Viewport.Layout.PageCount)
        {
            _view.Jump(v => v.GoTo(entry.Page, entry.Target));
        }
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
    public List<TileRequest> Draw(DibSurface frame, Palette palette, bool darkPages, int? hoveredRow, bool isScrolling, TextPainter text)
    {
        frame.Fill(_area, palette.Bar);
        var missing = new List<TileRequest>();
        if (_panel == SidebarPanel.Contents)
        {
            _view.WantContents();
            DrawContents(frame, palette, hoveredRow, text);
        }
        else if (_panel == SidebarPanel.Notes)
        {
            _view.Annotations.List();
            DrawNotes(frame, palette, hoveredRow, text);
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

            var isActive = command == panel switch { SidebarPanel.Contents => ViewCommand.ShowContents, SidebarPanel.Notes => ViewCommand.ShowNotes, _ => ViewCommand.ShowThumbnails };
            Icons.Draw(command, frame.Pixels(), frame.Size.Width, area, bounds, dpiScale, isActive ? palette.Accent : palette.Icon);
        }
    }

    private void DrawContents(DibSurface frame, Palette palette, int? hoveredRow, TextPainter text)
    {
        if (_view.Contents is not { RowCount: > 0 } contents)
        {
            if (_view.Contents != null)
            {
                text.Draw(frame.Dc, "No contents in this PDF", ListArea with { Height = Math.Min(ListArea.Height, Scaled(2 * EntryHeight)) }, palette.Muted, DRAW_TEXT_FORMAT.DT_CENTER);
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

            text.Draw(frame.Dc, contents[row].Title, Rectangle.FromLTRB(chevron.Right, bounds.Top, bounds.Right - Scaled(ScrollReach), bounds.Bottom), palette.Icon, DRAW_TEXT_FORMAT.DT_LEFT);
        }
    }

    // One line for each: its colour, its text or else what it is, and its page, which gives way to a bin under the mouse.
    private void DrawNotes(DibSurface frame, Palette palette, int? hoveredRow, TextPainter text)
    {
        var notes = _view.Annotations.All;
        if (notes.Count == 0)
        {
            if (_view.Annotations.IsListed)
            {
                text.Draw(frame.Dc, "No notes in this PDF", ListArea with { Height = Math.Min(ListArea.Height, Scaled(2 * EntryHeight)) }, palette.Muted, DRAW_TEXT_FORMAT.DT_CENTER);
            }

            return;
        }

        var selected = _view.Annotations.Selected;
        for (var (row, last) = Rows.Visible; row <= last; row++)
        {
            var (note, bounds) = (notes[row], RowBounds(row));
            if (row == hoveredRow || note == selected)
            {
                frame.Fill(Rectangle.Intersect(bounds, ListArea), palette.Hover);
            }

            frame.Fill(Rectangle.Intersect(new Rectangle(bounds.X + Scaled(8), bounds.Y + Scaled(8), Scaled(4), bounds.Height - Scaled(16)), ListArea), note.Color);
            var title = note.Text.AsSpan().TrimStart();
            var line = title.IndexOf('\n') is >= 0 and var end ? title[..end] : title;
            var room = Rectangle.FromLTRB(bounds.Left + Scaled(20), bounds.Top, bounds.Right - Scaled(NoteEnd), bounds.Bottom);
            text.Draw(frame.Dc, line.IsEmpty ? note.Kind.Name() : line.ToString(), room, line.IsEmpty ? palette.Muted : palette.Icon, DRAW_TEXT_FORMAT.DT_LEFT);
            if (row == hoveredRow && CanDelete(note))
            {
                Icons.Draw(ViewCommand.Delete, frame.Pixels(), frame.Size.Width, ListArea, BinOf(row), _dpiScale * 0.85f, palette.Muted);
            }
            else
            {
                text.Draw(frame.Dc, _view.LabelOf(note.Page), Rectangle.FromLTRB(room.Right, bounds.Top, bounds.Right - Scaled(ScrollReach + Gap), bounds.Bottom), palette.Muted, DRAW_TEXT_FORMAT.DT_RIGHT);
            }
        }
    }

    private bool CanDelete(Annotation note) => note.IsEditable && _view.Annotations.Obstacle == null;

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