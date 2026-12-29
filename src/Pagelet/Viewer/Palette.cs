using Microsoft.Win32;
using Pagelet.Settings;

namespace Pagelet.Viewer;

// Colours are 0xAARRGGBB, as in the frame's pixels.
internal sealed record Palette(bool IsDark, uint Canvas, uint Bar, uint Hover, uint Field, uint Icon, uint Muted, uint Thumb, uint Accent)
{
    public const uint Selection = 0xFF3399FF;
    public const uint CloseHover = 0xFFC42B1C; // as in other Windows title bars
    public const uint LightPaper = 0xFFFFFFFF;
    public const uint DarkPaper = 0xFF1E1E1E; // same as dark_paper in native/page_render.c

    // Parts the bars and the sidebar from each other and from the pages, so it must show on the canvas too.
    public uint Line => Strokes.Mix(Bar, Thumb, 170);

    // On the tab row, which has the colour of the canvas: Hover is made for the bar and would hardly show there.
    public uint CanvasHover => Strokes.Mix(Canvas, Icon, 36);

    // The canvas is darker than the bar, or dark pages would have no visible edge.
    public static Palette Dark { get; } = new(true, 0xFF141414, 0xFF2B2B2B, 0xFF3D3D3D, 0xFF363636, 0xFFE4E4E4, 0xFFA0A0A0, 0xFF6E6E6E, 0xFF6CB2F0);

    public static Palette Light { get; } = new(false, 0xFFE2E2E2, 0xFFF9F9F9, 0xFFE6E6E6, 0xFFEEEEEE, 0xFF333333, 0xFF6B6B6B, 0xFF9E9E9E, 0xFF0F6CBD);

    public static Palette For(Theme theme) => theme switch
    {
        Theme.Dark => Dark,
        Theme.Light => Light,
        Theme.Windows or _ => WindowsUsesDarkApps() ? Dark : Light,
    };

    private static bool WindowsUsesDarkApps()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is 0;
    }
}