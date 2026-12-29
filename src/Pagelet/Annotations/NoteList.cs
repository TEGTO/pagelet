namespace Pagelet.Annotations;

// A page, someone's notes on it, or one note.
internal readonly record struct NoteRow(int Page, string? Author, Annotation? Note, int Count);

// The notes as a tree: by page, then by who wrote them. Those without a name come directly below their page.
internal sealed class NoteList
{
    private readonly HashSet<(int Page, string? Author)> _closed = [];
    private IReadOnlyList<Annotation> _notes = [];
    private List<NoteRow>? _rows;

    public IReadOnlyList<NoteRow> Rows(IReadOnlyList<Annotation> notes)
    {
        if (_rows == null || notes != _notes)
        {
            (_notes, _rows) = (notes, [.. notes.GroupBy(n => n.Page).SelectMany(OnPage)]);
        }

        return _rows;
    }

    public bool IsOpen(NoteRow row) => !_closed.Contains((row.Page, row.Author));

    public void Toggle(NoteRow row)
    {
        if (!_closed.Remove((row.Page, row.Author)))
        {
            _ = _closed.Add((row.Page, row.Author));
        }

        _rows = null;
    }

    private IEnumerable<NoteRow> OnPage(IGrouping<int, Annotation> page)
    {
        var header = new NoteRow(page.Key, null, null, page.Count());
        return [header, .. IsOpen(header) ? page.GroupBy(n => n.Author).OrderBy(a => a.Key, StringComparer.CurrentCultureIgnoreCase).SelectMany(By) : []];
    }

    private IEnumerable<NoteRow> By(IGrouping<string, Annotation> author)
    {
        var notes = author.Select(n => new NoteRow(n.Page, author.Key, n, 1));
        if (author.Key.Length == 0)
        {
            return notes;
        }

        var header = new NoteRow(author.First().Page, author.Key, null, author.Count());
        return [header, .. IsOpen(header) ? notes : []];
    }
}