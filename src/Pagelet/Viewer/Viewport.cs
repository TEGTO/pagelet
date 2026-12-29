using Pagelet.Navigation;
using System.Drawing;

namespace Pagelet.Viewer;

// What part of the document is on screen: scroll position, zoom and rotation. Points are relative to the page area.
internal sealed class Viewport
{
    // Most of a glide is over after three times this long.
    // At 96 dpi; less than one notch of the wheel.
    private const float TurnDistance = 40;

    private static readonly TimeSpan GlideTime = TimeSpan.FromMilliseconds(35);

    private SizeF[] _pages = [];
    private (double X, double Y)? _target;
    private TimeSpan _glidedAt;
    private float _pixelsPerPoint = 96 / 72f;
    private Arrangement _arrangement = Arrangement.Column;
    private int _covered;
    private double _beyond;

    public Viewport() => Layout = Build();

    public PageLayout Layout { get; private set; }

    public Size Size { get; private set; } = new(1, 1);

    public Zoom Zoom { get; private set; } = new(ZoomMode.FitWidth);

    public int Rotation { get; private set; }

    public double X { get; private set; }

    public double Y { get; private set; }

    public bool IsContinuous => _arrangement.IsContinuous;

    public bool IsGliding => _target != null;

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

    public (int First, int Last) VisiblePages => IsEmpty ? (0, -1) : (Layout.PageAt(Y), Layout.LastPageAt(Y + Size.Height - 1));

    public float CurrentFactor => IsEmpty ? 1 : Layout[CurrentPage].Scale / _pixelsPerPoint;

    public void SetPages(SizeF[] pages) => Change(() => _pages = pages, Point.Empty);

    // Covered is height that a toolbar takes for now; it does not change the zoom.
    public void Resize(Size size, float pixelsPerPoint, int covered = 0) =>
        Change(() => (Size, _pixelsPerPoint, _covered) = (new Size(Math.Max(1, size.Width), Math.Max(1, size.Height)), pixelsPerPoint, covered), Point.Empty);

    public void Arrange(Arrangement arrangement)
    {
        if (arrangement != _arrangement)
        {
            var page = CurrentPage;
            _arrangement = arrangement;
            Layout = Build();
            GoTo(page);
        }
    }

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

    // One row at a time, scrolling past its end turns to the next one, after that distance.
    public void ScrollBy(double x, double y, double? turnAfter = null)
    {
        if (!TurnPage(y, turnAfter))
        {
            DragTo(X + x, Y + y);
        }
    }

    // Stays with what is on screen now.
    public void DragTo(double x, double y) => ScrollTo(x, y, Layout.PageAt(Y));

    // To the next or previous row of pages, from its top.
    public void StepPage(int direction, TimeSpan? glideFrom = null)
    {
        if (IsEmpty)
        {
            return;
        }

        var page = Layout.Step(CurrentPage, direction);
        if (glideFrom is { } now && _arrangement.IsContinuous)
        {
            GlideBy(0, Layout[page].Top - Layout.Margin - Y, now);
        }
        else
        {
            GoTo(page);
        }
    }

    // Scrolls over the next few frames; Glide moves it on. More of them add up.
    public void GlideBy(double x, double y, TimeSpan now)
    {
        if (TurnPage(y, null))
        {
            return;
        }

        if (_target == null)
        {
            _glidedAt = now;
        }

        var (fromX, fromY) = _target ?? (X, Y);
        _target = Limit(fromX + x, fromY + y, Layout.PageAt(Y));
    }

    public void Glide(TimeSpan now)
    {
        if (_target is not var (x, y))
        {
            return;
        }

        var left = Math.Exp(-((now - _glidedAt) / GlideTime));
        double leftX = (x - X) * left, leftY = (y - Y) * left;
        if (Math.Abs(leftX) < 0.5 && Math.Abs(leftY) < 0.5)
        {
            ScrollTo(x, y);
            return;
        }

        (X, Y, _glidedAt) = (x - leftX, y - leftY, now);
    }

    public void Stop() => _target = null;

    // Any other way of moving ends a glide.
    public void ScrollTo(double x, double y) => ScrollTo(x, y, Layout.PageAt(y + (Size.Height / 2.0)));

    // So that this page is on screen, when not all are.
    private void ScrollTo(double x, double y, int page)
    {
        Stop();
        (X, Y) = Limit(x, y, page);
    }

    private (double X, double Y) Limit(double x, double y, int page)
    {
        var (start, end) = Layout.Around(page);
        return (Math.Clamp(x, 0, Layout.Width - Size.Width), IsEmpty ? 0 : Math.Clamp(y, start, Math.Max(start, end - Size.Height)));
    }

    // True if the scrolling is used up: by a turn, or by the way to one.
    private bool TurnPage(double y, double? turnAfter)
    {
        if (_arrangement.IsContinuous || IsEmpty || y.Equals(0))
        {
            return false;
        }

        var page = Layout.PageAt(Y);
        var (start, end) = Layout.Around(page);
        var at = _target?.Y ?? Y;
        if (y > 0 ? at < end - Size.Height - 0.5 : at > start + 0.5)
        {
            _beyond = 0;
            return false;
        }

        _beyond = Math.Sign(_beyond) == Math.Sign(y) ? _beyond + y : y;
        if (Math.Abs(_beyond) < (turnAfter ?? (TurnDistance * _pixelsPerPoint * 72 / 96)))
        {
            return true;
        }

        _beyond = 0;
        var next = Layout.Step(page, Math.Sign(y));
        if (next != page)
        {
            var (from, to) = Layout.Around(next);
            ScrollTo(X, y > 0 ? from : to, next);
        }

        return true;
    }

    // Where a page is on screen.
    public Rectangle Bounds(int page)
    {
        var box = Layout[page];
        return new Rectangle(new Point(box.Left - (int)Math.Round(X), (int)(box.Top - (long)Math.Round(Y))), box.Size);
    }

    public Place Place
    {
        get
        {
            if (IsEmpty)
            {
                return default;
            }

            var page = Layout.PageAt(Y);
            return new Place(page, (Y - Layout[page].Top) / Layout[page].Size.Height);
        }
    }

    // Across is the middle of the screen as a share of the document's width.
    public DocumentState State => new(Place, (X + (Size.Width / 2.0)) / Layout.Width, Zoom, Rotation);

    public void Restore(DocumentState state)
    {
        (Zoom, Rotation) = (state.Zoom, state.Rotation);
        Layout = Build();
        if (!IsEmpty)
        {
            GoTo(state.Place);
            ScrollTo((state.Across * Layout.Width) - (Size.Width / 2.0), Y);
        }
    }

    // In points, as the page is turned now.
    public SizeF PageSize(int page) => Rotation % 180 == 0 ? _pages[page] : new SizeF(_pages[page].Height, _pages[page].Width);

    public void GoTo(int page)
    {
        if (!IsEmpty)
        {
            page = Math.Clamp(page, 0, _pages.Length - 1);
            ScrollTo(X, Layout[page].Top - Layout.Margin, page);
        }
    }

    public void GoTo(Place place)
    {
        var page = Math.Min(place.Page, Layout.PageCount - 1);
        ScrollTo(X, Layout[page].Top + (place.Offset * Layout[page].Size.Height), page);
    }

    // Brings a point of a page to the top of the screen.
    public void GoTo(int page, PointF target)
    {
        var at = InDocument(page, new RectangleF(target, SizeF.Empty));
        ScrollTo(at.X >= X && at.X < X + Size.Width ? X : at.X - Layout.Margin, at.Y - Layout.Margin, page);
    }

    // Scrolls only if the area is not on screen yet, and then to the middle.
    public void Reveal(int page, RectangleF area)
    {
        var at = InDocument(page, area);
        ScrollTo(Centred(at.X, at.Size.Width, X, Size.Width), Centred(at.Y, at.Size.Height, Y, Size.Height), page);

        static double Centred(double start, float length, double position, int view) =>
            start >= position && start + length <= position + view ? position : start + ((length - view) / 2);
    }

    // The page at a point on screen, or the nearest one above, and the point on it: unrotated, in points.
    public (int Page, PointF At) ToPage(Point screen)
    {
        var page = Layout.PageNear(X + screen.X, Y + screen.Y);
        return (page, On(page, screen));
    }

    // The nearest point on that page.
    public PointF ToPage(int page, Point screen)
    {
        var at = On(page, screen);
        return new PointF(Math.Clamp(at.X, 0, _pages[page].Width), Math.Clamp(at.Y, 0, _pages[page].Height));
    }

    public SizeF UnturnedSize(int page) => _pages[page];

    public PointF ToScreen(int page, PointF point)
    {
        var (bounds, at) = (Bounds(page), Scaled(page, new RectangleF(point, SizeF.Empty)));
        return new PointF(bounds.X + at.X, bounds.Y + at.Y);
    }

    public Rectangle ToScreen(int page, RectangleF area)
    {
        var bounds = Bounds(page);
        var scaled = Scaled(page, area);
        return Rectangle.FromLTRB(
            bounds.X + (int)MathF.Floor(scaled.Left), bounds.Y + (int)MathF.Floor(scaled.Top),
            bounds.X + (int)MathF.Ceiling(scaled.Right), bounds.Y + (int)MathF.Ceiling(scaled.Bottom));
    }

    private PointF On(int page, Point screen)
    {
        var bounds = Bounds(page);
        var scale = Layout[page].Scale;
        float x = (screen.X - bounds.X) / scale, y = (screen.Y - bounds.Y) / scale;
        var size = _pages[page];
        return Rotation switch
        {
            90 => new PointF(y, size.Height - x),
            180 => new PointF(size.Width - x, size.Height - y),
            270 => new PointF(size.Width - y, x),
            _ => new PointF(x, y),
        };
    }

    // The top left corner in pixels from the start of the document. Doubles: long documents are beyond what a float counts exactly.
    private (double X, double Y, SizeF Size) InDocument(int page, RectangleF area)
    {
        var scaled = Scaled(page, area);
        return (Layout[page].Left + (double)scaled.Left, Layout[page].Top + (double)scaled.Top, scaled.Size);
    }

    // Pixels from the top left of the rotated page.
    private RectangleF Scaled(int page, RectangleF area)
    {
        var size = _pages[page];
        var turned = Rotation switch
        {
            90 => new RectangleF(size.Height - area.Bottom, area.Left, area.Height, area.Width),
            180 => new RectangleF(size.Width - area.Right, size.Height - area.Bottom, area.Width, area.Height),
            270 => new RectangleF(area.Top, size.Width - area.Right, area.Height, area.Width),
            _ => area,
        };
        var scale = Layout[page].Scale;
        return new RectangleF(turned.X * scale, turned.Y * scale, turned.Width * scale, turned.Height * scale);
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
        var index = Layout.PageNear(x, y);
        var before = Layout[index];
        change();
        Layout = Build();
        var after = Layout[Math.Min(index, Layout.PageCount - 1)];
        ScrollTo(
            Move(x, before.Left, before.Size.Width, after.Left, after.Size.Width) - anchor.X,
            Move(y, before.Top, before.Size.Height, after.Top, after.Size.Height) - anchor.Y, Math.Min(index, Layout.PageCount - 1));
    }

    // Points on the page scale with it; the margins around it don't.
    private static double Move(double at, long start, int length, long newStart, int newLength)
    {
        var inside = Math.Clamp(at, start, start + length);
        return newStart + ((inside - start) / length * newLength) + (at - inside);
    }

    private PageLayout Build() => new(_pages, Size, Zoom, Rotation, _pixelsPerPoint, _arrangement, _covered);
}