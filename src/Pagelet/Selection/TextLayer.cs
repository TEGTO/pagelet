using Pagelet.Document;
using Pagelet.Native;
using Pagelet.Navigation;
using Pagelet.Search;
using Pagelet.Viewer;
using System.Drawing;

namespace Pagelet.Selection;

// What lies over the pages of one document: their text and links, the selection and the search matches.
// Points are relative to the page area, as in the viewport.
internal sealed class TextLayer(DocumentWorker worker, Viewport viewport)
{
    private const uint MatchColor = 0xFFFFC400;
    private const uint CurrentMatchColor = 0xFFFF6A00;
    private const int SelectionStrength = 90;
    private const int MatchStrength = 110;
    private const int CurrentMatchStrength = 150;
    // Texts of pages this far from the screen are dropped.
    private const int KeptAround = 3;

    private readonly Dictionary<int, PageRead> _pages = [];
    private SearchMatch? _toReveal;

    public TextSelection? Selection { get; private set; }

    public SearchResults? Results { get; private set; }

    public bool IsRead(int page) => _pages.ContainsKey(page);

    public PageText TextOf(int page) => _pages.TryGetValue(page, out var read) ? read.Text : PageText.Empty;

    public void Add(PageRead page)
    {
        _pages[page.Page] = page;
        RevealMatch();
    }

    public IEnumerable<PageRequest> Missing(int first, int last) =>
        Enumerable.Range(first, last - first + 1).Where(p => !IsRead(p)).Select(p => new PageRequest(p));

    public void DropFar(int first, int last)
    {
        foreach (var page in _pages.Keys.Where(p => p < first - KeptAround || p > last + KeptAround).ToList())
        {
            _ = _pages.Remove(page);
        }
    }

    public bool IsOnText(Point at)
    {
        var (page, point) = viewport.ToPage(at);
        return TextOf(page).Contains(point);
    }

    public PageLink? LinkAt(Point at)
    {
        var (page, point) = viewport.ToPage(at);
        return _pages.TryGetValue(page, out var read) ? Array.Find(read.Links, l => l.IsSafe && l.Area.Contains(point)) : null;
    }

    public void Select(Point at, TextUnit unit)
    {
        var (page, span) = Under(at, unit);
        Selection = TextSelection.At(unit, page, span);
    }

    public void ExtendSelection(Point at)
    {
        if (Selection != null && IsRead(viewport.ToPage(at).Page))
        {
            var (page, span) = Under(at, Selection.Unit);
            Selection = Selection.ExtendTo(page, span);
        }
    }

    public void SelectAll() => Selection = TextSelection.Everything(viewport.Layout.PageCount);

    public void SelectPage(int page) => Selection = TextSelection.At(TextUnit.Letter, page, new TextSpan(0, int.MaxValue));

    public void Deselect() => Selection = null;

    // The text arrives as a TextCopied event: a long selection has pages that must be read first.
    public void Copy()
    {
        if (Selection is { IsEmpty: false } selection)
        {
            worker.Copy(selection);
        }
    }

    public void Search(string text, bool matchCase, int fromPage)
    {
        _toReveal = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            EndSearch();
            return;
        }

        Results = new SearchResults(new SearchQuery(text, matchCase, fromPage));
        worker.Search(Results.Query);
    }

    public void EndSearch()
    {
        (Results, _toReveal) = (null, null);
        worker.EndSearch();
    }

    public void AddMatches(PageSearched found)
    {
        // By reference: typing a letter and deleting it again makes an equal query, whose results come in anew.
        if (Results == null || !ReferenceEquals(Results.Query, found.Query))
        {
            return;
        }

        var isFirst = Results.Count == 0;
        Results.Add(found.Page, found.Matches);
        if (isFirst)
        {
            ShowCurrentMatch();
        }
    }

    public void Complete(SearchQuery query)
    {
        if (ReferenceEquals(Results?.Query, query))
        {
            Results.IsComplete = true;
        }
    }

    public void StepMatch(int direction)
    {
        Results?.Step(direction);
        ShowCurrentMatch();
    }

    public void Draw(DibSurface frame, Rectangle area, bool darkPages)
    {
        var (first, last) = viewport.VisiblePages;
        for (var page = first; page <= last; page++)
        {
            foreach (var match in Results?.On(page) ?? [])
            {
                var isCurrent = Results!.Current == new SearchMatch(page, match);
                var (color, strength) = isCurrent ? (CurrentMatchColor, CurrentMatchStrength) : (MatchColor, MatchStrength);
                Mark(match, color, strength);
            }

            Mark(Selection?.On(page) ?? default, Palette.Selection, SelectionStrength);

            void Mark(TextSpan span, uint color, int strength)
            {
                foreach (var line in OnScreen(page, span))
                {
                    var target = line with { X = line.X + area.X, Y = line.Y + area.Y };
                    frame.Tint(Rectangle.Intersect(target, area), color, strength, darkPages);
                }
            }
        }
    }

    private IEnumerable<Rectangle> OnScreen(int page, TextSpan span)
    {
        var above = Rectangle.Empty;
        foreach (var box in TextOf(page).Boxes(span))
        {
            var line = viewport.ToScreen(page, box);
            // The boxes of tightly set lines overlap, and a pixel marked twice would stand out.
            yield return line.IntersectsWith(above) && line.Top > above.Top ? Rectangle.FromLTRB(line.Left, above.Bottom, line.Right, Math.Max(line.Bottom, above.Bottom)) : line;
            above = line;
        }
    }

    private (int Page, TextSpan Span) Under(Point at, TextUnit unit)
    {
        var (page, point) = viewport.ToPage(at);
        var text = TextOf(page);
        return (page, unit switch
        {
            TextUnit.Word => text.WordAt(point),
            TextUnit.Line => text.LineAt(point),
            TextUnit.Letter or _ => new TextSpan(text.CaretAt(point), text.CaretAt(point)),
        });
    }

    private void ShowCurrentMatch()
    {
        _toReveal = Results?.Current;
        if (_toReveal is { } match && !IsRead(match.Page))
        {
            // Its text is read once it is on screen; then the match itself can be shown.
            viewport.GoTo(match.Page);
        }

        RevealMatch();
    }

    private void RevealMatch()
    {
        if (_toReveal is not { } match || !IsRead(match.Page))
        {
            return;
        }

        _toReveal = null;
        foreach (var box in TextOf(match.Page).Boxes(match.Span).Take(1))
        {
            viewport.Reveal(match.Page, box);
        }
    }
}