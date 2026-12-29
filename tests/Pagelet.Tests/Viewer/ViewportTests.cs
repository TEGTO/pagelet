using System.Drawing;
using Pagelet.Viewer;

namespace Pagelet.Tests.Viewer;

public sealed class ViewportTests
{
    private Viewport _viewport = null!;

    [SetUp]
    public void SetUp()
    {
        _viewport = new Viewport();
        _viewport.Resize(new Size(618, 418), pixelsPerPoint: 1);
        _viewport.SetPages([.. Enumerable.Repeat(new SizeF(600, 800), 10)]);
    }

    [Test]
    public void SetPages_FirstTime_StartsAtTheTopFittedToWidth()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_viewport.Y, Is.Zero);
            Assert.That(_viewport.CurrentPage, Is.Zero);
            Assert.That(_viewport.CurrentFactor, Is.EqualTo(1));
        }
    }

    [Test]
    public void GlideBy_Twice_ApproachesTheSumWithoutPassingIt()
    {
        var at = new List<double>();
        _viewport.GlideBy(0, 100, TimeSpan.Zero);
        _viewport.Glide(TimeSpan.FromMilliseconds(10));
        at.Add(_viewport.Y);
        _viewport.GlideBy(0, 100, TimeSpan.FromMilliseconds(10));
        for (var time = 20; time <= 400; time += 10)
        {
            _viewport.Glide(TimeSpan.FromMilliseconds(time));
            at.Add(_viewport.Y);
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(at, Is.Ordered);
            Assert.That(at[0], Is.InRange(1, 99));
            Assert.That(at[^1], Is.EqualTo(200));
            Assert.That(_viewport.IsGliding, Is.False);
        }
    }

    [Test]
    public void GlideBy_BeyondTheStart_EndsThere()
    {
        _viewport.GlideBy(0, -100, TimeSpan.Zero);
        _viewport.Glide(TimeSpan.FromMilliseconds(10));

        Assert.That((_viewport.Y, _viewport.IsGliding), Is.EqualTo((0.0, false)));
    }

    [Test]
    public void OneAtATime_PlaceNearTheEndOfAPage_StaysOnThatPage()
    {
        _viewport.Arrange(new Arrangement(1, false, IsContinuous: false));

        _viewport.GoTo(3, new PointF(0, 790));

        Assert.That(_viewport.VisiblePages, Is.EqualTo((3, 3)));
    }

    [Test]
    public void OneAtATime_ManySmallSteps_TurnOnlyAfterSomeWay()
    {
        _viewport.Arrange(new Arrangement(1, false, IsContinuous: false));
        _viewport.ScrollBy(0, 1e6);
        var pages = new List<int>();

        for (var i = 0; i < 6; i++)
        {
            _viewport.ScrollBy(0, 10);
            pages.Add(_viewport.CurrentPage);
        }

        Assert.That(pages, Is.EqualTo([0, 0, 1, 1, 1, 1]));
    }

    [Test]
    public void ScrollTo_WhileGliding_EndsTheGlide()
    {
        _viewport.GlideBy(0, 100, TimeSpan.Zero);
        _viewport.ScrollTo(0, 500);
        _viewport.Glide(TimeSpan.FromSeconds(1));

        Assert.That(_viewport.Y, Is.EqualTo(500));
    }

    [Test]
    public void NoPages_AnyCommand_DoesNothing()
    {
        var empty = new Viewport();
        empty.ZoomBy(2, Point.Empty);
        empty.Rotate(90);
        empty.GoTo(3);
        empty.ScrollBy(10, 10);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(empty.Y, Is.Zero);
            Assert.That(empty.VisiblePages, Is.EqualTo((0, -1)));
        }
    }

    [Test]
    public void GoTo_Page_PutsItsTopAtTheTopOfTheView()
    {
        _viewport.GoTo(4);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_viewport.CurrentPage, Is.EqualTo(4));
            Assert.That(_viewport.Bounds(4).Top, Is.EqualTo(_viewport.Layout.Margin));
        }
    }

    [TestCase(-5, 0)]
    [TestCase(99, 9)]
    public void GoTo_OutOfRange_StopsAtTheEnds(int page, int expected)
    {
        _viewport.GoTo(page);

        Assert.That(_viewport.CurrentPage, Is.EqualTo(expected));
    }

    [Test]
    public void ScrollBy_PastTheEnd_StopsWithTheLastPageOnScreen()
    {
        _viewport.ScrollBy(0, 1e9);

        Assert.That(_viewport.Y, Is.EqualTo(_viewport.Layout.Height - 418));
    }

    [TestCase(1.5f)]
    [TestCase(0.7f)]
    public void ZoomBy_CursorOnThePage_KeepsThePointUnderIt(float factor)
    {
        _viewport.ScrollTo(0, 2000);
        var cursor = new Point(300, 200);
        var (pageBefore, yBefore) = Under(cursor);

        _viewport.ZoomBy(factor, cursor);

        var (pageAfter, yAfter) = Under(cursor);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_viewport.CurrentFactor, Is.EqualTo(factor).Within(0.001));
            Assert.That(pageAfter, Is.EqualTo(pageBefore));
            Assert.That(yAfter, Is.EqualTo(yBefore).Within(0.003));
        }
    }

    [TestCase(1000f, Zoom.Max)]
    [TestCase(0.0001f, Zoom.Min)]
    public void ZoomBy_BeyondTheLimits_StopsThere(float factor, float expected)
    {
        _viewport.ZoomBy(factor, Point.Empty);

        Assert.That(_viewport.CurrentFactor, Is.EqualTo(expected).Within(0.001));
    }

    [Test]
    public void Resize_FitWidth_KeepsTheTextAtTheTop()
    {
        _viewport.ScrollTo(0, 2000);
        var (_, yBefore) = Under(Point.Empty);

        _viewport.Resize(new Size(1218, 900), pixelsPerPoint: 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_viewport.CurrentFactor, Is.EqualTo(2));
            Assert.That(Under(Point.Empty).Y, Is.EqualTo(yBefore).Within(0.003));
        }
    }

    [Test]
    public void SetPages_RealSizesArriveLater_StaysOnTheSamePage()
    {
        _viewport.GoTo(5);

        _viewport.SetPages([.. Enumerable.Repeat(new SizeF(600, 400), 5), .. Enumerable.Repeat(new SizeF(600, 800), 5)]);

        Assert.That(_viewport.CurrentPage, Is.EqualTo(5));
    }

    [TestCase(90, 90)]
    [TestCase(-90, 270)]
    public void Rotate_AnyDirection_KeepsTheCurrentPage(int degrees, int expected)
    {
        _viewport.GoTo(3);

        _viewport.Rotate(degrees);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_viewport.Rotation, Is.EqualTo(expected));
            Assert.That(_viewport.CurrentPage, Is.EqualTo(3));
        }
    }

    private (int Page, double Y) Under(Point point)
    {
        var page = _viewport.Layout.PageAt(_viewport.Y + point.Y);
        var bounds = _viewport.Bounds(page);
        return (page, (point.Y - bounds.Top) / (double)bounds.Height);
    }

    [Test]
    public void ToPage_EveryRotation_UndoesToScreen([Values(0, 90, 180, 270)] int rotation)
    {
        _viewport.Rotate(rotation);
        _viewport.GoTo(2);

        var screen = _viewport.ToScreen(2, new RectangleF(100, 200, 40, 20));
        var (page, at) = _viewport.ToPage(new Point(screen.X + (screen.Width / 2), screen.Y + (screen.Height / 2)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Is.EqualTo(2));
            Assert.That(at.X, Is.EqualTo(120).Within(2));
            Assert.That(at.Y, Is.EqualTo(210).Within(2));
        }
    }

    [Test]
    public void ToScreen_TurnedRight_PutsTheTopLeftCornerAtTheTopRight()
    {
        _viewport.Rotate(90);
        var page = _viewport.Bounds(0);
        var corner = _viewport.ToScreen(0, new RectangleF(0, 0, 10, 10));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(corner.Right, Is.EqualTo(page.Right).Within(1));
            Assert.That(corner.Top, Is.EqualTo(page.Top).Within(1));
        }
    }

    [Test]
    public void Reveal_AreaOnScreen_DoesNotScroll()
    {
        _viewport.Reveal(0, new RectangleF(10, 100, 50, 10));

        Assert.That(_viewport.Y, Is.Zero);
    }

    [Test]
    public void Reveal_AreaElsewhere_BringsItToTheMiddle()
    {
        _viewport.Reveal(4, new RectangleF(10, 300, 50, 10));

        Assert.That(_viewport.ToScreen(4, new RectangleF(10, 300, 50, 10)).Top, Is.EqualTo(204).Within(1));
    }

    [Test]
    public void GoTo_PointOnAPage_PutsItNearTheTop()
    {
        _viewport.GoTo(3, new PointF(0, 500));

        Assert.That(_viewport.ToScreen(3, new RectangleF(0, 500, 1, 1)).Top, Is.EqualTo(_viewport.Layout.Margin));
    }

    [Test]
    public void Restore_InAnotherWindowSize_ShowsTheSamePlaceZoomAndRotation()
    {
        _viewport.Rotate(90);
        _viewport.SetZoom(Zoom.Custom(3));
        _viewport.ScrollTo(700, _viewport.Layout[6].Top + 90);
        var state = _viewport.State;
        var other = new Viewport();
        other.Resize(new Size(500, 300), pixelsPerPoint: 1);
        other.SetPages([.. Enumerable.Repeat(new SizeF(600, 800), 10)]);

        other.Restore(state);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(other.Place.Page, Is.EqualTo(6));
            Assert.That(other.Place.Offset, Is.EqualTo(state.Place.Offset).Within(0.001));
            Assert.That(other.State.Across, Is.EqualTo(state.Across).Within(0.001));
            Assert.That((other.Zoom, other.Rotation), Is.EqualTo((Zoom.Custom(3), 90)));
        }
    }

    [Test]
    public void GoTo_PlaceAfterZooming_ReturnsToTheSameLine()
    {
        _viewport.GoTo(3, new PointF(0, 400));
        var place = _viewport.Place;
        _viewport.SetZoom(Zoom.Custom(2));
        _viewport.GoTo(0);
        _viewport.GoTo(place);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_viewport.Place.Page, Is.EqualTo(3));
            Assert.That(_viewport.Place.Offset, Is.EqualTo(place.Offset).Within(0.001));
        }
    }
}