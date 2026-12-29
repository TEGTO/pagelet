using Pagelet.Annotations;
using Pagelet.Native;
using System.Drawing;

namespace Pagelet.Viewer;

// The buttons that choose a colour.
internal static class Swatches
{
    private const float Side = 14;
    private const float Ring = 4;

    public static IReadOnlyList<(ViewCommand Command, string Tip)> Commands { get; } =
    [
        (ViewCommand.Color1, "Yellow"), (ViewCommand.Color2, "Green"), (ViewCommand.Color3, "Blue"), (ViewCommand.Color4, "Orange"), (ViewCommand.Color5, "Red"), (ViewCommand.Color6, "Black"),
        (ViewCommand.CustomColor, "Another colour"),
    ];

    public static uint? ColorOf(ViewCommand command) => command is >= ViewCommand.Color1 and <= ViewCommand.Color6 ? ToolStyles.Colors[command - ViewCommand.Color1] : null;

    // False for any other button.
    public static bool Draw(DibSurface frame, Rectangle clip, ViewCommand command, Rectangle bounds, float dpiScale, Palette palette, uint chosen)
    {
        var center = new PointF(bounds.X + (bounds.Width / 2f), bounds.Y + (bounds.Height / 2f));
        // The last one shows a colour that is none of the others.
        var isCustom = command == ViewCommand.CustomColor && !ToolStyles.Colors.Contains(chosen);
        if ((isCustom ? chosen : ColorOf(command)) is not { } color)
        {
            return false;
        }

        if (color == chosen)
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