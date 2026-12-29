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

    // The row of the section a point of the document belongs to, or of the closed parent hiding it.
    public int? RowAt(int page, float y)
    {
        var current = -1;
        for (var i = 0; i < _entries.Length; i++)
        {
            if (_entries[i].Page >= 0 && IsReached(_entries[i]) && (current < 0 || !IsBefore(_entries[i], _entries[current])))
            {
                current = i;
            }
        }

        return current < 0 ? null : _rows.FindLastIndex(r => r <= current);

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