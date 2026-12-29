namespace Pagelet.Selection;

// Letters of one page; End is not included.
internal readonly record struct TextSpan(int Start, int End)
{
    public bool IsEmpty => End <= Start;
}