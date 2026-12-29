using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Pagelet.Viewer;

// Those Windows lacks: a hand for moving a page, only the pointing one for links, and a circle for drawing.
internal sealed unsafe class Cursors(float dpiScale) : IDisposable
{
    private const int Side = 32;
    private const float MinRing = 4; // or it would be hard to find
    private const int MaxRing = 512; // at a high zoom it would become a huge picture
    private const float Outline = 4.8f;
    private const float Skin = 2.8f;
    private const uint Black = 0xFF000000;
    private const uint White = 0xFFFFFFFF;

    // On a 32 x 32 grid: fingers from the little one to the thumb, then the palm.
    private static readonly PointF[][] Closed =
    [
        [new(22.5f, 14.5f), new(22, 19)], [new(19.5f, 13), new(19.5f, 17)], [new(16, 12.5f), new(16, 17)], [new(12.5f, 13), new(13, 17)],
        [new(10, 18), new(12.5f, 22)],
        [new(13, 18), new(22, 18), new(21, 24.5f), new(14, 24.5f), new(13, 18), new(21, 22), new(14, 22)], [new(14, 20), new(21, 20)],
    ];

    private readonly Dictionary<int, HCURSOR> _pens = []; // by the width of the line
    private HCURSOR _closed;

    public HCURSOR Get(PointerShape shape, int stroke = 0)
    {
        if (shape == PointerShape.ClosedHand && _closed.IsNull)
        {
            _closed = Draw(Closed);
        }

        return shape switch
        {
            PointerShape.ClosedHand => _closed,
            PointerShape.Text => PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_IBEAM),
            PointerShape.Link => PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_HAND),
            PointerShape.Draw when stroke > 0 => Pen(stroke),
            PointerShape.Move => PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_SIZEALL),
            PointerShape.Resize => PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_SIZEWE),
            PointerShape.ResizeHeight => PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_SIZENS),
            PointerShape.ResizeFalling => PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_SIZENWSE),
            PointerShape.ResizeRising => PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_SIZENESW),
            PointerShape.Arrow or _ => PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_ARROW),
        };
    }

    public void Dispose()
    {
        _ = PInvoke.DestroyCursor(_closed);
        foreach (var pen in _pens.Values)
        {
            _ = PInvoke.DestroyCursor(pen);
        }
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

        return Create(colors, side);
    }

    private HCURSOR Pen(int stroke)
    {
        stroke = Math.Min(stroke, MaxRing);
        if (!_pens.TryGetValue(stroke, out var pen))
        {
            var ring = Math.Max(stroke, MinRing * dpiScale);
            var side = (int)(ring + (4 * dpiScale)) | 1; // odd, so where it points is in the middle of a pixel
            _pens[stroke] = pen = Create(Ring(side, dpiScale, ring), side);
        }

        return pen;
    }

    // Dark with a light edge on both sides, to show on any page.
    internal static uint[] Ring(int side, float scale, float width)
    {
        var colors = new uint[side * side];
        for (var i = 0; i < colors.Length; i++)
        {
            float x = (i % side) + 0.5f - (side / 2f), y = (i / side) + 0.5f - (side / 2f);
            var distance = MathF.Abs(MathF.Sqrt((x * x) + (y * y)) - (width / 2));
            colors[i] = ((uint)Covered(3) << 24) | (Strokes.Mix(White, Black, Covered(1.2f)) & ~Black);

            int Covered(float line) => (int)(255 * Math.Clamp((line * scale / 2) + 0.5f - distance, 0, 1));
        }

        return colors;
    }

    private static HCURSOR Create(uint[] colors, int side)
    {
        var mask = new byte[(side + 15) / 16 * 2 * side]; // ignored where the picture has transparency, but required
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
            _ = PInvoke.DeleteObject(new HGDIOBJ(icon.hbmColor.Value));
            _ = PInvoke.DeleteObject(new HGDIOBJ(icon.hbmMask.Value));
            return new HCURSOR(cursor.Value);
        }
    }

    private PointF[] Scaled(PointF[] line) => Array.ConvertAll(line, p => new PointF(p.X * dpiScale, p.Y * dpiScale));
}