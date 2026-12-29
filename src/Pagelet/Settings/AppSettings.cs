using Pagelet.Annotations;

namespace Pagelet.Settings;

internal enum Theme
{
    Windows,
    Dark,
    Light,
}

internal enum DefaultZoom
{
    FitWidth,
    FitPage,
    ActualSize,
}

internal enum ViewMode
{
    SinglePage,
    FacingPages,
    FacingWithCover,
    Overview,
}

internal enum SidebarPanel
{
    Contents,
    Thumbnails,
    Bookmarks,
    Notes,
}

// In pixels, as Windows counts them for a window that is not maximized, also while it is.
internal sealed record WindowPlace(int X, int Y, int Width, int Height, bool IsMaximized);

internal sealed record AppSettings
{
    public Theme Theme { get; init; } = Theme.Windows;

    // For a PDF that was not open before.
    public DefaultZoom DefaultZoom { get; init; } = DefaultZoom.FitPage;

    public ViewMode ViewMode { get; init; } = ViewMode.SinglePage;

    // Otherwise one row of pages is shown at a time.
    public bool IsContinuous { get; init; } = true;

    public bool SmoothScrolling { get; init; } = true;

    public bool ShowScrollBars { get; init; } = true;

    // Without it the bar still comes while something in it is used.
    public bool ShowToolbar { get; init; } = true;

    // Opens the tabs again that were open when the window was closed.
    public bool RememberTabs { get; init; } = true;

    // Of new annotations; empty for the name of the Windows user.
    public string Author { get; init; } = string.Empty;

    public bool DarkPages { get; init; }

    // Comes back when dark mode is switched off.
    public Theme ThemeBefore { get; init; } = Theme.Windows;

    public bool ShowSidebar { get; init; }

    public SidebarPanel SidebarPanel { get; init; } = SidebarPanel.Contents;

    // At 96 dpi.
    public float SidebarWidth { get; init; } = 240;

    // Otherwise annotations and bookmarks are kept in app data and no PDF is ever written to.
    public bool WriteIntoPdf { get; init; } = true;

    public bool ShowAnnotateBar { get; init; }

    public ToolStyles Tools { get; init; } = ToolStyles.Default;

    // As it was when the window was last closed.
    public WindowPlace? Window { get; init; }
}