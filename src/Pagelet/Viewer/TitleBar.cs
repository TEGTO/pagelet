using System.Drawing;
using Pagelet.Native;
using Windows.Win32.Graphics.Gdi;

namespace Pagelet.Viewer;

// HasBarBelow is whether the active tab goes over into a bar of its colour. Hovered is what the mouse is over; a tab's close button also counts as its tab.
internal sealed record TitleBarState(IReadOnlyList<string> Tabs, int Active, bool IsMaximized, bool IsMinimal, bool HasBarBelow, ViewCommand? Hovered, int? HoveredTab);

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
    public static IReadOnlyList<TabItem> Tabs(int width, float dpiScale, int count, int active, bool isMinimal = false)
    {
        var free = width - ((NewTab + Grip + (isMinimal ? NewTab : 0) + (CaptionButton * CaptionButtons)) * dpiScale);
        var tab = count == 0 ? 0 : (int)Math.Clamp(free / count, 1, MaxTab * dpiScale);
        int height = Height(dpiScale), side = (int)(CloseSide * dpiScale), inset = (height - side) / 2;
        return [.. Enumerable.Range(0, count).Select(i =>
        {
            var bounds = new Rectangle(i * tab, 0, tab, height);
            var hasClose = tab >= MinTabWithClose * dpiScale || (i == active && tab >= 2 * side);
            return new TabItem(bounds, hasClose ? new Rectangle(bounds.Right - inset - side, inset, side, side) : null);
        })];
    }

    public static IReadOnlyList<BarItem> Buttons(int width, float dpiScale, int count, bool isMaximized, bool isMinimal = false)
    {
        int height = Height(dpiScale), button = (int)(CaptionButton * dpiScale);
        var left = Tabs(width, dpiScale, count, 0, isMinimal) is [.., var last] ? last.Bounds.Right : 0;
        return
        [
            new(ViewCommand.Open, new Rectangle(left, 0, (int)(NewTab * dpiScale), height), "Open (Ctrl+O)"),
            // The only button for everything else while the bar is hidden: the options bring it back.
            .. isMinimal ? [new BarItem(ViewCommand.Options, new Rectangle(width - (3 * button) - (int)(NewTab * dpiScale), 0, (int)(NewTab * dpiScale), height), "Options (Ctrl+comma)")] : Array.Empty<BarItem>(),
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
        var line = Math.Max(1, (int)dpiScale);
        frame.Fill(bar with { Y = bar.Bottom - line, Height = line }, palette.Line);

        var tabs = Tabs(width, dpiScale, state.Tabs.Count, state.Active, state.IsMinimal);
        for (var i = 0; i < tabs.Count; i++)
        {
            DrawTab(tabs[i], i);
        }

        foreach (var (command, bounds, _) in Buttons(width, dpiScale, state.Tabs.Count, state.IsMaximized, state.IsMinimal))
        {
            var isHovered = command == state.Hovered;
            var isClose = command == ViewCommand.CloseWindow;
            if (isHovered)
            {
                frame.Fill(bounds, isClose ? Palette.CloseHover : palette.CanvasHover);
            }

            Icons.Draw(command, frame.Pixels(), width, bar, bounds, dpiScale, isHovered && isClose ? Palette.LightPaper : palette.Icon);
        }

        void DrawTab(TabItem tab, int index)
        {
            var isActive = index == state.Active;
            var isHovered = index == state.HoveredTab;
            if (isActive || isHovered)
            {
                frame.Fill(tab.Bounds with { Height = tab.Bounds.Height - (isActive && state.HasBarBelow ? 0 : line) }, isActive ? palette.Bar : palette.CanvasHover);
            }

            frame.Fill(tab.Bounds with { X = tab.Bounds.Right - line, Width = line }, palette.Line);

            var padding = Math.Min((int)(Padding * dpiScale), tab.Bounds.Width / 4);
            var title = Rectangle.FromLTRB(tab.Bounds.Left + padding, 0, tab.Close?.Left ?? tab.Bounds.Right, tab.Bounds.Bottom);
            text.Draw(frame.Dc, state.Tabs[index], title, isActive ? palette.Icon : palette.Muted, DRAW_TEXT_FORMAT.DT_LEFT);
            if (tab.Close is { } close && (isActive || isHovered))
            {
                Icons.Draw(ViewCommand.CloseTab, frame.Pixels(), width, bar, close, dpiScale * 0.8f, isHovered && state.Hovered == ViewCommand.CloseTab ? palette.Accent : palette.Muted);
            }
        }
    }
}