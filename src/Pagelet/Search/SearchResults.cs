using Pagelet.Selection;
using System.Globalization;

namespace Pagelet.Search;

internal sealed record SearchQuery(string Text, bool MatchCase, int FromPage);

internal readonly record struct SearchMatch(int Page, TextSpan Span);

// Pages arrive in search order: from the page the search started on to the end, then from the beginning.
internal sealed class SearchResults(SearchQuery query)
{
    private readonly SortedList<int, TextSpan[]> _pages = [];
    private int _page = -1;
    private int _index;

    public SearchQuery Query { get; } = query;

    public bool IsComplete { get; set; }

    public int Count { get; private set; }

    public SearchMatch? Current => _page < 0 ? null : new SearchMatch(_page, _pages[_page][_index]);

    public string Summary
    {
        get
        {
            if (Count == 0)
            {
                return IsComplete ? "None" : string.Empty;
            }

            var before = _pages.TakeWhile(p => p.Key < _page).Sum(p => p.Value.Length);
            return string.Create(CultureInfo.InvariantCulture, $"{before + _index + 1} / {Count}");
        }
    }

    public void Add(int page, TextSpan[] matches)
    {
        _pages.Add(page, matches);
        Count += matches.Length;
        if (_page < 0)
        {
            _page = page;
        }
    }

    public IReadOnlyList<TextSpan> On(int page) => _pages.TryGetValue(page, out var matches) ? matches : [];

    public void Step(int direction)
    {
        if (_page < 0)
        {
            return;
        }

        _index += direction;
        if (_index >= 0 && _index < _pages[_page].Length)
        {
            return;
        }

        _page = _pages.GetKeyAtIndex((_pages.IndexOfKey(_page) + direction + _pages.Count) % _pages.Count);
        _index = direction > 0 ? 0 : _pages[_page].Length - 1;
    }
}