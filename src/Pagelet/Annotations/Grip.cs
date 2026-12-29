using System.Drawing;

namespace Pagelet.Annotations;

// Where an annotation can be taken to change its size: -1 is the left or top edge, 1 the right or bottom one, 0 the middle.
// An arrow has no edges but two ends: -1 is where it starts, 1 where it points.
internal readonly record struct Grip(int X, int Y)
{
    private const float Least = 3;
    private const float LeastTextBox = 20;

    private static readonly Grip[] Ends = [new(-1, -1), new(1, 1)];
    private static readonly Grip[] Edges = [.. Ends, new(1, -1), new(-1, 1), new(0, -1), new(0, 1), new(-1, 0), new(1, 0)];

    public static IReadOnlyList<Grip> Of(Annotation annotation) => annotation.Kind switch
    {
        AnnotationKind.Arrow => Ends,
        AnnotationKind.Pen or AnnotationKind.TextBox or AnnotationKind.Rectangle or AnnotationKind.FilledRectangle => Edges,
        _ => [],
    };

    // From one end to the other for an arrow, so width and height can be negative.
    public static RectangleF Box(Annotation annotation) => annotation is { Kind: AnnotationKind.Arrow, Lines: [[var from, .., var to], ..] }
        ? new RectangleF(from, new SizeF(to.X - from.X, to.Y - from.Y))
        : annotation.Area;

    public PointF On(RectangleF box) => new(box.X + (box.Width * (X + 1) / 2), box.Y + (box.Height * (Y + 1) / 2));

    // As far as the page allows.
    public RectangleF Drag(Annotation annotation, SizeF distance, SizeF page)
    {
        var box = Box(annotation);
        var least = annotation.Kind switch
        {
            AnnotationKind.Arrow => float.NegativeInfinity,
            AnnotationKind.TextBox => LeastTextBox,
            _ => Least,
        };
        var (left, right) = Side(box.Left, box.Right, X, distance.Width, page.Width);
        var (top, bottom) = Side(box.Top, box.Bottom, Y, distance.Height, page.Height);
        return RectangleF.FromLTRB(left, top, right, bottom);

        (float From, float To) Side(float from, float to, int end, float by, float length) => end switch
        {
            < 0 => (Math.Min(Math.Clamp(from + by, 0, length), to - least), to),
            > 0 => (from, Math.Max(Math.Clamp(to + by, 0, length), from + least)),
            _ => (from, to),
        };
    }
}