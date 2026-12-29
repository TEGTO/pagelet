using Pagelet.Viewer;

namespace Pagelet.Tests.Viewer;

public sealed class CursorTests
{
    private const int Side = 45;
    private const int Middle = Side / 2;

    [Test]
    public void Ring_AnyLine_IsAsWideAndEmptyInside()
    {
        var pixels = Cursors.Ring(Side, 1, 30);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pixels[At(Middle, Middle)] >> 24, Is.Zero);
            Assert.That(pixels[At(Middle - 15, Middle)] >> 24, Is.EqualTo(255));
            Assert.That(pixels[At(Middle - 7, Middle)] >> 24, Is.Zero);
            Assert.That(pixels[At(0, 0)] >> 24, Is.Zero);
        }
    }

    private static int At(int x, int y) => (y * Side) + x;
}