using System.Drawing;
using Pagelet.Native;
using Pagelet.Navigation;
using Windows.Win32.Graphics.Gdi;

namespace Pagelet.Viewer;

// The small toolbar beside selected text.
internal static class SelectionBar
{
    private const int Width = 78;
    private const int Height = 32;
    private const int IconSide = 30;
    private const int Distance = 14;

    // Below the pointer, or above it at the bottom of the window.
    public static Rectangle Place(Point at, Size view, float dpiScale)
    {
        int width = (int)(Width * dpiScale), height = (int)(Height * dpiScale), distance = (int)(Distance * dpiScale);
        var top = at.Y + distance + height <= view.Height ? at.Y + distance : at.Y - distance - height;
        return new Rectangle(Math.Clamp(at.X - (width / 2), 0, Math.Max(0, view.Width - width)), Math.Clamp(top, 0, Math.Max(0, view.Height - height)), width, height);
    }

    public static void Draw(DibSurface frame, Rectangle bounds, float dpiScale, Palette palette, bool hovered, TextPainter text)
    {
        frame.Fill(bounds, palette.Thumb);
        bounds.Inflate(-1, -1);
        frame.Fill(bounds, hovered ? palette.Hover : palette.Bar);
        var icon = bounds with { Width = (int)(IconSide * dpiScale) };
        Icons.Draw(ViewCommand.Copy, frame.Pixels(), frame.Size.Width, new Rectangle(Point.Empty, frame.Size), icon, dpiScale, palette.Icon);
        text.Draw(frame.Dc, "Copy", Rectangle.FromLTRB(icon.Right, bounds.Top, bounds.Right, bounds.Bottom), palette.Icon, DRAW_TEXT_FORMAT.DT_LEFT);
    }
}

// Where the toolbar is and where the document was then: it goes away as soon as the pages move.
internal readonly record struct SelectionBarState(Rectangle Bounds, Place Place, double X, int Rotation)
{
    public bool IsAt(Viewport viewport) => viewport.Place == Place && viewport.X.Equals(X) && viewport.Rotation == Rotation;
}