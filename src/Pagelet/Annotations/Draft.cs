using System.Drawing;

namespace Pagelet.Annotations;

// What is being drawn with a tool. Points are on the unrotated page.
internal sealed class Draft(Tool tool, int page, PointF start)
{
    private readonly List<PointF> _points = [start, start];

    public Tool Tool => tool;

    public int Page => page;

    public IReadOnlyList<PointF> Points => _points;

    public PointF Start => start;

    public RectangleF Box => RectangleF.FromLTRB(Math.Min(start.X, _points[^1].X), Math.Min(start.Y, _points[^1].Y), Math.Max(start.X, _points[^1].X), Math.Max(start.Y, _points[^1].Y));

    public void MoveTo(PointF at)
    {
        if (tool.Kind == AnnotationKind.Pen)
        {
            _points.Add(at);
        }
        else
        {
            _points[^1] = at;
        }
    }

    public NewAnnotation Finished() => new(tool.Kind, page, tool.Kind == AnnotationKind.Rectangle ? [Box.Location, new PointF(Box.Right, Box.Bottom)] : [.. _points], tool.Style.Color, tool.Style.Width);
}