using System.Drawing;
using Pagelet.Annotations;
using Pagelet.Native;

namespace Pagelet.Viewer;

// The buttons that choose a colour or a line width.
internal static class Swatches
{
    private const float Side = 14;
    private const float Ring = 4;

    public static IReadOnlyList<(ViewCommand Command, string Tip)> Commands { get; } =
    [
        (ViewCommand.Color1, "Yellow"), (ViewCommand.Color2, "Green"), (ViewCommand.Color3, "Blue"), (ViewCommand.Color4, "Orange"), (ViewCommand.Color5, "Red"), (ViewCommand.Color6, "Black"),
        (ViewCommand.CustomColor, "Another colour"),
    ];

    public static IReadOnlyList<(ViewCommand Command, string Tip)> Widths { get; } = [(ViewCommand.Thin, "Thin"), (ViewCommand.Medium, "Medium"), (ViewCommand.Thick, "Thick")];

    public static uint? ColorOf(ViewCommand command) => command is >= ViewCommand.Color1 and <= ViewCommand.Color6 ? ToolStyles.Colors[command - ViewCommand.Color1] : null;

    public static float? WidthOf(ViewCommand command) => command is >= ViewCommand.Thin and <= ViewCommand.Thick ? ToolStyles.Widths[command - ViewCommand.Thin] : null;

    // False for any other button.
    public static bool Draw(DibSurface frame, Rectangle clip, ViewCommand command, Rectangle bounds, float dpiScale, Palette palette, ToolStyle style)
    {
        var center = new PointF(bounds.X + (bounds.Width / 2f), bounds.Y + (bounds.Height / 2f));
        if (WidthOf(command) is { } width)
        {
            var half = Side / 2 * dpiScale;
            Strokes.Draw(frame.Pixels(), frame.Size.Width, clip, [center with { X = center.X - half }, center with { X = center.X + half }], width * dpiScale, style.Width.Equals(width) ? palette.Accent : palette.Icon);
            return true;
        }

        // The last one shows a colour that is none of the others.
        var isCustom = command == ViewCommand.CustomColor && !ToolStyles.Colors.Contains(style.Color);
        if ((isCustom ? style.Color : ColorOf(command)) is not { } color)
        {
            return false;
        }

        if (color == style.Color)
        {
            Disc(Side + (2 * Ring), palette.Accent);
            Disc(Side + Ring, palette.Bar);
        }
        else
        {
            Disc(Side + 2, palette.Thumb); // yellow on a light bar and black on a dark one need an edge
        }

        Disc(Side, color);
        return true;

        void Disc(float side, uint fill) => Strokes.Draw(frame.Pixels(), frame.Size.Width, clip, [center, center], side * dpiScale, fill);
    }
}