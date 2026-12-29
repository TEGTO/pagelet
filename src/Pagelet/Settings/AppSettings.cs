namespace Pagelet.Settings;

internal enum Theme
{
    Windows,
    Dark,
    Light,
}

internal sealed record AppSettings
{
    public Theme Theme { get; init; } = Theme.Windows;

    public bool DarkPages { get; init; }
}