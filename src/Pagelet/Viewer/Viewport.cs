using System.Drawing;

namespace Pagelet.Viewer;

// What part of the document is on screen: scroll position, zoom and rotation. Points are relative to the page area.
internal sealed class Viewport
{
    private SizeF[] _pages = [];
    private float _pixelsPerPoint = 96 / 72f;

    public Viewport() => Layout = Build();

    public PageLayout Layout { get; private set; }

    public Size Size { get; private set; } = new(1, 1);

    public Zoom Zoom { get; private set; } = new(ZoomMode.FitWidth);

    public int Rotation { get; private set; }

    public double X { get; private set; }

    public double Y { get; private set; }

    public bool IsEmpty => _pages.Length == 0;

    // The page most of which is visible; the first of equals.
    public int CurrentPage
    {
        get
        {
            var (first, last) = VisiblePages;
            int best = first;
            double bestShare = 0;
            for (var i = first; i <= last; i++)
            {
                var page = Layout[i];
                var share = (Math.Min(page.Bottom, Y + Size.Height) - Math.Max(page.Top, Y)) / page.Size.Height;
                if (share > bestShare)
                {
                    (best, bestShare) = (i, share);
                }
            }

            return best;
        }
    }

    public (int First, int Last) VisiblePages => IsEmpty ? (0, -1) : (Layout.PageAt(Y), Layout.PageAt(Y + Size.Height - 1));

    public float CurrentFactor => IsEmpty ? 1 : Layout[CurrentPage].Scale / _pixelsPerPoint;

    public void SetPages(SizeF[] pages) => Change(() => _pages = pages, Point.Empty);

    public void Resize(Size size, float pixelsPerPoint) =>
        Change(() => (Size, _pixelsPerPoint) = (new Size(Math.Max(1, size.Width), Math.Max(1, size.Height)), pixelsPerPoint), Point.Empty);

    public void SetZoom(Zoom zoom) => Change(() => Zoom = zoom, new Point(Size.Width / 2, 0));

    // Keeps the point under the cursor in place.
    public void ZoomBy(float factor, Point anchor)
    {
        var zoom = Zoom.Custom(CurrentFactor * factor);
        Change(() => Zoom = zoom, anchor);
    }

    public void Rotate(int degrees)
    {
        var page = CurrentPage;
        Rotation = (Rotation + degrees + 360) % 360;
        Layout = Build();
        GoTo(page);
    }

    public void ScrollBy(double x, double y) => ScrollTo(X + x, Y + y);

    public void ScrollTo(double x, double y)
    {
        X = Math.Clamp(x, 0, Layout.Width - Size.Width);
        Y = IsEmpty ? 0 : Math.Clamp(y, 0, Math.Max(0, Layout.Height - Size.Height));
    }

    public void GoTo(int page)
    {
        if (!IsEmpty)
        {
            ScrollTo(X, Layout[Math.Clamp(page, 0, _pages.Length - 1)].Top - Layout.Margin);
        }
    }

    // Where a page is on screen.
    public Rectangle Bounds(int page)
    {
        var box = Layout[page];
        return new Rectangle(new Point(box.Left - (int)Math.Round(X), (int)(box.Top - (long)Math.Round(Y))), box.Size);
    }

    private void Change(Action change, Point anchor)
    {
        if (IsEmpty)
        {
            change();
            Layout = Build();
            ScrollTo(0, 0);
            return;
        }

        double x = X + anchor.X, y = Y + anchor.Y;
        var index = Layout.PageAt(y);
        var before = Layout[index];
        change();
        Layout = Build();
        var after = Layout[Math.Min(index, Layout.PageCount - 1)];
        ScrollTo(
            Move(x, before.Left, before.Size.Width, after.Left, after.Size.Width) - anchor.X,
            Move(y, before.Top, before.Size.Height, after.Top, after.Size.Height) - anchor.Y);
    }

    // Points on the page scale with it; the margins around it don't.
    private static double Move(double at, long start, int length, long newStart, int newLength)
    {
        var inside = Math.Clamp(at, start, start + length);
        return newStart + ((inside - start) / length * newLength) + (at - inside);
    }

    private PageLayout Build() => new(_pages, Size, Zoom, Rotation, _pixelsPerPoint);
}