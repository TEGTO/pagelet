using System.Drawing;
using System.Text;

namespace Pagelet.Selection;

// The letters of a page in reading order, with their boxes in points from the top left of the unrotated page.
// Every line ends with LineEnd or, last in its block, ParagraphEnd; those have an empty box.
internal sealed class PageText
{
    public const char LineEnd = '\n';
    public const char ParagraphEnd = '\u2029';

    // A drag past the end of a short line stays on it, even where longer lines nearby reach closer to the pointer.
    private const float VerticalWeight = 1000;

    private readonly RectangleF[] _boxes;
    private readonly List<TextSpan> _lines = [];

    public PageText(string letters, RectangleF[] boxes)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(boxes.Length, letters.Length);
        (Letters, _boxes) = (letters, boxes);
        var start = 0;
        for (var i = 0; i < letters.Length; i++)
        {
            if (IsLineEnd(letters[i]))
            {
                _lines.Add(new TextSpan(start, i));
                start = i + 1;
            }
        }
    }

    public static PageText Empty { get; } = new(string.Empty, []);

    public string Letters { get; }

    public static bool IsLineEnd(char letter) => letter is LineEnd or ParagraphEnd;

    public bool Contains(PointF at) => Array.Exists(_boxes, b => b.Contains(at));

    // The gap between letters closest to a point.
    public int CaretAt(PointF at)
    {
        if (NearestLetter(at) is not { } letter)
        {
            return 0;
        }

        var line = LineOf(letter);
        PointF first = Center(_boxes[line.Start]), last = Center(_boxes[line.End - 1]), center = Center(_boxes[letter]);
        var (dx, dy) = line.End - line.Start == 1 ? (1, 0) : (last.X - first.X, last.Y - first.Y);
        return ((at.X - center.X) * dx) + ((at.Y - center.Y) * dy) > 0 ? letter + 1 : letter;
    }

    public TextSpan WordAt(PointF at)
    {
        if (NearestLetter(at) is not { } letter)
        {
            return default;
        }

        if (!IsWordLetter(letter))
        {
            return new TextSpan(letter, letter + 1);
        }

        int start = letter, end = letter + 1;
        while (start > 0 && IsWordLetter(start - 1))
        {
            start--;
        }

        while (end < Letters.Length && IsWordLetter(end))
        {
            end++;
        }

        return new TextSpan(start, end);
    }

    public TextSpan LineAt(PointF at) => NearestLetter(at) is { } letter ? LineOf(letter) : default;

    // One box per line, or per letter where the line is slanted.
    public IEnumerable<RectangleF> Boxes(TextSpan span)
    {
        foreach (var line in _lines)
        {
            var part = new TextSpan(Math.Max(span.Start, line.Start), Math.Min(span.End, line.End));
            if (part.IsEmpty)
            {
                continue;
            }

            if (IsSlanted(line))
            {
                for (var i = part.Start; i < part.End; i++)
                {
                    yield return _boxes[i];
                }
            }
            else
            {
                yield return Bounds(part);
            }
        }
    }

    // Plain text, with the lines of a paragraph joined.
    public string Copy(TextSpan span)
    {
        var text = new StringBuilder();
        var end = Math.Min(span.End, Letters.Length);
        for (var i = span.Start; i < end; i++)
        {
            if (!IsLineEnd(Letters[i]))
            {
                _ = text.Append(Letters[i]);
            }
            else if (i + 1 < end)
            {
                EndLine(text, i);
            }
        }

        return text.ToString();
    }

    // "exam-" + "ple": the hyphen is there only because the line ended.
    public static bool SplitsWord(string letters, int lineEnd) =>
        lineEnd >= 2 && lineEnd + 1 < letters.Length && letters[lineEnd - 1] is '-' or '\u2010' or '\u00AD'
        && char.IsLetter(letters[lineEnd - 2]) && char.IsLower(letters[lineEnd + 1]);

    // Chinese and Japanese put no space between words, so none belongs where a line wraps.
    public static bool WrapsWithoutSpace(string letters, int lineEnd) => lineEnd > 0 && letters[lineEnd - 1] is (>= '\u2E80' and < '\uAC00') or (>= '\uF900' and < '\uFFEF');

    private void EndLine(StringBuilder text, int lineEnd)
    {
        while (text.Length > 0 && text[^1] == ' ')
        {
            text.Length--;
        }

        switch (JoinAfter(lineEnd))
        {
            case Join.Paragraph when SplitsWord(Letters, lineEnd):
                text.Length--;
                break;
            case Join.Paragraph when !WrapsWithoutSpace(Letters, lineEnd):
                _ = text.Append(' ');
                break;
            case Join.Cell:
                _ = text.Append('\t');
                break;
            case Join.None:
                _ = text.Append("\r\n");
                break;
            default:
                break;
        }
    }

    private enum Join
    {
        None,
        Paragraph,
        Cell,
    }

    // A line wrapped if the next one's first word had no room left on it. Otherwise it was ended on purpose, as in a list.
    private Join JoinAfter(int lineEnd)
    {
        var index = _lines.FindIndex(l => l.End == lineEnd);
        if (index + 1 >= _lines.Count || _lines[index].IsEmpty || _lines[index + 1].IsEmpty)
        {
            return Join.None;
        }

        RectangleF line = Bounds(_lines[index]), next = Bounds(_lines[index + 1]);
        if (Math.Min(line.Bottom, next.Bottom) - Math.Max(line.Top, next.Top) > line.Height / 2 && next.Left >= line.Right)
        {
            return Join.Cell;
        }

        if (Letters[lineEnd] == ParagraphEnd)
        {
            return Join.None;
        }

        var last = index + 1;
        while (last > 0 && Letters[_lines[last - 1].End] != ParagraphEnd)
        {
            last--;
        }

        var right = float.MinValue;
        do
        {
            right = _lines[last].IsEmpty ? right : Math.Max(right, Bounds(_lines[last]).Right);
        }
        while (Letters[_lines[last++].End] != ParagraphEnd && last < _lines.Count);

        var word = _lines[index + 1];
        var space = Letters.IndexOf(' ', word.Start, word.End - word.Start);
        var needed = Bounds(space > word.Start ? word with { End = space } : word).Width;
        return line.Right + needed + (line.Height / 4) >= right ? Join.Paragraph : Join.None;
    }

    private bool IsWordLetter(int index)
    {
        var letter = Letters[index];
        return char.IsLetterOrDigit(letter) || char.IsSurrogate(letter) || letter == '_'
            || (letter is '\'' or '\u2019' && index > 0 && index + 1 < Letters.Length && char.IsLetter(Letters[index - 1]) && char.IsLetter(Letters[index + 1]));
    }

    private int? NearestLetter(PointF at)
    {
        int? nearest = null;
        var best = float.MaxValue;
        for (var i = 0; i < _boxes.Length; i++)
        {
            var box = _boxes[i];
            float dx = Math.Max(0, Math.Max(box.Left - at.X, at.X - box.Right)), dy = Math.Max(0, Math.Max(box.Top - at.Y, at.Y - box.Bottom));
            var distance = (dx * dx) + (VerticalWeight * dy * dy);
            if (distance < best && !IsLineEnd(Letters[i]))
            {
                (nearest, best) = (i, distance);
            }
        }

        return nearest;
    }

    private TextSpan LineOf(int letter) => _lines.Find(l => letter < l.End);

    private bool IsSlanted(TextSpan line)
    {
        PointF first = Center(_boxes[line.Start]), last = Center(_boxes[line.End - 1]);
        var size = Math.Max(_boxes[line.Start].Height, _boxes[line.Start].Width);
        return Math.Abs(last.X - first.X) > size && Math.Abs(last.Y - first.Y) > size;
    }

    private RectangleF Bounds(TextSpan span)
    {
        var bounds = _boxes[span.Start];
        for (var i = span.Start + 1; i < span.End; i++)
        {
            bounds = RectangleF.Union(bounds, _boxes[i]);
        }

        return bounds;
    }

    private static PointF Center(RectangleF box) => new(box.X + (box.Width / 2), box.Y + (box.Height / 2));
}