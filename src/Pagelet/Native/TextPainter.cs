using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Pagelet.Native;

// One line of interface text at a time, in the Windows interface font.
internal sealed unsafe class TextPainter(float dpiScale) : IDisposable
{
    private const float Size96 = 12.5f;
    private const int NormalWeight = 400;

    public HFONT Font { get; } = CreateFont(dpiScale);

    public int LineHeight
    {
        get
        {
            var dc = PInvoke.CreateCompatibleDC(HDC.Null);
            var previous = PInvoke.SelectObject(dc, new HGDIOBJ(Font.Value));
            PInvoke.GetTextMetrics(dc, out var metrics);
            PInvoke.SelectObject(dc, previous);
            PInvoke.DeleteDC(dc);
            return metrics.tmHeight;
        }
    }

    public void Draw(HDC dc, string text, Rectangle bounds, uint color, DRAW_TEXT_FORMAT align)
    {
        var previous = PInvoke.SelectObject(dc, new HGDIOBJ(Font.Value));
        PInvoke.SetBkMode(dc, BACKGROUND_MODE.TRANSPARENT);
        PInvoke.SetTextColor(dc, ColorRef(color));
        var box = new RECT(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
        fixed (char* start = text)
        {
            _ = PInvoke.DrawText(dc, start, text.Length, &box,
                align | DRAW_TEXT_FORMAT.DT_SINGLELINE | DRAW_TEXT_FORMAT.DT_VCENTER | DRAW_TEXT_FORMAT.DT_NOPREFIX | DRAW_TEXT_FORMAT.DT_END_ELLIPSIS);
        }

        PInvoke.SelectObject(dc, previous);
    }

    public int Width(HDC dc, string text)
    {
        var previous = PInvoke.SelectObject(dc, new HGDIOBJ(Font.Value));
        SIZE size;
        fixed (char* start = text)
        {
            PInvoke.GetTextExtentPoint32W(dc, start, text.Length, &size);
        }

        PInvoke.SelectObject(dc, previous);
        return size.cx;
    }

    public static COLORREF ColorRef(uint argb) => new(((argb & 0xFF) << 16) | (argb & 0xFF00) | ((argb >> 16) & 0xFF));

    public void Dispose() => PInvoke.DeleteObject(new HGDIOBJ(Font.Value));

    private static HFONT CreateFont(float dpiScale)
    {
        fixed (char* name = "Segoe UI")
        {
            return PInvoke.CreateFont(-(int)MathF.Round(Size96 * dpiScale), 0, 0, 0, NormalWeight, 0, 0, 0, FONT_CHARSET.DEFAULT_CHARSET,
                FONT_OUTPUT_PRECISION.OUT_DEFAULT_PRECIS, FONT_CLIP_PRECISION.CLIP_DEFAULT_PRECIS, FONT_QUALITY.CLEARTYPE_QUALITY, 0, name);
        }
    }
}