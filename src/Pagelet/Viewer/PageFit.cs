using System.Drawing;

namespace Pagelet.Viewer;

// Where a page goes in the window: scaled to its width, centred, from the top.
internal static class PageFit
{
    public const int Margin = 12;

    public static (float Scale, Rectangle Bounds) Width(SizeF page, Size window)
    {
        var width = Math.Max(1, window.Width - (2 * Margin));
        var scale = width / page.Width;
        return (scale, new Rectangle(Margin, Margin, width, Math.Max(1, (int)MathF.Round(page.Height * scale))));
    }
}