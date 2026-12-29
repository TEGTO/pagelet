namespace Pagelet.Settings;

internal enum Theme
{
    Windows,
    Dark,
    Light,
}

internal enum SidebarPanel
{
    Contents,
    Thumbnails,
}

internal sealed record AppSettings
{
    public Theme Theme { get; init; } = Theme.Windows;

    public bool DarkPages { get; init; }

    public bool ShowSidebar { get; init; }

    public SidebarPanel SidebarPanel { get; init; } = SidebarPanel.Contents;

    // At 96 dpi.
    public float SidebarWidth { get; init; } = 240;
}