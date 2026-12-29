namespace Pagelet.Annotations;

// The width is in points and only matters for kinds that have one. For a text box it is the font size.
internal readonly record struct ToolStyle(uint Color, float Width);

// What a drag on the page creates.
internal sealed record Tool(AnnotationKind Kind, ToolStyle Style);

// The last choice for each tool.
internal sealed class ToolStyles : IEquatable<ToolStyles>
{
    public const uint Yellow = 0xFFFFD433;
    public const uint Red = 0xFFE5383B;
    public const uint Black = 0xFF202020;

    private readonly Dictionary<AnnotationKind, ToolStyle> _styles;

    private ToolStyles(Dictionary<AnnotationKind, ToolStyle> styles) => _styles = styles;

    public static IReadOnlyList<uint> Colors { get; } = [Yellow, 0xFF6CCB5F, 0xFF3B8EEA, 0xFFF7903B, Red, Black];

    public static ToolStyles Default { get; } = new(new()
    {
        [AnnotationKind.Note] = new(Yellow, 0),
        [AnnotationKind.Highlight] = new(Yellow, 0),
        [AnnotationKind.Underline] = new(Red, 0),
        [AnnotationKind.StrikeOut] = new(Red, 0),
        [AnnotationKind.Squiggly] = new(Red, 0),
        [AnnotationKind.Pen] = new(Red, 2),
        [AnnotationKind.TextBox] = new(Black, 12),
        [AnnotationKind.Rectangle] = new(Red, 2),
        [AnnotationKind.FilledRectangle] = new(Red, 0),
        [AnnotationKind.Arrow] = new(Red, 2),
    });

    public IEnumerable<AnnotationKind> Kinds => _styles.Keys;

    public ToolStyle this[AnnotationKind kind] => _styles[kind];

    public ToolStyles With(AnnotationKind kind, ToolStyle style) => new(new(_styles) { [kind] = style });

    // Settings are compared as a whole.
    public bool Equals(ToolStyles? other) => other != null && _styles.All(s => other[s.Key] == s.Value);

    public override bool Equals(object? obj) => Equals(obj as ToolStyles);

    public override int GetHashCode() => _styles.Values.Aggregate(0, HashCode.Combine);
}