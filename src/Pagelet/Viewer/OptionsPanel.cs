using Pagelet.App;
using Pagelet.Native;
using Pagelet.Settings;
using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Pagelet.Viewer;

// Hangs below the options button. Every change applies at once, so there is nothing to confirm. Sizes are for 96 dpi.
internal static class OptionsPanel
{
    private const int Width = 340;
    private const int Padding = 16;
    private const int LabelWidth = 104;
    private const int SeparatorHeight = 13;
    private const int SwitchHeight = 30;
    private const int ChoiceHeight = 36;
    private const int Field = 28;
    private const int LinkWidth = 84;
    private const int Margin = 8;
    private const int Inset = 8; // of a switch's row, so its highlight is wider than its text
    private const int Tick = 16;
    private const int TickGap = 10;

    private sealed record Row(string Label, int Height, (ViewCommand Command, string Text)[] Choices);

    private static readonly Row[] Rows =
    [
        new("Theme", ChoiceHeight, [(ViewCommand.WindowsTheme, "Windows"), (ViewCommand.DarkTheme, "Dark"), (ViewCommand.LightTheme, "Light")]),
        new("Open PDFs at", ChoiceHeight, [(ViewCommand.OpenAtFitPage, "Fit page"), (ViewCommand.OpenAtFitWidth, "Fit width"), (ViewCommand.OpenAtActualSize, "100%")]),
        new(string.Empty, SeparatorHeight, []),
        Switch("Show toolbar", ViewCommand.ToggleToolbar),
        Switch("Show sidebar", ViewCommand.ToggleSidebar),
        Switch("Show scroll bars", ViewCommand.ToggleScrollBars),
        Switch("Smooth scrolling", ViewCommand.ToggleSmoothScrolling),
        new(string.Empty, SeparatorHeight, []),
        Switch("Remember open tabs", ViewCommand.ToggleRememberTabs),
        Switch("Write changes into the PDF", ViewCommand.ToggleWriteIntoPdf),
        new("Author", ChoiceHeight, [(ViewCommand.EditAuthor, "Written into new annotations")]),
        new(string.Empty, SeparatorHeight, []),
        new(string.Empty, ChoiceHeight, []), // for the version and the links
    ];

    private static readonly (ViewCommand Command, string Text)[] Links = [(ViewCommand.ShowLicence, "Licence"), (ViewCommand.ShowSource, "Source code")];

    public static bool Has(ViewCommand command) => Links.Any(l => l.Command == command) || Rows.Any(r => r.Choices.Any(i => i.Command == command));

    public static Rectangle Bounds(Rectangle bar, float dpiScale)
    {
        var height = Padding + Rows.Sum(r => r.Height);
        return new Rectangle(Math.Max(0, bar.Right - (int)((Width + Margin) * dpiScale)), bar.Bottom, (int)(Width * dpiScale), (int)(height * dpiScale));
    }

    public static IReadOnlyList<BarItem> Items(Rectangle panel, float dpiScale)
    {
        var items = new List<BarItem>();
        float top = Padding / 2f;
        foreach (var row in Rows)
        {
            var width = row.Choices.Length == 0 ? 0 : (Width - (2f * Padding) - LabelWidth) / row.Choices.Length;
            items.AddRange(row.Height == SwitchHeight
                ? [new BarItem(row.Choices[0].Command, Place(panel, dpiScale, Padding - Inset, top, Width - (2 * (Padding - Inset)), SwitchHeight), row.Label)]
                : row.Choices.Select((c, i) => new BarItem(c.Command, Place(panel, dpiScale, Padding + LabelWidth + (i * width), Middle(row, top), width, Field), c.Text)));
            top += row.Height;
        }

        var last = Middle(Rows[^1], top - Rows[^1].Height);
        items.AddRange(Links.Select((l, i) => new BarItem(l.Command, Place(panel, dpiScale, Width - Padding - ((Links.Length - i) * LinkWidth), last, LinkWidth, Field), l.Text)));
        return items;
    }

    public static void Draw(DibSurface frame, Rectangle panel, float dpiScale, Palette palette, AppSettings settings, ViewCommand? hovered, TextPainter text)
    {
        var client = new Rectangle(Point.Empty, frame.Size);
        frame.Fill(Rectangle.Intersect(panel, client), palette.Thumb);
        var inside = panel;
        inside.Inflate(-1, -1);
        frame.Fill(Rectangle.Intersect(inside, client), palette.Bar);

        foreach (var (command, bounds, label) in Items(panel, dpiScale))
        {
            DrawItem(command, bounds, label);
        }

        float top = Padding / 2f;
        foreach (var row in Rows)
        {
            if (row.Height == SeparatorHeight)
            {
                frame.Fill(Rectangle.Intersect(Place(panel, dpiScale, Padding, top + (SeparatorHeight / 2), Width - (2 * Padding), 1), client), palette.Line);
            }

            var left = row.Height == SwitchHeight ? Padding + Tick + TickGap : Padding;
            text.Draw(frame.Dc, row == Rows[^1] ? $"Pagelet {AppInfo.Version}" : row.Label, Place(panel, dpiScale, left, top, Width - Padding - left, row.Height),
                row == Rows[^1] ? palette.Muted : palette.Icon, DRAW_TEXT_FORMAT.DT_LEFT);
            top += row.Height;
        }

        void DrawItem(ViewCommand command, Rectangle bounds, string label)
        {
            var isLink = Links.Any(l => l.Command == command);
            var isSwitch = Rows.Any(r => r.Height == SwitchHeight && r.Choices[0].Command == command);
            var isChosen = IsChosen(command, settings);
            if (command == hovered || (isChosen && !isSwitch) || command == ViewCommand.EditAuthor)
            {
                frame.Fill(Rectangle.Intersect(bounds, client), command == hovered ? palette.Hover : palette.Field);
            }

            if (isSwitch)
            {
                if (isChosen)
                {
                    DrawTick(frame, client, bounds, dpiScale, palette);
                }

                return;
            }

            text.Draw(frame.Dc, command == ViewCommand.EditAuthor ? AuthorOf(settings) : label, bounds, isLink || isChosen ? palette.Accent : palette.Icon, DRAW_TEXT_FORMAT.DT_CENTER);
        }
    }

    public static string AuthorOf(AppSettings settings) => settings.Author.Length > 0 ? settings.Author : Account.Name;

    private static Row Switch(string label, ViewCommand command) => new(label, SwitchHeight, [(command, label)]);

    // As in the menus: nothing where it is off.
    private static void DrawTick(DibSurface frame, Rectangle client, Rectangle row, float dpiScale, Palette palette)
    {
        PointF[] tick = [new(2.5f, 8.2f), new(6.2f, 11.9f), new(13.5f, 4.2f)];
        float left = row.X + (Inset * dpiScale), top = row.Y + ((row.Height - (Tick * dpiScale)) / 2);
        Strokes.Draw(frame.Pixels(), frame.Size.Width, client, Array.ConvertAll(tick, p => new PointF(left + (p.X * dpiScale), top + (p.Y * dpiScale))), 1.6f * dpiScale, palette.Accent);
    }

    private static bool IsChosen(ViewCommand command, AppSettings settings) => command switch
    {
        ViewCommand.WindowsTheme => settings.Theme == Theme.Windows,
        ViewCommand.DarkTheme => settings.Theme == Theme.Dark,
        ViewCommand.LightTheme => settings.Theme == Theme.Light,
        ViewCommand.OpenAtFitWidth => settings.DefaultZoom == DefaultZoom.FitWidth,
        ViewCommand.OpenAtFitPage => settings.DefaultZoom == DefaultZoom.FitPage,
        ViewCommand.OpenAtActualSize => settings.DefaultZoom == DefaultZoom.ActualSize,
        ViewCommand.ToggleToolbar => settings.ShowToolbar,
        ViewCommand.ToggleSidebar => settings.ShowSidebar,
        ViewCommand.ToggleScrollBars => settings.ShowScrollBars,
        ViewCommand.ToggleSmoothScrolling => settings.SmoothScrolling,
        ViewCommand.ToggleRememberTabs => settings.RememberTabs,
        ViewCommand.ToggleWriteIntoPdf => settings.WriteIntoPdf,
        _ => false,
    };

    private static float Middle(Row row, float top) => top + ((row.Height - Field) / 2f);

    private static Rectangle Place(Rectangle panel, float dpiScale, float x, float y, float width, float height) =>
        Rectangle.Round(new RectangleF(panel.X + (x * dpiScale), panel.Y + (y * dpiScale), width * dpiScale, height * dpiScale));
}