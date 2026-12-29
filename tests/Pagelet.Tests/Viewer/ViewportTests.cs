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
}