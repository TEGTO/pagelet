namespace Pagelet.Selection;

internal readonly record struct TextPosition(int Page, int Index)
{
    public bool IsBefore(TextPosition other) => Page < other.Page || (Page == other.Page && Index < other.Index);
}

internal enum TextUnit
{
    Letter,
    Word,
    Line,
}

// What a drag started on (a gap between letters, a word or a line) stays selected whichever way the drag goes.
internal sealed record TextSelection(TextUnit Unit, TextPosition AnchorStart, TextPosition AnchorEnd, TextPosition Start, TextPosition End)
{
    public bool IsEmpty => !Start.IsBefore(End);

    public static TextSelection At(TextUnit unit, int page, TextSpan span)
    {
        TextPosition start = new(page, span.Start), end = new(page, span.End);
        return new TextSelection(unit, start, end, start, end);
    }

    public static TextSelection Everything(int pageCount) =>
        new(TextUnit.Letter, default, default, default, new TextPosition(pageCount - 1, int.MaxValue));

    public TextSelection ExtendTo(int page, TextSpan span)
    {
        TextPosition start = new(page, span.Start), end = new(page, span.End);
        return this with { Start = start.IsBefore(AnchorStart) ? start : AnchorStart, End = AnchorEnd.IsBefore(end) ? end : AnchorEnd };
    }

    public TextSpan On(int page)
    {
        if (page < Start.Page || page > End.Page)
        {
            return default;
        }

        var start = page == Start.Page ? Start.Index : 0;
        return new TextSpan(start, page == End.Page ? End.Index : int.MaxValue);
    }
}