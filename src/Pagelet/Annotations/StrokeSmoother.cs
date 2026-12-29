using System.Drawing;

namespace Pagelet.Annotations;

// Turns raw mouse points into a smooth freehand line while it is drawn, as in Darkshot: points closer together than the spacing are
// averaged (hand tremor, whole-pixel steps), and a quadratic B-spline runs through the averages. Only the end of the line ever changes.
// Points and width are in page units; the scale tells how large they are on the screen, where the tremor happens.
internal sealed class StrokeSmoother(PointF start, float strokeWidth, float scale)
{
    private const float Tolerance = 0.05f; // pixels between the curve and the straight pieces it is saved as

    // Wobble shows more on a wide stroke, which can't show fine detail anyway.
    private readonly float _spacing = MathF.Min(6 + (strokeWidth * scale / 3), 20) / scale;
    private readonly List<PointF> _settled = [start];
    private PointF _control = start;
    private PointF _pointer = start;
    private SizeF _sum;
    private int _count;

    // The line so far, always reaching the pointer.
    public PointF[] Points
    {
        get
        {
            List<PointF> points = [.. _settled];
            AddCurve(points, _control, _pointer);
            return [.. points];
        }
    }

    public void Add(PointF point)
    {
        if (point == _pointer)
        {
            return;
        }

        _pointer = point;
        _sum += new SizeF(point);
        _count++;
        if (Distance(point, _control) >= _spacing)
        {
            var next = new PointF(_sum.Width / _count, _sum.Height / _count);
            AddCurve(_settled, _control, new PointF((_control.X + next.X) / 2, (_control.Y + next.Y) / 2));
            _control = next;
            _sum = SizeF.Empty;
            _count = 0;
        }
    }

    private void AddCurve(List<PointF> points, PointF control, PointF end)
    {
        var from = points[^1];
        float bendX = from.X - (2 * control.X) + end.X, bendY = from.Y - (2 * control.Y) + end.Y;
        var steps = Math.Max(1, (int)MathF.Ceiling(MathF.Sqrt(MathF.Sqrt((bendX * bendX) + (bendY * bendY)) * scale / (4 * Tolerance))));
        for (var i = 1; i <= steps; i++)
        {
            float t = i / (float)steps, u = 1 - t;
            points.Add(new PointF(
                (u * u * from.X) + (2 * u * t * control.X) + (t * t * end.X),
                (u * u * from.Y) + (2 * u * t * control.Y) + (t * t * end.Y)));
        }
    }

    private static float Distance(PointF a, PointF b) => MathF.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));
}