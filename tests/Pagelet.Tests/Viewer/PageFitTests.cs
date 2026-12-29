using System.Drawing;
using Pagelet.Viewer;

namespace Pagelet.Tests.Viewer;

public sealed class PageFitTests
{
    [Test]
    public void Width_WindowWiderThanPage_ScalesPageToWindowMinusMargins()
    {
        var (scale, bounds) = PageFit.Width(new SizeF(100, 200), new Size(224, 100));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(scale, Is.EqualTo(2f));
            Assert.That(bounds, Is.EqualTo(new Rectangle(12, 12, 200, 400)));
        }
    }

    [Test]
    public void Width_WindowNarrowerThanMargins_StaysOnePixelWide()
    {
        var (_, bounds) = PageFit.Width(new SizeF(100, 200), new Size(10, 10));

        Assert.That(bounds.Width, Is.EqualTo(1));
    }
}