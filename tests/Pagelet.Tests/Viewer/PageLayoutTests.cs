using System.Drawing;
using Pagelet.Viewer;

namespace Pagelet.Tests.Viewer;

public sealed class PageLayoutTests
{
    private static readonly SizeF[] Pages = [new(600, 800), new(1200, 800), new(600, 800)];
    private static readonly Size View = new(618, 418);

    [Test]
    public void FitWidth_MixedSizes_FitsEachPageByItsOwnWidth()
    {
        var layout = new PageLayout(Pages, View, new Zoom(ZoomMode.FitWidth), rotation: 0, pixelsPerPoint: 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(layout[0], Is.EqualTo(new PageBox(9, 9, new Size(600, 800), 1)));
            Assert.That(layout[1], Is.EqualTo(new PageBox(818, 9, new Size(600, 400), 0.5f)));
            Assert.That(layout.Height, Is.EqualTo(9 + 800 + 9 + 400 + 9 + 800 + 9));
            Assert.That(layout.Width, Is.EqualTo(View.Width));
        }
    }

    [Test]
    public void FitPage_TallPage_ShowsItWholeAndCentred()
    {
        var layout = new PageLayout(Pages, View, new Zoom(ZoomMode.FitPage), rotation: 0, pixelsPerPoint: 1);

        Assert.That(layout[0], Is.EqualTo(new PageBox(9, 159, new Size(300, 400), 0.5f)));
    }

    [Test]
    public void Custom_WiderThanView_GrowsTheContent()
    {
        var layout = new PageLayout(Pages, View, Zoom.Custom(2), rotation: 0, pixelsPerPoint: 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(layout.Width, Is.EqualTo(2400 + 18));
            Assert.That(layout[0].Left, Is.EqualTo((2418 - 1200) / 2));
        }
    }

    [Test]
    public void Rotation_Quarter_SwapsWidthAndHeight()
    {
        var layout = new PageLayout(Pages, View, Zoom.Custom(1), rotation: 90, pixelsPerPoint: 1);

        Assert.That(layout[0].Size, Is.EqualTo(new Size(800, 600)));
    }

    [TestCase(0, 0)]
    [TestCase(9, 0)]
    [TestCase(817, 0)]
    [TestCase(818, 1)]
    [TestCase(1_000_000, 2)]
    public void PageAt_AnyHeight_FindsThePageStartingAtOrAboveIt(double y, int expected)
    {
        var layout = new PageLayout(Pages, View, new Zoom(ZoomMode.FitWidth), rotation: 0, pixelsPerPoint: 1);

        Assert.That(layout.PageAt(y), Is.EqualTo(expected));
    }
}