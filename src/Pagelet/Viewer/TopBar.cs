using System.Drawing;
using Pagelet.Native;
using Windows.Win32.Graphics.Gdi;

namespace Pagelet.Viewer;

// Search is null while the search box is closed.
internal sealed record TopBarState(string Page, string Zoom, ZoomMode ZoomMode, bool DarkPages, bool Annotate, bool Sidebar, bool Options, SearchState? Search, ViewCommand? Hovered);

internal sealed record SearchState(string Summary, bool MatchCase);

internal readonly record struct BarItem(ViewCommand Command, Rectangle Bounds, string Tip);

// The strip above the pages. Sizes are for 96 dpi and scale with the window.
internal static class TopBar
{
    private const int Height96 = 40;
    private const int Button = 30;
    private const int Gap = 4;
    private const int Group = 14;
    private const int PageField = 120;
    private const int ZoomField = 56;
    private const int SearchField = 250;
    private const int MinSearchField = 150;
    private const int SummaryWidth = 84;
    private const int FieldPadding = 8;

    private static readonly (ViewCommand Command, int Width, int Before, string Tip)[] Left =
    [
        (ViewCommand.ToggleSidebar, Button, Gap, "Sidebar (F9)"),
        (ViewCommand.ZoomOut, Button, Group, "Zoom out (Ctrl+minus)"),
        (ViewCommand.EditZoom, ZoomField, Gap, "Zoom"),
        (ViewCommand.ZoomIn, Button, Gap, "Zoom in (Ctrl+plus)"),
        (ViewCommand.FitWidth, Button, Group, "Fit width (Ctrl+2)"),
        (ViewCommand.FitPage, Button, Gap, "Fit page (Ctrl+0)"),
        (ViewCommand.ViewMode, Button, Gap, "View mode"),
        (ViewCommand.RotateLeft, Button, Group, "Rotate left (Ctrl+Shift+minus)"),
        (ViewCommand.RotateRight, Button, Gap, "Rotate right (Ctrl+Shift+plus)"),
    ];

    private static readonly (ViewCommand Command, int Width, int Before, string Tip)[] Pages =
    [
        (ViewCommand.PreviousPage, Button, 0, "Previous page"),
        (ViewCommand.EditPage, PageField, Gap, "Go to page (Ctrl+G)"),
        (ViewCommand.NextPage, Button, Gap, "Next page"),
    ];

    private static readonly (ViewCommand Command, int Width, int Before, string Tip)[] Modes =
        [(ViewCommand.Annotate, Button, 0, "Annotate (F6)"), (ViewCommand.DarkPages, Button, Gap, "Dark mode (D)")];

    private static readonly (ViewCommand Command, int Width, int Before, string Tip)[] Search =
        [(ViewCommand.Find, Button, Group, "Search (Ctrl+F)"), (ViewCommand.Options, Button, Gap, "Options (Ctrl+comma)")];

    private static readonly (ViewCommand Command, int Width, int Before, string Tip)[] Searching =
    [
        (ViewCommand.Find, SearchField, Group, "Search (Ctrl+F)"),
        (ViewCommand.MatchCase, Button, Gap, "Match case"),
        (ViewCommand.FindPrevious, Button, Gap, "Previous match (Shift+F3)"),
        (ViewCommand.FindNext, Button, Gap, "Next match (F3)"),
        (ViewCommand.CloseFind, Button, Gap, "Close search (Esc)"),
        (ViewCommand.Options, Button, Gap, "Options (Ctrl+comma)"),
    ];

    public static int Height(float dpiScale) => (int)(Height96 * dpiScale);

    // From left to right, with the pages in the middle as long as both sides leave room for that.
    // In a narrow window the search box shrinks first; then the buttons it would cover go, from the middle outwards.
    public static IReadOnlyList<BarItem> Items(Rectangle bar, float dpiScale, bool searching)
    {
        float width = bar.Width / dpiScale, pagesWidth = Length(Pages) + Group;
        var right = searching ? Searching : Search;
        if (searching)
        {
            var free = width - Length(Left) - pagesWidth - Length(Modes) - (Length(Searching) - SearchField) - (2 * Group);
            var field = (int)Math.Clamp(free, MinSearchField, SearchField);
            right = [.. Searching.Select(i => i.Command == ViewCommand.Find ? i with { Width = field } : i)];
        }

        if (!searching || width - Group - Length(right) - Length(Modes) >= Length(Left) + pagesWidth + Group)
        {
            right = [.. Modes, .. right];
        }

        var end = Arrange(right, bar.Top, width - Group - Length(right), dpiScale);
        var middle = Math.Min(Math.Max((width - Length(Pages)) / 2, Length(Left) + Group), (end[0].Bounds.Left / dpiScale) - pagesWidth);
        var pages = Arrange(Pages, bar.Top, middle, dpiScale);
        return [.. Arrange(Left, bar.Top, 0, dpiScale).Where(i => i.Bounds.Right <= pages[0].Bounds.Left), .. pages.Where(_ => middle >= 0), .. end];
    }

    private static int Length((ViewCommand Command, int Width, int Before, string Tip)[] items) => items.Sum(i => i.Before + i.Width);

    // Where the typed text goes: the number of matches takes the end of the field.
    public static Rectangle SearchText(Rectangle bar, float dpiScale)
    {
        var field = Items(bar, dpiScale, searching: true).First(i => i.Command == ViewCommand.Find).Bounds;
        return Rectangle.FromLTRB(field.Left + (int)(FieldPadding * dpiScale), field.Top, field.Right - (int)(SummaryWidth * dpiScale), field.Bottom);
    }

    public static void Draw(DibSurface frame, Rectangle bar, float dpiScale, Palette palette, TopBarState state, TextPainter text)
    {
        frame.Fill(bar, palette.Bar);
        foreach (var (command, bounds, _) in Items(bar, dpiScale, state.Search != null))
        {
            var search = command == ViewCommand.Find ? state.Search : null;
            var field = command is ViewCommand.EditPage or ViewCommand.EditZoom || search != null;
            if (command == state.Hovered || field)
            {
                frame.Fill(Rectangle.Intersect(bounds, bar), command == state.Hovered && search == null ? palette.Hover : palette.Field);
            }

            if (search != null)
            {
                var summary = Rectangle.FromLTRB(SearchText(bar, dpiScale).Right, bounds.Top, bounds.Right - (int)(FieldPadding * dpiScale), bounds.Bottom);
                text.Draw(frame.Dc, search.Summary, summary, palette.Muted, DRAW_TEXT_FORMAT.DT_RIGHT);
            }
            else if (field)
            {
                text.Draw(frame.Dc, command == ViewCommand.EditPage ? state.Page : state.Zoom, bounds, palette.Icon, DRAW_TEXT_FORMAT.DT_CENTER);
            }
            else
            {
                Icons.Draw(command, frame.Pixels(), frame.Size.Width, bar, bounds, dpiScale, IsActive(command, state) ? palette.Accent : palette.Icon);
            }
        }
    }

    private static bool IsActive(ViewCommand command, TopBarState state) => command switch
    {
        ViewCommand.FitWidth => state.ZoomMode == ZoomMode.FitWidth,
        ViewCommand.FitPage => state.ZoomMode == ZoomMode.FitPage,
        ViewCommand.DarkPages => state.DarkPages,
        ViewCommand.Annotate => state.Annotate,
        ViewCommand.Options => state.Options,
        ViewCommand.ToggleSidebar => state.Sidebar,
        ViewCommand.MatchCase => state.Search is { MatchCase: true },
        _ => false,
    };

    private static List<BarItem> Arrange((ViewCommand Command, int Width, int Before, string Tip)[] items, int barTop, float x, float dpiScale)
    {
        var arranged = new List<BarItem>(items.Length);
        var top = (Height96 - Button) / 2f;
        foreach (var (command, width, before, tip) in items)
        {
            x += before;
            arranged.Add(new BarItem(command, Rectangle.Round(new RectangleF(x * dpiScale, barTop + (top * dpiScale), width * dpiScale, Button * dpiScale)), tip));
            x += width;
        }

        return arranged;
    }
}