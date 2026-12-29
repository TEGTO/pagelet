namespace Pagelet.Navigation;

// Which entries of the contents are visible, as their parents are opened and closed. Entries are listed parents first.
internal sealed class ContentsTree
{
    private readonly ContentsEntry[] _entries;
    private readonly bool[] _open;
    private readonly List<int> _rows = [];

    public ContentsTree(ContentsEntry[] entries)
    {
        _entries = entries;
        _open = Array.ConvertAll(entries, e => e.IsOpen);
        ListRows();
    }

    public int RowCount => _rows.Count;

    public ContentsEntry this[int row] => _entries[_rows[row]];

    public bool HasChildren(int row) => HasChildrenAt(_rows[row]);

    public bool IsOpen(int row) => _open[_rows[row]];

    public void Toggle(int row)
    {
        _open[_rows[row]] ^= true;
        ListRows();
    }

    // An entry with everything below it, or without a row the whole tree.
    public void SetOpen(bool isOpen, int? row = null)
    {
        var first = row is { } at ? _rows[at] : 0;
        var next = row == null ? -1 : Array.FindIndex(_entries, first + 1, e => e.Level <= _entries[first].Level);
        Array.Fill(_open, isOpen, first, (next < 0 ? _entries.Length : next) - first);
        ListRows();
    }

    // The row of the section a point of the document belongs to, or of the closed parent hiding it.
    public int? RowAt(int page, float y) => IndexAt(_entries, page, y) is >= 0 and var current ? _rows.FindLastIndex(r => r <= current) : null;

    public static ContentsEntry? SectionAt(ContentsEntry[] entries, int page, float y) => entries.ElementAtOrDefault(IndexAt(entries, page, y));

    private static int IndexAt(ContentsEntry[] entries, int page, float y)
    {
        var current = -1;
        for (var i = 0; i < entries.Length; i++)
        {
            if (entries[i].Page >= 0 && IsReached(entries[i]) && (current < 0 || !IsBefore(entries[i], entries[current])))
            {
                current = i;
            }
        }

        return current;

        // A point, because targets arrive rounded.
        bool IsReached(ContentsEntry entry) => entry.Page < page || (entry.Page == page && entry.Target.Y <= y + 1);

        static bool IsBefore(ContentsEntry a, ContentsEntry b) => a.Page < b.Page || (a.Page == b.Page && a.Target.Y < b.Target.Y);
    }

    private bool HasChildrenAt(int index) => index + 1 < _entries.Length && _entries[index + 1].Level > _entries[index].Level;

    private void ListRows()
    {
        _rows.Clear();
        var hiddenBelow = int.MaxValue;
        for (var i = 0; i < _entries.Length; i++)
        {
            if (_entries[i].Level > hiddenBelow)
            {
                continue;
            }

            _rows.Add(i);
            hiddenBelow = HasChildrenAt(i) && !_open[i] ? _entries[i].Level : int.MaxValue;
        }
    }
}