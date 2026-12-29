using Pagelet.Viewer;

namespace Pagelet.Tests.Viewer;

public sealed class PaletteTests
{
    [TestCase(true)]
    [TestCase(false)]
    public void CanvasHover_EitherTheme_StandsOutFromTheTabRow(bool isDark)
    {
        var palette = isDark ? Palette.Dark : Palette.Light;

        Assert.That(Math.Abs((int)(palette.CanvasHover & 0xFF) - (int)(palette.Canvas & 0xFF)), Is.GreaterThan(20));
    }
}