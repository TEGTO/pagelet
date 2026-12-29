using System.Drawing;

namespace Pagelet.Viewer;

// Anti-aliased polylines for the icons, without GDI+ or Direct2D: each pixel blends by its distance to the nearest segment.
internal static class Strokes
{
    public static void Draw(Span<uint> pixels, int stride, Rectangle clip, ReadOnlySpan<PointF> points, float width, uint color)
    {
        float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
        foreach (var p in points)
        {
            (left, top) = (MathF.Min(left, p.X), MathF.Min(top, p.Y));
            (right, bottom) = (MathF.Max(right, p.X), MathF.Max(bottom, p.Y));
        }

        var reach = (width / 2) + 1;
        var box = Rectangle.Intersect(clip, Rectangle.FromLTRB(
            (int)MathF.Floor(left - reach), (int)MathF.Floor(top - reach), (int)MathF.Ceiling(right + reach), (int)MathF.Ceiling(bottom + reach)));
        for (var y = box.Top; y < box.Bottom; y++)
        {
            for (var x = box.Left; x < box.Right; x++)
            {
                var coverage = Math.Clamp((width / 2) + 0.5f - Distance(points, x + 0.5f, y + 0.5f), 0, 1);
                if (coverage > 0)
                {
                    ref var pixel = ref pixels[(y * stride) + x];
                    pixel = Mix(pixel, color, (int)(coverage * 255));
                }
            }
        }
    }

    public static uint Mix(uint under, uint over, int alpha) => 0xFF000000
        | (Channel(under, over, alpha, 16) << 16)
        | (Channel(under, over, alpha, 8) << 8)
        | Channel(under, over, alpha, 0);

    private static uint Channel(uint under, uint over, int alpha, int shift) =>
        (uint)((((int)(under >> shift) & 0xFF) * (255 - alpha)) + (((int)(over >> shift) & 0xFF) * alpha) + 127) / 255;

    private static float Distance(ReadOnlySpan<PointF> points, float x, float y)
    {
        var nearest = float.MaxValue;
        for (var i = 1; i < points.Length; i++)
        {
            var (a, b) = (points[i - 1], points[i]);
            float vx = b.X - a.X, vy = b.Y - a.Y;
            var lengthSquared = (vx * vx) + (vy * vy);
            var t = lengthSquared < 1e-6f ? 0 : Math.Clamp((((x - a.X) * vx) + ((y - a.Y) * vy)) / lengthSquared, 0, 1);
            float ex = x - a.X - (t * vx), ey = y - a.Y - (t * vy);
            nearest = MathF.Min(nearest, (ex * ex) + (ey * ey));
        }

        return MathF.Sqrt(nearest);
    }
}