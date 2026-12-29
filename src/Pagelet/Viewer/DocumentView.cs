using System.Drawing;
using System.Globalization;
using Pagelet.Document;
using Pagelet.Native;
using Windows.Win32.Graphics.Gdi;

namespace Pagelet.Viewer;

// One open document: its worker, scroll position and rendered tiles.
internal sealed class DocumentView(DocumentWorker worker, string path) : IDisposable
{
    private const long CacheLimit = 48 << 20;

    private readonly TileCache _cache = new(CacheLimit);
    private readonly HashSet<int> _broken = [];
    private string[] _labels = [];

    public string Path { get; } = path;

    public Viewport Viewport { get; } = new();

    public string? Error { get; private set; }

    // Everything on screen is sharp.
    public bool IsSettled { get; private set; }

    public string PageText
    {
        get
        {
            if (Viewport.IsEmpty)
            {
                return string.Empty;
            }

            var number = string.Create(CultureInfo.InvariantCulture, $"{Viewport.CurrentPage + 1} / {Viewport.Layout.PageCount}");
            var label = _labels.ElementAtOrDefault(Viewport.CurrentPage);
            return string.IsNullOrEmpty(label) || label == (Viewport.CurrentPage + 1).ToString(CultureInfo.InvariantCulture) ? number : $"{label}  ({number})";
        }
    }

    // A page number, else one of the document's own page labels.
    public int? FindPage(string text)
    {
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
        {
            return Math.Clamp(number, 1, Math.Max(1, Viewport.Layout.PageCount)) - 1;
        }

        var index = Array.FindIndex(_labels, l => l.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase));
        return index < 0 ? null : index;
    }

    public void Collect()
    {
        foreach (var finished in worker.Collect())
        {
            switch (finished)
            {
                case PagesMeasured measured:
                    Viewport.SetPages(measured.Sizes);
                    break;
                case LabelsRead read:
                    _labels = read.Labels;
                    break;
                case TileRendered rendered:
                    _cache.Add(rendered.Image);
                    break;
                case TileFailed failed:
                    _broken.Add(failed.Key.Page);
                    break;
                case OpenFailed failed:
                    Error = failed.Reason;
                    break;
            }
        }
    }

    public void Draw(DibSurface frame, Rectangle area, Palette palette, bool darkPages, TextPainter text)
    {
        frame.Fill(area, palette.Canvas);
        _cache.BeginFrame();
        var missing = new List<TileRequest>();
        var (first, last) = Viewport.VisiblePages;
        for (var page = first; page <= last; page++)
        {
            DrawPage(frame, area, page, darkPages, palette, text, missing);
        }

        IsSettled = !Viewport.IsEmpty && missing.Count == 0;
        AddNearby(area.Size, darkPages, missing);
        _cache.Trim();
        worker.Want(missing);
    }

    public void Dispose()
    {
        worker.Dispose();
        _cache.Dispose();
    }

    private void DrawPage(DibSurface frame, Rectangle area, int page, bool darkPages, Palette palette, TextPainter text, List<TileRequest> missing)
    {
        var bounds = Viewport.Bounds(page);
        var target = bounds with { X = bounds.X + area.X, Y = bounds.Y + area.Y };
        frame.Fill(Rectangle.Intersect(target, area), darkPages ? Palette.DarkPaper : Palette.LightPaper);
        if (_broken.Contains(page))
        {
            text.Draw(frame.Dc, "This page can't be shown", Rectangle.Intersect(target, area), palette.Muted, DRAW_TEXT_FORMAT.DT_CENTER);
            return;
        }

        var key = Key(page, darkPages);
        var visible = Rectangle.Intersect(new Rectangle(new Point(-bounds.X, -bounds.Y), area.Size), new Rectangle(Point.Empty, bounds.Size));
        var tiles = TileGrid.Covering(key, bounds.Size, visible).ToList();
        var ready = tiles.ConvertAll(t => _cache.Find(t.Key));
        if (ready.Contains(null))
        {
            missing.AddRange(tiles.Where((_, i) => ready[i] == null));
            foreach (var image in _cache.StandIns(key, new RectangleF(visible.X / key.Scale, visible.Y / key.Scale, visible.Width / key.Scale, visible.Height / key.Scale)))
            {
                var ratio = key.Scale / image.Key.Scale;
                var from = image.Bounds;
                frame.DrawImage(image.Pixels(), from.Size, Rectangle.FromLTRB(
                    target.X + (int)MathF.Round(from.Left * ratio), target.Y + (int)MathF.Round(from.Top * ratio),
                    target.X + (int)MathF.Round(from.Right * ratio), target.Y + (int)MathF.Round(from.Bottom * ratio)), Rectangle.Intersect(area, target));
            }
        }
        else
        {
            _cache.DropStandIns(key);
        }

        foreach (var image in ready.OfType<TileImage>())
        {
            var place = image.Bounds;
            place.Offset(target.Location);
            frame.DrawImage(image.Pixels(), image.Bounds.Size, place, area);
        }
    }

    // Half a screen further down, then up, so ordinary scrolling never meets a blank page.
    private void AddNearby(Size view, bool darkPages, List<TileRequest> missing)
    {
        if (Viewport.IsEmpty)
        {
            return;
        }

        var room = _cache.Limit - _cache.BytesInUse - missing.Sum(t => t.Bytes);
        var ahead = view.Height / 2;
        foreach (var strip in (ReadOnlySpan<Rectangle>)[new(0, view.Height, view.Width, ahead), new(0, -ahead, view.Width, ahead)])
        {
            var top = Viewport.Y + strip.Top;
            var last = Viewport.Layout.PageAt(top + ahead);
            for (var page = Viewport.Layout.PageAt(top); page <= last && !_broken.Contains(page); page++)
            {
                var bounds = Viewport.Bounds(page);
                foreach (var tile in TileGrid.Covering(Key(page, darkPages), bounds.Size, strip with { X = -bounds.X, Y = strip.Y - bounds.Y }))
                {
                    if (tile.Bytes <= room && _cache.Find(tile.Key) == null && !missing.Contains(tile))
                    {
                        missing.Add(tile);
                        room -= tile.Bytes;
                    }
                }
            }
        }
    }

    private TileKey Key(int page, bool darkPages) => new(page, Viewport.Layout[page].Scale, Viewport.Rotation, darkPages, 0, 0);
}