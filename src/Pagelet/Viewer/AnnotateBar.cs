using System.Drawing;
using Pagelet.Annotations;
using Pagelet.Native;

namespace Pagelet.Viewer;

// Style is that of the tool or of the selected annotation, if there is either.
internal sealed record AnnotateBarState(AnnotationKind? Tool, bool HasColors, ToolStyle Style, bool CanUndo, bool CanRedo, bool CanSave, ViewCommand? Hovered);

// The second strip above the pages: tools, then how the chosen one draws. Sizes are for 96 dpi and scale with the window.
internal static class AnnotateBar
{
    private const int Height96 = 38;
    private const int Button = 30;
    private const int Swatch = 24;
    private const int Gap = 4;
    private const int Group = 14;

    public static IReadOnlyList<(ViewCommand Command, AnnotationKind Kind, string Tip)> Tools { get; } =
    [
        (ViewCommand.Highlight, AnnotationKind.Highlight, "Highlight (H)"),
        (ViewCommand.Underline, AnnotationKind.Underline, "Underline (U)"),
        (ViewCommand.StrikeOut, AnnotationKind.StrikeOut, "Strikeout (S)"),
        (ViewCommand.Squiggly, AnnotationKind.Squiggly, "Squiggly (G)"),
        (ViewCommand.Note, AnnotationKind.Note, "Note (N)"),
        (ViewCommand.Pen, AnnotationKind.Pen, "Pen (P)"),
        (ViewCommand.TextBox, AnnotationKind.TextBox, "Text box (T)"),
        (ViewCommand.Rectangle, AnnotationKind.Rectangle, "Rectangle (R)"),
        (ViewCommand.Arrow, AnnotationKind.Arrow, "Arrow (A)"),
    ];

    private static readonly (ViewCommand Command, string Tip)[] Right = [(ViewCommand.Undo, "Undo (Ctrl+Z)"), (ViewCommand.Redo, "Redo (Ctrl+Y)"), (ViewCommand.Save, "Save (Ctrl+S)")];

    public static int Height(float dpiScale) => (int)(Height96 * dpiScale);

    public static AnnotationKind? KindOf(ViewCommand command) => Tools.Where(t => t.Command == command).Select(t => (AnnotationKind?)t.Kind).FirstOrDefault();

    // In a narrow window whatever reaches into the buttons at the right is left out.
    public static IReadOnlyList<BarItem> Items(Rectangle bar, float dpiScale, bool hasColors, bool hasWidths)
    {
        var items = new List<BarItem>();
        float x = Gap;
        foreach (var (command, _, tip) in Tools)
        {
            Add(command, tip, Button);
            x += Gap;
        }

        if (hasColors)
        {
            x += Group - Gap;
            foreach (var (command, tip) in Swatches.Commands)
            {
                Add(command, tip, Swatch);
            }

            if (hasWidths)
            {
                x += Group;
                foreach (var (command, tip) in Swatches.Widths)
                {
                    Add(command, tip, Button);
                }
            }
        }

        var end = (bar.Width / dpiScale) - Gap - (Right.Length * (Button + Gap));
        items.RemoveAll(i => i.Bounds.Right > end * dpiScale);
        x = end;
        foreach (var (command, tip) in Right)
        {
            Add(command, tip, Button);
            x += Gap;
        }

        return items;

        void Add(ViewCommand command, string tip, int width)
        {
            items.Add(new BarItem(command, Rectangle.Round(new RectangleF(x * dpiScale, bar.Top + ((Height96 - Button) / 2f * dpiScale), width * dpiScale, Button * dpiScale)), tip));
            x += width;
        }
    }

    public static void Draw(DibSurface frame, Rectangle bar, float dpiScale, Palette palette, AnnotateBarState state)
    {
        frame.Fill(bar, palette.Bar);
        foreach (var (command, bounds, _) in Items(bar, dpiScale, state.HasColors, state.Tool?.HasWidth() == true))
        {
            var isEnabled = command switch
            {
                ViewCommand.Undo => state.CanUndo,
                ViewCommand.Save => state.CanSave,
                ViewCommand.Redo => state.CanRedo,
                _ => true,
            };
            if (command == state.Hovered && isEnabled)
            {
                frame.Fill(Rectangle.Intersect(bounds, bar), palette.Hover);
            }

            if (Swatches.Draw(frame, bar, command, bounds, dpiScale, palette, state.Style))
            {
                continue;
            }

            var color = isEnabled ? palette.Icon : palette.Thumb;
            Icons.Draw(command, frame.Pixels(), frame.Size.Width, bar, bounds, dpiScale, state.Tool != null && KindOf(command) == state.Tool ? palette.Accent : color);
        }
    }
}