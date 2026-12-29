using System.Drawing;
using Pagelet.App;
using Pagelet.Native;
using Pagelet.Settings;
using Windows.Win32.Graphics.Gdi;

namespace Pagelet.Viewer;

// Hangs below the options button. Every change applies at once, so there is nothing to confirm. Sizes are for 96 dpi.
internal static class OptionsPanel
{
    private const int Width = 380;
    private const int Padding = 16;
    private const int LabelWidth = 108;
    private const int RowHeight = 28;
    private const int RowGap = 10;
    private const int HintHeight = 22;
    private const int LinkWidth = 84;
    private const int Margin = 8;

    private static readonly (string Label, (ViewCommand Command, string Text)[] Choices)[] Rows =
    [
        ("Theme", [(ViewCommand.WindowsTheme, "Windows"), (ViewCommand.DarkTheme, "Dark"), (ViewCommand.LightTheme, "Light")]),
        ("Open PDFs at", [(ViewCommand.OpenAtFitPage, "Fit page"), (ViewCommand.OpenAtFitWidth, "Fit width"), (ViewCommand.OpenAtActualSize, "100%")]),
        ("Scrolling", [(ViewCommand.ScrollSmoothly, "Smooth"), (ViewCommand.ScrollAtOnce, "In steps")]),
        ("Keep changes", [(ViewCommand.KeepInPdf, "In the PDF"), (ViewCommand.KeepOutsidePdf, "Outside the PDF")]),
    ];

    private static readonly (ViewCommand Command, string Text)[] Links = [(ViewCommand.ShowLicence, "Licence"), (ViewCommand.ShowSource, "Source code")];

    public static bool Has(ViewCommand command) => Links.Any(l => l.Command == command) || Rows.Any(r => r.Choices.Any(c => c.Command == command));

    public static Rectangle Bounds(Rectangle bar, float dpiScale)
    {
        var height = (2 * Padding) + (Rows.Length * (RowHeight + RowGap)) + HintHeight + RowGap + RowHeight;
        return new Rectangle(Math.Max(0, bar.Right - (int)((Width + Margin) * dpiScale)), bar.Bottom, (int)(Width * dpiScale), (int)(height * dpiScale));
    }

    public static IReadOnlyList<BarItem> Items(Rectangle panel, float dpiScale)
    {
        var items = new List<BarItem>();
        for (var row = 0; row < Rows.Length; row++)
        {
            var choices = Rows[row].Choices;
            var width = (Width - (2f * Padding) - LabelWidth) / choices.Length;
            items.AddRange(choices.Select((c, i) => new BarItem(c.Command, Place(Padding + LabelWidth + (i * width), row, width), c.Text)));
        }

        items.AddRange(Links.Select((l, i) => new BarItem(l.Command, Place(Width - Padding - ((Links.Length - i) * LinkWidth), Rows.Length, LinkWidth, HintHeight + RowGap), l.Text)));
        return items;

        Rectangle Place(float x, int row, float width, int below = 0) => OptionsPanel.Place(panel, dpiScale, x, row, width, below);
    }

    public static void Draw(DibSurface frame, Rectangle panel, float dpiScale, Palette palette, AppSettings settings, ViewCommand? hovered, TextPainter text)
    {
        var client = new Rectangle(Point.Empty, frame.Size);
        frame.Fill(Rectangle.Intersect(panel, client), palette.Thumb);
        var inside = panel;
        inside.Inflate(-1, -1);
        frame.Fill(Rectangle.Intersect(inside, client), palette.Bar);

        for (var row = 0; row < Rows.Length; row++)
        {
            text.Draw(frame.Dc, Rows[row].Label, Place(panel, dpiScale, Padding, row, LabelWidth), palette.Icon, DRAW_TEXT_FORMAT.DT_LEFT);
        }

        var hint = settings.WriteIntoPdf ? "Annotations and bookmarks go into the file with Ctrl+S." : "Annotations and bookmarks stay on this computer.";
        var wide = Width - (2 * Padding);
        var line = Place(panel, dpiScale, Padding, Rows.Length, wide) with { Height = (int)(HintHeight * dpiScale) };
        line.Y -= (int)(RowGap / 2 * dpiScale);
        text.Draw(frame.Dc, hint, line, palette.Muted, DRAW_TEXT_FORMAT.DT_RIGHT);
        text.Draw(frame.Dc, $"Pagelet {AppInfo.Version}", Place(panel, dpiScale, Padding, Rows.Length, LabelWidth * 2, HintHeight + RowGap), palette.Muted, DRAW_TEXT_FORMAT.DT_LEFT);

        foreach (var (command, bounds, label) in Items(panel, dpiScale))
        {
            var isLink = Links.Any(l => l.Command == command);
            var isChosen = IsChosen(command, settings);
            if (!isLink || command == hovered)
            {
                frame.Fill(Rectangle.Intersect(bounds, client), command == hovered ? palette.Hover : palette.Field);
            }

            if (isChosen)
            {
                var mark = (int)(2 * dpiScale);
                frame.Fill(Rectangle.Intersect(new Rectangle(bounds.X, bounds.Bottom - mark, bounds.Width, mark), client), palette.Accent);
            }

            text.Draw(frame.Dc, label, bounds, isLink || isChosen ? palette.Accent : palette.Icon, DRAW_TEXT_FORMAT.DT_CENTER);
        }
    }

    private static bool IsChosen(ViewCommand command, AppSettings settings) => command switch
    {
        ViewCommand.WindowsTheme => settings.Theme == Theme.Windows,
        ViewCommand.DarkTheme => settings.Theme == Theme.Dark,
        ViewCommand.LightTheme => settings.Theme == Theme.Light,
        ViewCommand.OpenAtFitWidth => settings.DefaultZoom == DefaultZoom.FitWidth,
        ViewCommand.OpenAtFitPage => settings.DefaultZoom == DefaultZoom.FitPage,
        ViewCommand.OpenAtActualSize => settings.DefaultZoom == DefaultZoom.ActualSize,
        ViewCommand.ScrollSmoothly => settings.SmoothScrolling,
        ViewCommand.ScrollAtOnce => !settings.SmoothScrolling,
        ViewCommand.KeepInPdf => settings.WriteIntoPdf,
        ViewCommand.KeepOutsidePdf => !settings.WriteIntoPdf,
        _ => false,
    };

    private static Rectangle Place(Rectangle panel, float dpiScale, float x, int row, float width, int below = 0) => Rectangle.Round(new RectangleF(
        panel.X + (x * dpiScale), panel.Y + ((Padding + (row * (RowHeight + RowGap)) + below) * dpiScale), width * dpiScale, RowHeight * dpiScale));
}