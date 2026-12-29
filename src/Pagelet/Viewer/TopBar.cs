using System.Drawing;
using Pagelet.Native;
using Windows.Win32.Graphics.Gdi;

namespace Pagelet.Viewer;

internal sealed record TopBarState(string Page, string Zoom, ZoomMode ZoomMode, bool DarkPages, ViewCommand? Hovered);

// The strip above the pages. Sizes are for 96 dpi and scale with the window.
internal static class TopBar
{
    private const int Height96 = 40;
    private const int Button = 30;
    private const int Gap = 4;
    private const int Group = 14;
    private const int PageField = 120;
    private const int ZoomField = 56;

    private static readonly (ViewCommand Command, int Width, int Before, string Tip)[] Left =
    [
        (ViewCommand.EditPage, PageField, Group, "Go to page (Ctrl+G)"),
        (ViewCommand.ZoomOut, Button, Group, "Zoom out (Ctrl+minus)"),
        (ViewCommand.EditZoom, ZoomField, Gap, "Zoom"),
        (ViewCommand.ZoomIn, Button, Gap, "Zoom in (Ctrl+plus)"),
        (ViewCommand.FitWidth, Button, Group, "Fit width (Ctrl+2)"),
        (ViewCommand.FitPage, Button, Gap, "Fit page (Ctrl+0)"),
        (ViewCommand.RotateLeft, Button, Group, "Rotate left (Ctrl+Shift+minus)"),
        (ViewCommand.RotateRight, Button, Gap, "Rotate right (Ctrl+Shift+plus)"),
        (ViewCommand.DarkPages, Button, Group, "Dark pages (D)"),
    ];

    public static int Height(float dpiScale) => (int)(Height96 * dpiScale);

    public static IReadOnlyList<(ViewCommand Command, Rectangle Bounds, string Tip)> Items(float dpiScale)
    {
        var items = new List<(ViewCommand, Rectangle, string)>();
        float x = 0;
        var top = (Height96 - Button) / 2f;
        foreach (var (command, width, before, tip) in Left)
        {
            x += before;
            items.Add((command, Rectangle.Round(new RectangleF(x * dpiScale, top * dpiScale, width * dpiScale, Button * dpiScale)), tip));
            x += width;
        }

        return items;
    }

    public static ViewCommand? HitTest(Point point, float dpiScale) =>
        Items(dpiScale).Where(i => i.Bounds.Contains(point)).Select(i => (ViewCommand?)i.Command).FirstOrDefault();

    public static void Draw(DibSurface frame, float dpiScale, Palette palette, TopBarState state, TextPainter text)
    {
        var bar = new Rectangle(0, 0, frame.Size.Width, Height(dpiScale));
        frame.Fill(bar, palette.Bar);
        foreach (var (command, bounds, _) in Items(dpiScale))
        {
            var field = command is ViewCommand.EditPage or ViewCommand.EditZoom;
            if (command == state.Hovered || field)
            {
                frame.Fill(Rectangle.Intersect(bounds, bar), command == state.Hovered ? palette.Hover : palette.Field);
            }

            if (field)
            {
                text.Draw(frame.Dc, command == ViewCommand.EditPage ? state.Page : state.Zoom, bounds, palette.Icon, DRAW_TEXT_FORMAT.DT_CENTER);
            }
            else
            {
                var active = command switch
                {
                    ViewCommand.FitWidth => state.ZoomMode == ZoomMode.FitWidth,
                    ViewCommand.FitPage => state.ZoomMode == ZoomMode.FitPage,
                    ViewCommand.DarkPages => state.DarkPages,
                    _ => false,
                };
                Icons.Draw(command, frame.Pixels(), frame.Size.Width, bar, bounds, dpiScale, active ? Palette.Accent : palette.Icon);
            }
        }
    }
}