using System.Drawing;

namespace Pagelet.Annotations;

// What is being drawn with a tool. Points are on the unrotated page, which is shown at the given scale.
internal sealed class Draft(Tool tool, int page, PointF start, float scale)
{
    private readonly StrokeSmoother? _stroke = tool.Kind == AnnotationKind.Pen ? new StrokeSmoother(start, tool.Style.Width, scale) : null;
    private PointF _end = start;

    public Tool Tool { get; } = tool;

    public int Page => page;

    public PointF[] Points => _stroke?.Points ?? [Start, _end];

    public PointF Start { get; } = start;

    public RectangleF Box
    {
        get
        {
            var points = Points;
            return RectangleF.FromLTRB(points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y));
        }
    }

    public void MoveTo(PointF at)
    {
        _end = at;
        _stroke?.Add(at);
    }

    public NewAnnotation Finished() => new(Tool.Kind, page, Tool.Kind is AnnotationKind.Rectangle or AnnotationKind.FilledRectangle ? [Box.Location, new PointF(Box.Right, Box.Bottom)] : Points, Tool.Style.Color, Tool.Style.Width);
}