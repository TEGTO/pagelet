using System.Drawing;

namespace Pagelet.Viewer;

// Scale is pixels per point; Top counts from the start of the document.
internal readonly record struct PageBox(long Top, int Left, Size Size, float Scale)
{
    public long Bottom => Top + Size.Height;
}

// Pages below each other, centred, in pixels. Rebuilt on every zoom or resize, never on scrolling.
internal sealed class PageLayout
{
    private const float MarginPoints = 9;

    private readonly PageBox[] _pages;

    public PageLayout(ReadOnlySpan<SizeF> sizes, Size view, Zoom zoom, int rotation, float pixelsPerPoint)
    {
        Margin = (int)MathF.Round(MarginPoints * pixelsPerPoint);
        _pages = new PageBox[sizes.Length];
        long top = Margin;
        var widest = 0;
        for (var i = 0; i < sizes.Length; i++)
        {
            var points = rotation % 180 == 0 ? sizes[i] : new SizeF(sizes[i].Height, sizes[i].Width);
            var scale = Scale(points, view, zoom, pixelsPerPoint);
            var size = new Size(Pixels(points.Width, scale), Pixels(points.Height, scale));
            _pages[i] = new PageBox(top, 0, size, scale);
            top += size.Height + Margin;
            widest = Math.Max(widest, size.Width);
        }

        Height = top;
        Width = Math.Max(view.Width, widest + (2 * Margin));
        foreach (ref var page in _pages.AsSpan())
        {
            page = page with { Left = (Width - page.Size.Width) / 2 };
        }
    }

    public int Margin { get; }

    public int Width { get; }

    public long Height { get; }

    public int PageCount => _pages.Length;

    public PageBox this[int page] => _pages[page];

    // The page at this height, or the one above when it falls between two.
    public int PageAt(double y)
    {
        int low = 0, high = _pages.Length - 1;
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (_pages[middle].Top <= y)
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

    private static float Scale(SizeF points, Size view, Zoom zoom, float pixelsPerPoint)
    {
        if (zoom.Mode == ZoomMode.Custom)
        {
            return zoom.Factor * pixelsPerPoint;
        }

        var margins = 2 * MarginPoints * pixelsPerPoint;
        var scale = (view.Width - margins) / points.Width;
        if (zoom.Mode == ZoomMode.FitPage)
        {
            scale = Math.Min(scale, (view.Height - margins) / points.Height);
        }

        return Math.Clamp(scale, Zoom.Min * pixelsPerPoint, Zoom.Max * pixelsPerPoint);
    }

    private static int Pixels(float points, float scale) => Math.Max(1, (int)MathF.Round(points * scale));
}