using Pagelet.Viewer;
using System.Drawing;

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

    [Test]
    public void Facing_CoverAlone_IsCentredAndTheOthersStandInPairs()
    {
        var layout = new PageLayout([.. Enumerable.Repeat(new SizeF(100, 200), 4)], View, Zoom.Custom(1), 0, 1, new Arrangement(2, FirstAlone: true, IsContinuous: true));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(layout[0], Is.EqualTo(new PageBox(9, 259, new Size(100, 200), 1)));
            Assert.That((layout[1].Top, layout[2].Top, layout[3].Top), Is.EqualTo((218L, 218L, 427L)));
            Assert.That((layout[1].Left, layout[2].Left), Is.EqualTo((204, 313)));
            Assert.That(layout[3].Left, Is.EqualTo(layout[1].Left));
            Assert.That(layout.PageNear(320, 230), Is.EqualTo(2));
        }
    }

    [Test]
    public void OneAtATime_SmallPages_EachHaveTheWholeViewToThemselves()
    {
        var layout = new PageLayout([.. Enumerable.Repeat(new SizeF(100, 200), 2)], View, Zoom.Custom(1), 0, 1, new Arrangement(1, false, IsContinuous: false));

        using (Assert.EnterMultipleScope())
        {
            Assert.That((layout[0].Top, layout[1].Top), Is.EqualTo((109L, 418L + 109)));
            Assert.That(layout.Around(1), Is.EqualTo((418L, 836L)));
        }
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