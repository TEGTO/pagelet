using System.Drawing;
using Pagelet.Document;

namespace Pagelet.Viewer;

internal static class PageFrame
{
    public const uint Background = 0xFF1E1E24;

    public static void Draw(PdfDocument document, int page, Span<uint> frame, Size size)
    {
        frame.Fill(Background);
        var (scale, bounds) = PageFit.Width(document.PageSize(page), size);
        var visible = Rectangle.Intersect(bounds, new Rectangle(Point.Empty, size));
        if (visible.IsEmpty)
        {
            return;
        }

        var pixels = new uint[visible.Width * visible.Height];
        document.Render(page, scale, rotation: 0, pixels, visible.Size);
        for (var row = 0; row < visible.Height; row++)
        {
            pixels.AsSpan(row * visible.Width, visible.Width).CopyTo(frame[(((visible.Y + row) * size.Width) + visible.X)..]);
        }
    }
}