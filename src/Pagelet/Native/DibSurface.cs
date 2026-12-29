using Pagelet.Viewer;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace Pagelet.Native;

// A 32bpp top-down DIB section selected into its own memory DC: GDI draws into it, code reads the pixels directly.
internal sealed unsafe class DibSurface : IDisposable
{
    private readonly HBITMAP _bitmap;
    private readonly HGDIOBJ _previous;
    private readonly void* _bits;
    private readonly int _pixelCount;
    private bool _disposed;

    public DibSurface(Size size)
    {
        Size = size;
        _pixelCount = size.Width * size.Height;
        var info = Describe(size);

        void* bits;
        _bitmap = PInvoke.CreateDIBSection(HDC.Null, &info, DIB_USAGE.DIB_RGB_COLORS, &bits, HANDLE.Null, 0);
        if (_bitmap.IsNull)
        {
            throw new InvalidOperationException($"CreateDIBSection failed for {size.Width}x{size.Height}.");
        }

        _bits = bits;
        Dc = PInvoke.CreateCompatibleDC(HDC.Null);
        _previous = PInvoke.SelectObject(Dc, new HGDIOBJ(_bitmap.Value));
    }

    public Size Size { get; }

    public HDC Dc { get; }

    // The span points into GDI memory the GC doesn't track: after Dispose it would be a use-after-free.
    public Span<uint> Pixels()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return new(_bits, _pixelCount);
    }

    public void Fill(Rectangle area, uint color)
    {
        var pixels = Pixels();
        var box = Rectangle.Intersect(area, new Rectangle(Point.Empty, Size));
        for (var y = box.Top; y < box.Bottom; y++)
        {
            pixels.Slice((y * Size.Width) + box.Left, box.Width).Fill(color);
        }
    }

    // Colours the paper and leaves the ink readable, as a marker pen would. Strength is 0 to 255.
    public void Tint(Rectangle area, uint color, int strength, bool darkPaper)
    {
        var pixels = Pixels();
        var box = Rectangle.Intersect(area, new Rectangle(Point.Empty, Size));
        var pen = Strokes.Mix(darkPaper ? 0 : 0xFFFFFFFF, color, strength);
        uint before = 0, after = Mark(0);
        for (var y = box.Top; y < box.Bottom; y++)
        {
            foreach (ref var pixel in pixels.Slice((y * Size.Width) + box.Left, box.Width))
            {
                if (pixel != before) // mostly runs of paper, so the last result usually fits
                {
                    (before, after) = (pixel, Mark(pixel));
                }

                pixel = after;
            }
        }

        // Multiplying darkens towards the pen; on dark paper the same is done to the inverse, which lightens.
        uint Mark(uint pixel) => darkPaper ? ~Multiply(~pixel, ~pen) | 0xFF000000 : Multiply(pixel, pen) | 0xFF000000;
    }

    private static uint Multiply(uint a, uint b)
    {
        return Channel(16) | Channel(8) | Channel(0);

        uint Channel(int shift) => (((a >> shift) & 0xFF) * ((b >> shift) & 0xFF) / 255) << shift;
    }

    // Stretches a whole image over the target, or copies it when the sizes match. Only pixels inside the clip change.
    public void DrawImage(ReadOnlySpan<uint> image, Size size, Rectangle target, Rectangle clip)
    {
        var visible = Rectangle.Intersect(Rectangle.Intersect(target, clip), new Rectangle(Point.Empty, Size));
        if (visible.IsEmpty)
        {
            return;
        }

        if (target.Size == size)
        {
            var pixels = Pixels();
            for (var y = visible.Top; y < visible.Bottom; y++)
            {
                image.Slice(((y - target.Top) * size.Width) + visible.Left - target.Left, visible.Width).CopyTo(pixels[((y * Size.Width) + visible.Left)..]);
            }

            return;
        }

        Stretch(image, size, target, visible);
    }

    // Nearest pixel, visible part only: several times faster than StretchDIBits, and the image is on screen for a few frames.
    private void Stretch(ReadOnlySpan<uint> image, Size size, Rectangle target, Rectangle visible)
    {
        var columns = new int[visible.Width];
        for (var x = 0; x < columns.Length; x++)
        {
            columns[x] = (int)((long)(visible.Left + x - target.Left) * size.Width / target.Width);
        }

        var pixels = Pixels();
        var drawnRow = -1;
        for (var y = visible.Top; y < visible.Bottom; y++)
        {
            var row = (int)((long)(y - target.Top) * size.Height / target.Height);
            var to = pixels.Slice((y * Size.Width) + visible.Left, columns.Length);
            if (row == drawnRow)
            {
                pixels.Slice(((y - 1) * Size.Width) + visible.Left, columns.Length).CopyTo(to);
                continue;
            }

            var from = image.Slice(row * size.Width, size.Width);
            for (var x = 0; x < to.Length; x++)
            {
                to[x] = from[columns[x]];
            }

            drawnRow = row;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _ = PInvoke.SelectObject(Dc, _previous);
        _ = PInvoke.DeleteDC(Dc);
        _ = PInvoke.DeleteObject(new HGDIOBJ(_bitmap.Value));
    }

    private static BITMAPINFO Describe(Size size) => new()
    {
        bmiHeader = new BITMAPINFOHEADER
        {
            biSize = (uint)sizeof(BITMAPINFOHEADER),
            biWidth = size.Width,
            biHeight = -size.Height, // negative = top-down rows, so pixel index = y * width + x
            biPlanes = 1,
            biBitCount = 32,
            biCompression = 0, // BI_RGB
        },
    };
}