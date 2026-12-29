using System.Drawing;
using System.Runtime.InteropServices;

namespace Pagelet.Viewer;

// Pixels live outside the managed heap: megabyte arrays would sit in the large object heap until a full collection.
internal sealed unsafe class TileImage : IDisposable
{
    private uint* _pixels;

    public TileImage(TileRequest request)
    {
        Key = request.Key;
        Bounds = request.Bounds;
        Bytes = request.Bytes;
        _pixels = (uint*)NativeMemory.Alloc((nuint)Bytes);
    }

    public TileKey Key { get; }

    // Within the page at this tile's scale.
    public Rectangle Bounds { get; }

    public long Bytes { get; }

    public Span<uint> Pixels()
    {
        ObjectDisposedException.ThrowIf(_pixels == null, this);
        return new(_pixels, (int)(Bytes / sizeof(uint)));
    }

    public void Dispose()
    {
        NativeMemory.Free(_pixels);
        _pixels = null;
    }
}