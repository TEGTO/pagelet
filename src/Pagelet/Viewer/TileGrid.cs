using System.Drawing;

namespace Pagelet.Viewer;

internal readonly record struct TileKey(int Page, float Scale, int Rotation, bool Dark, int Column, int Row)
{
    // Tells the documents that share a cache apart.
    public int Document { get; init; }

    public bool IsThumbnail { get; init; }

    // Counts the changes to the page.
    public int Edition { get; init; }

    public bool SamePage(TileKey other) => Document == other.Document && Page == other.Page && IsThumbnail == other.IsThumbnail;

    public bool SameLook(TileKey other) => SamePage(other) && Rotation == other.Rotation && Dark == other.Dark;

    public bool IsUpToDate(TileKey wanted) => SameLook(wanted) && Scale.Equals(wanted.Scale) && Edition == wanted.Edition;
}

internal abstract record WorkRequest(int Page);

internal sealed record PageRequest(int Page) : WorkRequest(Page);

internal sealed record TileRequest(TileKey Key, Rectangle Bounds) : WorkRequest(Key.Page)
{
    public long Bytes => 4L * Bounds.Width * Bounds.Height;
}

// Splits a page into equal parts, so a page at 800% renders only what is on screen. Most pages at normal zoom are one tile:
// every tile runs the whole page through MuPDF again, so fewer is faster.
internal static class TileGrid
{
    public const int MaxSide = 1536;

    // Tiles that touch the area, which is relative to the page's top left corner.
    public static IEnumerable<TileRequest> Covering(TileKey page, Size size, Rectangle area)
    {
        var visible = Rectangle.Intersect(area, new Rectangle(Point.Empty, size));
        if (visible.IsEmpty)
        {
            yield break;
        }

        int columns = Count(size.Width), rows = Count(size.Height);
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                var bounds = Rectangle.FromLTRB(
                    Edge(size.Width, column, columns), Edge(size.Height, row, rows),
                    Edge(size.Width, column + 1, columns), Edge(size.Height, row + 1, rows));
                if (bounds.IntersectsWith(visible))
                {
                    yield return new TileRequest(page with { Column = column, Row = row }, bounds);
                }
            }
        }
    }

    private static int Count(int length) => (length + MaxSide - 1) / MaxSide;

    private static int Edge(int length, int index, int count) => (int)((long)length * index / count);
}