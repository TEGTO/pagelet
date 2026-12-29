using Microsoft.Win32;
using Pagelet.Settings;

namespace Pagelet.Viewer;

// Colours are 0xAARRGGBB, as in the frame's pixels.
internal sealed record Palette(bool IsDark, uint Canvas, uint Bar, uint Hover, uint Field, uint Icon, uint Muted, uint Thumb)
{
    public const uint Accent = 0xFF8B5CF6;
    public const uint LightPaper = 0xFFFFFFFF;
    public const uint DarkPaper = 0xFF1E1E24; // same as dark_paper in native/page_render.c

    // The canvas is darker than the bar, or dark pages would have no visible edge.
    public static Palette Dark { get; } = new(true, 0xFF121216, 0xFF1E1E24, 0xFF33333D, 0xFF2A2A32, 0xFFE6E6EB, 0xFF9A9AA6, 0xFF6A6A78);

    public static Palette Light { get; } = new(false, 0xFFE3E3E9, 0xFFFAFAFC, 0xFFE6E6EE, 0xFFEFEFF4, 0xFF34343C, 0xFF6C6C78, 0xFF9C9CAA);

    public static Palette For(Theme theme) => theme switch
    {
        Theme.Dark => Dark,
        Theme.Light => Light,
        _ => WindowsUsesDarkApps() ? Dark : Light,
    };

    private static bool WindowsUsesDarkApps()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is 0;
    }
}