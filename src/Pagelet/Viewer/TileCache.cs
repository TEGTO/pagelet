using System.Drawing;

namespace Pagelet.Viewer;

// Rendered tiles up to a size limit, least recently shown dropped first. What the current frame shows always stays.
internal sealed class TileCache(long limit) : IDisposable
{
    private readonly Dictionary<TileKey, Entry> _tiles = [];
    private long _frame;

    public long Limit { get; } = limit;

    public long Bytes { get; private set; }

    // Found or added since BeginFrame, so safe from Trim.
    public long BytesInUse => _tiles.Values.Where(e => e.LastFrame == _frame).Sum(e => e.Image.Bytes);

    public int Count => _tiles.Count;

    public void BeginFrame() => _frame++;

    public void Add(TileImage image)
    {
        Remove(image.Key);
        _tiles[image.Key] = new Entry(image) { LastFrame = _frame };
        Bytes += image.Bytes;
    }

    public TileImage? Find(TileKey key)
    {
        if (!_tiles.TryGetValue(key, out var entry))
        {
            return null;
        }

        entry.LastFrame = _frame;
        return entry.Image;
    }

    // The same page at the other zoom that shows most of the area, given in points: stretched, it stands in until the
    // sharp tiles arrive.
    public IReadOnlyList<TileImage> StandIns(TileKey page, RectangleF points)
    {
        var best = _tiles.Values
            .Where(e => e.Image.Key.SameLook(page) && !e.Image.Key.Scale.Equals(page.Scale))
            .GroupBy(e => e.Image.Key.Scale)
            .OrderByDescending(g => g.Sum(e => Covered(e.Image, points)))
            .ThenByDescending(g => g.Max(e => e.LastFrame))
            .FirstOrDefault();
        return best?.Select(e => Find(e.Image.Key)!).ToList() ?? [];
    }

    public void DropStandIns(TileKey page)
    {
        foreach (var key in _tiles.Keys.Where(k => k.Page == page.Page && !(k.SameLook(page) && k.Scale.Equals(page.Scale))).ToList())
        {
            Remove(key);
        }
    }

    public void Trim()
    {
        if (Bytes <= Limit)
        {
            return;
        }

        foreach (var entry in _tiles.Values.Where(e => e.LastFrame < _frame).OrderBy(e => e.LastFrame).ToList())
        {
            if (Bytes <= Limit)
            {
                return;
            }

            Remove(entry.Image.Key);
        }
    }

    public void Clear()
    {
        foreach (var key in _tiles.Keys.ToList())
        {
            Remove(key);
        }
    }

    public void Dispose() => Clear();

    private static float Covered(TileImage image, RectangleF points)
    {
        var scale = image.Key.Scale;
        var part = RectangleF.Intersect(points, new RectangleF(image.Bounds.X / scale, image.Bounds.Y / scale, image.Bounds.Width / scale, image.Bounds.Height / scale));
        return part.Width * part.Height;
    }

    private void Remove(TileKey key)
    {
        if (_tiles.Remove(key, out var entry))
        {
            Bytes -= entry.Image.Bytes;
            entry.Image.Dispose();
        }
    }

    private sealed class Entry(TileImage image)
    {
        public TileImage Image { get; } = image;

        public long LastFrame { get; set; }
    }
}