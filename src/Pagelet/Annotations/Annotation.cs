using System.Drawing;

namespace Pagelet.Annotations;

// The numbers are those of pgl_annotation_kind.
internal enum AnnotationKind
{
    // Shown, but not edited.
    Other = 0,
    Note = 1,
    Highlight = 2,
    Underline = 3,
    StrikeOut = 4,
    Pen = 5,
    TextBox = 6,
    Rectangle = 7,
    Arrow = 8,
    Squiggly = 9,
    FilledRectangle = 10,
}

internal static class AnnotationKinds
{
    public static bool IsTextMarkup(this AnnotationKind kind) => kind is AnnotationKind.Highlight or AnnotationKind.Underline or AnnotationKind.StrikeOut or AnnotationKind.Squiggly;

    // Of the line, or for a text box the size of its text.
    public static bool HasWidth(this AnnotationKind kind) => kind is AnnotationKind.Pen or AnnotationKind.Rectangle or AnnotationKind.Arrow or AnnotationKind.TextBox;

    public static string Name(this AnnotationKind kind) => kind switch
    {
        AnnotationKind.Note => "Note",
        AnnotationKind.Highlight => "Highlight",
        AnnotationKind.Underline => "Underline",
        AnnotationKind.StrikeOut => "Strikeout",
        AnnotationKind.Squiggly => "Squiggly",
        AnnotationKind.Pen => "Drawing",
        AnnotationKind.TextBox => "Text box",
        AnnotationKind.Rectangle => "Rectangle",
        AnnotationKind.FilledRectangle => "Filled rectangle",
        AnnotationKind.Arrow => "Arrow",
        AnnotationKind.Other or _ => "Annotation",
    };
}

// Points are on the unrotated page. Colours are 0xFFRRGGBB. Without an author it gets the name of the Windows user.
internal sealed record NewAnnotation(AnnotationKind Kind, int Page, PointF[] Points, uint Color, float Width = 0, string Text = "", string Author = "");

// Lines are the strokes of a pen or an arrow, or two corners of each marked line of text.
internal sealed record Annotation(int Id, int Page, AnnotationKind Kind, RectangleF Area, uint Color, float Width, PointF[][] Lines, string Text, string Author = "")
{
    public bool IsEditable => Kind != AnnotationKind.Other;

    public bool IsMovable => IsEditable && !Kind.IsTextMarkup();

    // Whether a click there is meant for it. What lies inside a rectangle stays within reach.
    public bool Touches(PointF at, float slack) => Kind switch
    {
        _ when Kind.IsTextMarkup() => Array.Exists(Lines, l => RectangleF.FromLTRB(l[0].X, l[0].Y, l[1].X, l[1].Y).Contains(at)),
        AnnotationKind.Pen or AnnotationKind.Arrow => Array.Exists(Lines, l => IsNear(l, at, slack + (Width / 2))),
        AnnotationKind.Rectangle => RectangleF.Inflate(Area, slack, slack).Contains(at) && !RectangleF.Inflate(Area, -slack - Width, -slack - Width).Contains(at),
        _ => Area.Contains(at),
    };

    private static bool IsNear(PointF[] line, PointF at, float distance)
    {
        for (var i = 1; i < line.Length; i++)
        {
            var (a, b) = (line[i - 1], line[i]);
            float vx = b.X - a.X, vy = b.Y - a.Y;
            var length = (vx * vx) + (vy * vy);
            var t = length <= 0 ? 0 : Math.Clamp((((at.X - a.X) * vx) + ((at.Y - a.Y) * vy)) / length, 0, 1);
            float dx = at.X - a.X - (t * vx), dy = at.Y - a.Y - (t * vy);
            if ((dx * dx) + (dy * dy) <= distance * distance)
            {
                return true;
            }
        }

        return false;
    }
}