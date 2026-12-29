namespace Pagelet.Viewer;

// A scrolled column of rows of the same height, in pixels.
internal sealed class RowList
{
    private int? _followed;

    public int Count { get; private set; }

    public int RowHeight { get; private set; } = 1;

    public int View { get; private set; }

    public double Y { get; private set; }

    public (int First, int Last) Visible => ((int)Y / RowHeight, Math.Min(Count - 1, (int)(Y + View - 1) / RowHeight));

    private double Content => (double)Count * RowHeight;

    public void Layout(int count, int rowHeight, int view)
    {
        var y = Y / RowHeight * rowHeight;
        (Count, RowHeight, View) = (count, rowHeight, view);
        ScrollTo(y);
    }

    public void ScrollTo(double y) => Y = Math.Clamp(y, 0, Math.Max(0, Content - View));

    public int Top(int row) => (int)(((double)row * RowHeight) - Y);

    public int? RowAt(int y) => y >= 0 && y < View && (int)(Y + y) / RowHeight is var row && row < Count ? row : null;

    // Shows the row when it becomes the current one; after that the list stays where the user scrolls it.
    public void Follow(int? row)
    {
        if (row == _followed || row == null || View <= 0)
        {
            return;
        }

        _followed = row;
        if (Top(row.Value) < 0 || Top(row.Value) + RowHeight > View)
        {
            ScrollTo(((double)row.Value * RowHeight) - ((View - RowHeight) / 2.0));
        }
    }

    public ScrollBar ScrollBar(int minThumb) => new(View, View, Content, Y, minThumb);
}