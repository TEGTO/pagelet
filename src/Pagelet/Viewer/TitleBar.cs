using System.Drawing;
using Pagelet.Native;
using Windows.Win32.Graphics.Gdi;

namespace Pagelet.Viewer;

// Hovered is what the mouse is over; a tab's close button also counts as its tab.
internal sealed record TitleBarState(IReadOnlyList<string> Tabs, int Active, bool IsMaximized, ViewCommand? Hovered, int? HoveredTab);

internal readonly record struct TabItem(Rectangle Bounds, Rectangle? Close);

// Tabs in place of the window's title. Sizes are for 96 dpi and scale with the window.
internal static class TitleBar
{
    private const int Height96 = 36;
    private const int CaptionButton = 46;
    private const int CaptionButtons = 3;
    private const int NewTab = 34;
    private const int MaxTab = 220;
    // Always left free, so the window can be moved with many tabs open.
    private const int Grip = 40;
    private const int CloseSide = 20;
    private const int Padding = 10;
    private const int MinTabWithClose = 64;

    public static int Height(float dpiScale) => (int)(Height96 * dpiScale);

    // Tabs get narrower instead of leaving the window.
    public static IReadOnlyList<TabItem> Tabs(int width, float dpiScale, int count, int active)
    {
        var free = width - ((NewTab + Grip + (CaptionButton * CaptionButtons)) * dpiScale);
        var tab = count == 0 ? 0 : (int)Math.Clamp(free / count, 1, MaxTab * dpiScale);
        int height = Height(dpiScale), side = (int)(CloseSide * dpiScale), inset = (height - side) / 2;
        return [.. Enumerable.Range(0, count).Select(i =>
        {
            var bounds = new Rectangle(i * tab, 0, tab, height);
            var hasClose = tab >= MinTabWithClose * dpiScale || (i == active && tab >= 2 * side);
            return new TabItem(bounds, hasClose ? new Rectangle(bounds.Right - inset - side, inset, side, side) : null);
        })];
    }

    public static IReadOnlyList<BarItem> Buttons(int width, float dpiScale, int count, bool isMaximized)
    {
        int height = Height(dpiScale), button = (int)(CaptionButton * dpiScale);
        var left = Tabs(width, dpiScale, count, 0) is [.., var last] ? last.Bounds.Right : 0;
        return
        [
            new(ViewCommand.Open, new Rectangle(left, 0, (int)(NewTab * dpiScale), height), "Open (Ctrl+O)"),
            new(ViewCommand.Minimize, new Rectangle(width - (3 * button), 0, button, height), "Minimize"),
            isMaximized
                ? new(ViewCommand.Restore, new Rectangle(width - (2 * button), 0, button, height), "Restore")
                : new(ViewCommand.Maximize, new Rectangle(width - (2 * button), 0, button, height), "Maximize"),
            new(ViewCommand.CloseWindow, new Rectangle(width - button, 0, button, height), "Close"),
        ];
    }

    public static void Draw(DibSurface frame, float dpiScale, Palette palette, TitleBarState state, TextPainter text)
    {
        var width = frame.Size.Width;
        var bar = new Rectangle(0, 0, width, Height(dpiScale));
        frame.Fill(bar, palette.Canvas);
        var tabs = Tabs(width, dpiScale, state.Tabs.Count, state.Active);
        for (var i = 0; i < tabs.Count; i++)
        {
            DrawTab(tabs[i], i);
        }

        foreach (var (command, bounds, _) in Buttons(width, dpiScale, state.Tabs.Count, state.IsMaximized))
        {
            var isHovered = command == state.Hovered;
            var isClose = command == ViewCommand.CloseWindow;
            if (isHovered)
            {
                frame.Fill(bounds, isClose ? Palette.CloseHover : palette.Hover);
            }

            Icons.Draw(command, frame.Pixels(), width, bar, bounds, dpiScale, isHovered && isClose ? Palette.LightPaper : palette.Icon);
        }

        void DrawTab(TabItem tab, int index)
        {
            var isActive = index == state.Active;
            var isHovered = index == state.HoveredTab;
            if (isActive || isHovered)
            {
                frame.Fill(tab.Bounds, isActive ? palette.Bar : palette.Hover);
            }

            var padding = Math.Min((int)(Padding * dpiScale), tab.Bounds.Width / 4);
            var title = Rectangle.FromLTRB(tab.Bounds.Left + padding, 0, tab.Close?.Left ?? tab.Bounds.Right, tab.Bounds.Bottom);
            text.Draw(frame.Dc, state.Tabs[index], title, isActive ? palette.Icon : palette.Muted, DRAW_TEXT_FORMAT.DT_LEFT);
            if (tab.Close is { } close && (isActive || isHovered))
            {
                if (isHovered && state.Hovered == ViewCommand.CloseTab)
                {
                    frame.Fill(close, isActive ? palette.Hover : palette.Bar);
                }

                Icons.Draw(ViewCommand.CloseTab, frame.Pixels(), width, bar, close, dpiScale * 0.8f, palette.Muted);
            }
        }
    }
}