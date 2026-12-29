using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Pagelet.Native;

// Text in the Windows interface font, unless told otherwise. The size is for a scale of 1.
internal sealed unsafe class TextPainter(float scale, float size = TextPainter.InterfaceSize, string face = "Segoe UI") : IDisposable
{
    private const float InterfaceSize = 12.5f;
    private const DRAW_TEXT_FORMAT Wrapped = DRAW_TEXT_FORMAT.DT_WORDBREAK | DRAW_TEXT_FORMAT.DT_NOPREFIX | DRAW_TEXT_FORMAT.DT_EDITCONTROL;
    private const int NormalWeight = 400;

    public HFONT Font { get; } = CreateFont(scale * size, face);

    public int LineHeight
    {
        get
        {
            var dc = PInvoke.CreateCompatibleDC(HDC.Null);
            var previous = PInvoke.SelectObject(dc, new HGDIOBJ(Font.Value));
            _ = PInvoke.GetTextMetrics(dc, out var metrics);
            _ = PInvoke.SelectObject(dc, previous);
            _ = PInvoke.DeleteDC(dc);
            return metrics.tmHeight;
        }
    }

    public void Draw(HDC dc, string text, Rectangle bounds, uint color, DRAW_TEXT_FORMAT align) =>
        Paint(dc, text, bounds, color, align | DRAW_TEXT_FORMAT.DT_SINGLELINE | DRAW_TEXT_FORMAT.DT_VCENTER | DRAW_TEXT_FORMAT.DT_NOPREFIX | DRAW_TEXT_FORMAT.DT_END_ELLIPSIS);

    // Wrapped to the width of the bounds.
    public void DrawLines(HDC dc, string text, Rectangle bounds, uint color) => Paint(dc, text, bounds, color, Wrapped);

    // The room DrawLines needs.
    public Size Measure(string text, int width)
    {
        var dc = PInvoke.CreateCompatibleDC(HDC.Null);
        var previous = PInvoke.SelectObject(dc, new HGDIOBJ(Font.Value));
        var box = new RECT(0, 0, width, 0);
        fixed (char* start = text)
        {
            _ = PInvoke.DrawText(dc, start, text.Length, &box, Wrapped | DRAW_TEXT_FORMAT.DT_CALCRECT);
        }

        _ = PInvoke.SelectObject(dc, previous);
        _ = PInvoke.DeleteDC(dc);
        return new Size(box.Width, box.Height);
    }

    private void Paint(HDC dc, string text, Rectangle bounds, uint color, DRAW_TEXT_FORMAT format)
    {
        var previous = PInvoke.SelectObject(dc, new HGDIOBJ(Font.Value));
        _ = PInvoke.SetBkMode(dc, BACKGROUND_MODE.TRANSPARENT);
        _ = PInvoke.SetTextColor(dc, ColorRef(color));
        var box = new RECT(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
        fixed (char* start = text)
        {
            _ = PInvoke.DrawText(dc, start, text.Length, &box, format);
        }

        _ = PInvoke.SelectObject(dc, previous);
    }

    public int Width(HDC dc, string text)
    {
        var previous = PInvoke.SelectObject(dc, new HGDIOBJ(Font.Value));
        SIZE extent;
        fixed (char* start = text)
        {
            _ = PInvoke.GetTextExtentPoint32W(dc, start, text.Length, &extent);
        }

        _ = PInvoke.SelectObject(dc, previous);
        return extent.cx;
    }

    public static COLORREF ColorRef(uint argb) => new(((argb & 0xFF) << 16) | (argb & 0xFF00) | ((argb >> 16) & 0xFF));

    public void Dispose() => PInvoke.DeleteObject(new HGDIOBJ(Font.Value));

    private static HFONT CreateFont(float height, string face)
    {
        fixed (char* name = face)
        {
            return PInvoke.CreateFont(-(int)MathF.Round(height), 0, 0, 0, NormalWeight, 0, 0, 0, FONT_CHARSET.DEFAULT_CHARSET,
                FONT_OUTPUT_PRECISION.OUT_DEFAULT_PRECIS, FONT_CLIP_PRECISION.CLIP_DEFAULT_PRECIS, FONT_QUALITY.CLEARTYPE_QUALITY, 0, name);
        }
    }
}