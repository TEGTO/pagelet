using System.Drawing;
using Pagelet.Annotations;
using Pagelet.Native;
using Pagelet.Navigation;

namespace Pagelet.Viewer;

// The small toolbar beside selected text or a selected annotation.
internal static class SelectionBar
{
    private const int Button = 30;
    private const int Swatch = 24;
    private const int Padding = 1;
    private const int Distance = 14;

    private static readonly BarItem[] Copy = [new(ViewCommand.Copy, default, "Copy (Ctrl+C)")];
    private static readonly BarItem[] ForText = [.. Copy, .. AnnotateBar.Tools.Take(5).Select(t => new BarItem(t.Command, default, t.Tip))];
    private static readonly BarItem[] ForAnnotation =
        [.. Swatches.Commands.Select(c => new BarItem(c.Command, default, c.Tip)), new(ViewCommand.EditNote, default, "Text"), new(ViewCommand.Delete, default, "Delete (Del)")];

    public static IReadOnlyList<BarItem> TextItems(Point at, Size view, float dpiScale, bool canAnnotate) => Place(canAnnotate ? ForText : Copy, at, 0, view, dpiScale);

    public static IReadOnlyList<BarItem> AnnotationItems(Rectangle annotation, Size view, float dpiScale) =>
        Place(ForAnnotation, new Point(annotation.X + (annotation.Width / 2), annotation.Bottom), annotation.Height, view, dpiScale);

    public static Rectangle Bounds(IReadOnlyList<BarItem> items, float dpiScale)
    {
        var bounds = Rectangle.Union(items[0].Bounds, items[^1].Bounds);
        bounds.Inflate((int)Math.Ceiling(Padding * dpiScale), (int)Math.Ceiling(Padding * dpiScale));
        return bounds;
    }

    public static void Draw(DibSurface frame, Rectangle clip, IReadOnlyList<BarItem> items, float dpiScale, Palette palette, uint color, ViewCommand? hovered)
    {
        var bounds = Bounds(items, dpiScale);
        frame.Fill(Rectangle.Intersect(bounds, clip), palette.Thumb);
        bounds.Inflate(-1, -1);
        frame.Fill(Rectangle.Intersect(bounds, clip), palette.Bar);
        foreach (var (command, button, _) in items)
        {
            if (command == hovered)
            {
                frame.Fill(Rectangle.Intersect(button, clip), palette.Hover);
            }

            if (!Swatches.Draw(frame, clip, command, button, dpiScale, palette, new ToolStyle(color, 0)))
            {
                Icons.Draw(command, frame.Pixels(), frame.Size.Width, clip, button, dpiScale, palette.Icon);
            }
        }
    }

    // Below the point, or above it and what it belongs to at the bottom of the window.
    private static List<BarItem> Place(BarItem[] items, Point at, int above, Size view, float dpiScale)
    {
        var width = items.Sum(i => Width(i.Command));
        int height = (int)(Button * dpiScale), distance = (int)(Distance * dpiScale);
        var top = at.Y + distance + height <= view.Height ? at.Y + distance : at.Y - above - distance - height;
        var x = Math.Clamp(at.X - (width / 2), 1, Math.Max(1, view.Width - width - 1));
        var y = Math.Clamp(top, 1, Math.Max(1, view.Height - height - 1));
        var placed = new List<BarItem>(items.Length);
        foreach (var item in items)
        {
            placed.Add(item with { Bounds = new Rectangle(x, y, Width(item.Command), height) });
            x += Width(item.Command);
        }

        return placed;

        int Width(ViewCommand command) => (int)((Swatches.ColorOf(command) != null || command == ViewCommand.CustomColor ? Swatch : Button) * dpiScale);
    }
}

// Where the button was released and where the document was then: the toolbar goes away as soon as the pages move.
internal readonly record struct SelectionBarState(Point At, Place Place, double X, int Rotation)
{
    public bool IsAt(Viewport viewport) => viewport.Place == Place && viewport.X.Equals(X) && viewport.Rotation == Rotation;
}