using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Pagelet.Viewer;

// Windows has no hand for moving a page, only the pointing one for links, so both are drawn here.
internal sealed unsafe class Cursors(float dpiScale) : IDisposable
{
    private const int Side = 32;
    private const float Outline = 4.8f;
    private const float Skin = 2.8f;
    private const uint Black = 0xFF000000;
    private const uint White = 0xFFFFFFFF;

    // On a 32 x 32 grid: fingers from the little one to the thumb, then the palm.
    private static readonly PointF[][] Open =
    [
        [new(23.5f, 11), new(22, 19)], [new(20, 7.5f), new(19.5f, 17)], [new(16, 6), new(16, 17)], [new(12, 7.5f), new(13, 17)],
        [new(7.5f, 16), new(12.5f, 22)], .. Palm,
    ];

    private static readonly PointF[][] Closed =
    [
        [new(22.5f, 14.5f), new(22, 19)], [new(19.5f, 13), new(19.5f, 17)], [new(16, 12.5f), new(16, 17)], [new(12.5f, 13), new(13, 17)],
        [new(10, 18), new(12.5f, 22)], .. Palm,
    ];

    private HCURSOR _open;
    private HCURSOR _closed;

    private static PointF[][] Palm => [[new(13, 18), new(22, 18), new(21, 24.5f), new(14, 24.5f), new(13, 18), new(21, 22), new(14, 22)], [new(14, 20), new(21, 20)]];

    public HCURSOR Get(PointerShape shape)
    {
        if (shape == PointerShape.OpenHand && _open.IsNull)
        {
            _open = Draw(Open);
        }

        if (shape == PointerShape.ClosedHand && _closed.IsNull)
        {
            _closed = Draw(Closed);
        }

        return shape switch
        {
            PointerShape.OpenHand => _open,
            PointerShape.ClosedHand => _closed,
            PointerShape.Text => PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_IBEAM),
            PointerShape.Link => PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_HAND),
            PointerShape.Cross => PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_CROSS),
            PointerShape.Move => PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_SIZEALL),
            PointerShape.Resize => PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_SIZEWE),
            _ => PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_ARROW),
        };
    }

    public void Dispose()
    {
        PInvoke.DestroyCursor(_open);
        PInvoke.DestroyCursor(_closed);
    }

    private HCURSOR Draw(PointF[][] lines)
    {
        var side = (int)MathF.Round(Side * dpiScale);
        uint[] shape = new uint[side * side], colors = new uint[side * side];
        foreach (var line in lines)
        {
            Strokes.Draw(shape, side, new Rectangle(0, 0, side, side), Scaled(line), Outline * dpiScale, White);
        }

        foreach (var line in lines)
        {
            Strokes.Draw(colors, side, new Rectangle(0, 0, side, side), Scaled(line), Skin * dpiScale, White);
        }

        for (var i = 0; i < colors.Length; i++)
        {
            colors[i] = ((shape[i] & 0xFF) << 24) | (colors[i] & ~Black);
        }

        var mask = new byte[side * side / 8 * 2]; // ignored where the picture has transparency, but required
        fixed (uint* pixels = colors)
        fixed (byte* bits = mask)
        {
            var icon = new ICONINFO
            {
                fIcon = false,
                xHotspot = (uint)side / 2,
                yHotspot = (uint)side / 2,
                hbmColor = PInvoke.CreateBitmap(side, side, 1, 32, pixels),
                hbmMask = PInvoke.CreateBitmap(side, side, 1, 1, bits),
            };
            var cursor = PInvoke.CreateIconIndirect(&icon);
            PInvoke.DeleteObject(new HGDIOBJ(icon.hbmColor.Value));
            PInvoke.DeleteObject(new HGDIOBJ(icon.hbmMask.Value));
            return new HCURSOR(cursor.Value);
        }
    }

    private PointF[] Scaled(PointF[] line) => Array.ConvertAll(line, p => new PointF(p.X * dpiScale, p.Y * dpiScale));
}