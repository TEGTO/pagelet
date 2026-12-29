using System.Drawing;

namespace Pagelet.Viewer;

// Scale is pixels per point; Top counts from the start of the document.
internal readonly record struct PageBox(long Top, int Left, Size Size, float Scale)
{
    public long Bottom => Top + Size.Height;
}

// Rows of pages below each other, centred, in pixels. Rebuilt on every zoom or resize, never on scrolling.
internal sealed class PageLayout
{
    private const float MarginPoints = 9;

    // Start and End: what can be scrolled through while the row is on screen, when only one is at a time.
    private readonly record struct Row(long Start, long End, int First, int Last);

    private readonly PageBox[] _pages;
    private readonly Row[] _rows;
    private readonly Arrangement _arrangement;

    // Covered is height that a toolbar takes for now: pages keep the size they have without it.
    public PageLayout(ReadOnlySpan<SizeF> sizes, Size view, Zoom zoom, int rotation, float pixelsPerPoint, Arrangement? arrangement = null, int covered = 0)
    {
        _arrangement = arrangement ?? Arrangement.Column;
        Margin = (int)MathF.Round(MarginPoints * pixelsPerPoint);
        _pages = new PageBox[sizes.Length];
        for (var i = 0; i < sizes.Length; i++)
        {
            var points = rotation % 180 == 0 ? sizes[i] : new SizeF(sizes[i].Height, sizes[i].Width);
            var scale = Scale(points, view with { Height = view.Height + covered }, zoom, _arrangement.Columns, pixelsPerPoint);
            _pages[i] = new PageBox(0, 0, new Size(Pixels(points.Width, scale), Pixels(points.Height, scale)), scale);
        }

        _rows = new Row[RowOf(sizes.Length - 1) + 1];
        long top = _arrangement.IsContinuous ? Margin : 0;
        for (var row = 0; row < _rows.Length; row++)
        {
            var (first, last) = (FirstOf(row), Math.Min(FirstOf(row + 1), sizes.Length) - 1);
            var height = _pages[first..(last + 1)].Max(p => p.Size.Height);
            var room = _arrangement.IsContinuous ? height : Math.Max(height + (2 * Margin), view.Height);
            for (var i = first; i <= last; i++)
            {
                _pages[i] = _pages[i] with { Top = top + ((room - height) / 2) + ((height - _pages[i].Size.Height) / 2) };
            }

            _rows[row] = new Row(top, top + room, first, last);
            top += room + (_arrangement.IsContinuous ? Margin : 0);
            Width = Math.Max(Width, WidthOf(_rows[row]) + (2 * Margin));
        }

        Height = top;
        Width = Math.Max(view.Width, Width);
        foreach (var row in _rows)
        {
            var left = (Width - WidthOf(row)) / 2;
            for (var i = row.First; i <= row.Last; i++)
            {
                _pages[i] = _pages[i] with { Left = left };
                left += _pages[i].Size.Width + Margin;
            }
        }
    }

    public int Margin { get; }

    public int Width { get; }

    public long Height { get; }

    public int PageCount => _pages.Length;

    public PageBox this[int page] => _pages[page];

    // The first page of the row at this height, or of the one above when it falls between two.
    public int PageAt(double y) => _rows.Length == 0 ? 0 : _rows[RowAt(y)].First;

    public int LastPageAt(double y) => _rows[RowAt(y)].Last;

    public int PageNear(double x, double y)
    {
        var row = _rows[RowAt(y)];
        var page = row.First;
        while (page < row.Last && x >= _pages[page + 1].Left - (Margin / 2))
        {
            page++;
        }

        return page;
    }

    // Between which heights the view can move without leaving what is shown together with the page.
    public (long Start, long End) Around(int page) => _arrangement.IsContinuous || _rows.Length == 0 ? (0, Height) : (_rows[RowOf(page)].Start, _rows[RowOf(page)].End);

    // The first page of the next or previous row; at either end that row's own.
    public int Step(int page, int direction) => _rows[Math.Clamp(RowOf(page) + direction, 0, _rows.Length - 1)].First;

    private int RowAt(double y)
    {
        int low = 0, high = _rows.Length - 1;
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (_rows[middle].Start <= y)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }

    // Places before the first page.
    private int Skipped => _arrangement.FirstAlone ? 1 : 0;

    private int RowOf(int page) => page < 0 ? -1 : (page + Skipped) / _arrangement.Columns;

    private int FirstOf(int row) => Math.Max(0, (row * _arrangement.Columns) - Skipped);

    // A last row that is not full keeps its pages at the left, but a cover is in the middle.
    private int WidthOf(Row row)
    {
        var count = row.Last - row.First + 1;
        var missing = _arrangement.FirstAlone && row.First == 0 ? 0 : _arrangement.Columns - count;
        return _pages[row.First..(row.Last + 1)].Sum(p => p.Size.Width) + ((count - 1) * Margin) + (missing * (_pages[row.Last].Size.Width + Margin));
    }

    private static float Scale(SizeF points, Size view, Zoom zoom, int columns, float pixelsPerPoint)
    {
        if (zoom.Mode == ZoomMode.Custom)
        {
            return zoom.Factor * pixelsPerPoint;
        }

        var margin = MarginPoints * pixelsPerPoint;
        var scale = (view.Width - ((columns + 1) * margin)) / (columns * points.Width);
        if (zoom.Mode == ZoomMode.FitPage)
        {
            scale = Math.Min(scale, (view.Height - (2 * margin)) / points.Height);
        }

        return Math.Clamp(scale, Zoom.Min * pixelsPerPoint, Zoom.Max * pixelsPerPoint);
    }

    private static int Pixels(float points, float scale) => Math.Max(1, (int)MathF.Round(points * scale));
}