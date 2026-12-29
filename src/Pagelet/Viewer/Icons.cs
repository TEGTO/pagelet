using System.Drawing;

namespace Pagelet.Viewer;

// Polylines on a 16 x 16 grid.
internal static class Icons
{
    private const float Side = 16;
    private const float LineWidth = 1.4f;

    private static readonly PointF[][] Minus = [[new(3.5f, 8), new(12.5f, 8)]];
    private static readonly PointF[][] Plus = [[new(3.5f, 8), new(12.5f, 8)], [new(8, 3.5f), new(8, 12.5f)]];

    private static readonly PointF[][] FitWidth =
    [
        [new(1.5f, 3), new(1.5f, 13)], [new(14.5f, 3), new(14.5f, 13)], [new(4, 8), new(12, 8)],
        [new(6, 6), new(4, 8), new(6, 10)], [new(10, 6), new(12, 8), new(10, 10)],
    ];

    private static readonly PointF[][] FitPage =
    [
        [new(3, 1.5f), new(13, 1.5f), new(13, 14.5f), new(3, 14.5f), new(3, 1.5f)],
        [new(8, 4), new(8, 12)], [new(6.3f, 5.7f), new(8, 4), new(9.7f, 5.7f)], [new(6.3f, 10.3f), new(8, 12), new(9.7f, 10.3f)],
    ];

    private static readonly PointF[][] RotateRight = [Arc(8, 8.5f, 5.5f, -30, -320), [new(12.9f, 1.9f), new(12.8f, 5.8f), new(8.9f, 5.7f)]];
    private static readonly PointF[][] RotateLeft = [.. RotateRight.Select(line => line.Select(p => new PointF(Side - p.X, p.Y)).ToArray())];

    // A crescent: the outer edge of one circle, closed by the edge of another shifted up and right.
    private static readonly PointF[][] Moon = [[.. Arc(7.5f, 8.5f, 6, -69, -312), .. Arc(11.1f, 4.9f, 4.4f, 42, 186)]];

    private static readonly Dictionary<ViewCommand, PointF[][]> Lines = new()
    {
        [ViewCommand.ZoomOut] = Minus,
        [ViewCommand.ZoomIn] = Plus,
        [ViewCommand.FitWidth] = FitWidth,
        [ViewCommand.FitPage] = FitPage,
        [ViewCommand.RotateLeft] = RotateLeft,
        [ViewCommand.RotateRight] = RotateRight,
        [ViewCommand.DarkPages] = Moon,
    };

    public static void Draw(ViewCommand command, Span<uint> pixels, int stride, Rectangle clip, Rectangle button, float dpiScale, uint color)
    {
        var left = button.X + ((button.Width - (Side * dpiScale)) / 2);
        var top = button.Y + ((button.Height - (Side * dpiScale)) / 2);
        foreach (var line in Lines[command])
        {
            var points = Array.ConvertAll(line, p => new PointF(left + (p.X * dpiScale), top + (p.Y * dpiScale)));
            Strokes.Draw(pixels, stride, clip, points, LineWidth * dpiScale, color);
        }
    }

    // Angles in degrees, clockwise from the right.
    private static PointF[] Arc(float x, float y, float radius, float from, float to)
    {
        const int Steps = 20;
        return [.. Enumerable.Range(0, Steps + 1).Select(i =>
        {
            var angle = (from + ((to - from) * i / Steps)) * MathF.PI / 180;
            return new PointF(x + (radius * MathF.Cos(angle)), y + (radius * MathF.Sin(angle)));
        })];
    }
}