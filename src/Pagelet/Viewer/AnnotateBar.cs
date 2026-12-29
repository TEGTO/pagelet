using Pagelet.Annotations;
using Pagelet.Native;
using System.Drawing;
using System.Globalization;
using Windows.Win32.Graphics.Gdi;

namespace Pagelet.Viewer;

// Color and Width are those of the selected annotation or else of the tool, if there is either. Not every kind has a width.
internal sealed record AnnotateBarState(AnnotationKind? Tool, bool HasColors, uint Color, StyledWidth? Width, bool CanUndo, bool CanRedo, bool CanDiscard, bool CanSave, ViewCommand? Hovered);

internal readonly record struct StyledWidth(AnnotationKind Kind, float Points);

// The second strip above the pages: tools, then how the chosen one draws. Sizes are for 96 dpi and scale with the window.
internal static class AnnotateBar
{
    private const int Height96 = 38;
    private const int Button = 30;
    private const int Swatch = 24;
    private const int WidthField = 48;
    private const int StepButton = 24;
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
        (ViewCommand.FilledRectangle, AnnotationKind.FilledRectangle, "Filled rectangle (F)"),
        (ViewCommand.Arrow, AnnotationKind.Arrow, "Arrow (A)"),
    ];

    private static readonly (ViewCommand Command, string Tip)[] Right = [(ViewCommand.Undo, "Undo (Ctrl+Z)"), (ViewCommand.Redo, "Redo (Ctrl+Y)"), (ViewCommand.DiscardChanges, "Discard all unsaved changes"), (ViewCommand.Save, "Save (Ctrl+S)")];

    public static int Height(float dpiScale) => (int)(Height96 * dpiScale);

    public static AnnotationKind? KindOf(ViewCommand command) => Tools.Where(t => t.Command == command).Select(t => (AnnotationKind?)t.Kind).FirstOrDefault();

    public static IReadOnlyList<(ViewCommand Command, string Tip, int Width)> WidthItems(AnnotationKind kind) => kind == AnnotationKind.TextBox
        ? [(ViewCommand.Thinner, "Smaller text", StepButton), (ViewCommand.EditWidth, "Text size in points", WidthField), (ViewCommand.Thicker, "Larger text", StepButton)]
        : [(ViewCommand.Thinner, "Thinner line", StepButton), (ViewCommand.EditWidth, "Line width in points", WidthField), (ViewCommand.Thicker, "Thicker line", StepButton)];

    // In a narrow window whatever reaches into the buttons at the right is left out.
    public static IReadOnlyList<BarItem> Items(Rectangle bar, float dpiScale, bool hasColors, AnnotationKind? widthOf)
    {
        var items = new List<BarItem>();
        var end = (bar.Width / dpiScale) - Gap - (Right.Length * (Button + Gap));
        float x = Gap;
        foreach (var (command, _, tip) in Tools)
        {
            Add(command, tip, Button);
            x += Gap;
        }

        if (hasColors)
        {
            x += Group - Gap;
            // Before the colours, which a selected annotation also has beside it: a narrow window cuts off the end.
            if (widthOf != null)
            {
                // The colours need the room more than the buttons beside the field.
                var hasSteps = x + (2 * StepButton) + WidthField + Group + (Swatches.Commands.Count * Swatch) <= end;
                foreach (var (command, tip, width) in WidthItems(widthOf.Value).Where(i => hasSteps || i.Command == ViewCommand.EditWidth))
                {
                    Add(command, tip, width);
                }

                x += Group;
            }

            foreach (var (command, tip) in Swatches.Commands)
            {
                Add(command, tip, Swatch);
            }
        }

        _ = items.RemoveAll(i => i.Bounds.Right > end * dpiScale);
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

    public static void DrawWidth(DibSurface frame, Rectangle clip, Rectangle bounds, Palette palette, StyledWidth? width, bool isHovered, TextPainter text)
    {
        frame.Fill(Rectangle.Intersect(bounds, clip), isHovered ? palette.Hover : palette.Field);
        text.Draw(frame.Dc, string.Create(CultureInfo.InvariantCulture, $"{width?.Points:0.##} pt"), bounds, palette.Icon, DRAW_TEXT_FORMAT.DT_CENTER);
    }

    public static void Draw(DibSurface frame, Rectangle bar, float dpiScale, Palette palette, AnnotateBarState state, TextPainter text)
    {
        frame.Fill(bar, palette.Bar);
        foreach (var (command, bounds, _) in Items(bar, dpiScale, state.HasColors, state.Width?.Kind))
        {
            var isEnabled = command switch
            {
                ViewCommand.Undo => state.CanUndo,
                ViewCommand.Save => state.CanSave,
                ViewCommand.DiscardChanges => state.CanDiscard,
                ViewCommand.Redo => state.CanRedo,
                _ => true,
            };
            if (command == state.Hovered && isEnabled)
            {
                frame.Fill(Rectangle.Intersect(bounds, bar), palette.Hover);
            }

            if (command == ViewCommand.EditWidth)
            {
                DrawWidth(frame, bar, bounds, palette, state.Width, command == state.Hovered, text);
                continue;
            }

            if (Swatches.Draw(frame, bar, command, bounds, dpiScale, palette, state.Color))
            {
                continue;
            }

            var color = isEnabled ? palette.Icon : palette.Thumb;
            Icons.Draw(command, frame.Pixels(), frame.Size.Width, bar, bounds, dpiScale, state.Tool != null && KindOf(command) == state.Tool ? palette.Accent : color);
        }
    }
}