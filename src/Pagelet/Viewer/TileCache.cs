using System.Drawing;

namespace Pagelet.Viewer;

// Rendered tiles of all tabs up to a size limit, least recently shown dropped first. What the current frame shows always stays.
internal sealed class TileCache(long limit) : IDisposable
{
    private readonly Dictionary<TileKey, Entry> _tiles = [];
    private long _frame;

    public long Limit { get; set; } = limit;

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

    // The same page as it was before its last change or at another zoom, whichever shows most of the area, given in points:
    // stretched if need be, it stands in until the wanted tiles arrive.
    public IReadOnlyList<TileImage> StandIns(TileKey page, RectangleF points)
    {
        var best = _tiles.Values
            .Where(e => e.Image.Key.SameLook(page) && !e.Image.Key.IsUpToDate(page))
            .GroupBy(e => (e.Image.Key.Scale, e.Image.Key.Edition))
            .OrderByDescending(g => g.Sum(e => Covered(e.Image, points)))
            .ThenByDescending(g => g.Max(e => e.LastFrame))
            .FirstOrDefault();
        return best?.Select(e => Find(e.Image.Key)!).ToList() ?? [];
    }

    public void DropStandIns(TileKey page) => RemoveWhere(k => k.SamePage(page) && !k.IsUpToDate(page));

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

    // Those the last frame had no use for.
    public void DropUnused(Func<TileKey, bool> among) => RemoveWhere(k => _tiles[k].LastFrame < _frame && among(k));

    public void Forget(int document) => RemoveWhere(k => k.Document == document);

    public void Dispose() => RemoveWhere(_ => true);

    private static float Covered(TileImage image, RectangleF points)
    {
        var scale = image.Key.Scale;
        var part = RectangleF.Intersect(points, new RectangleF(image.Bounds.X / scale, image.Bounds.Y / scale, image.Bounds.Width / scale, image.Bounds.Height / scale));
        return part.Width * part.Height;
    }

    private void RemoveWhere(Func<TileKey, bool> unwanted)
    {
        foreach (var key in _tiles.Keys.Where(unwanted).ToList())
        {
            Remove(key);
        }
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