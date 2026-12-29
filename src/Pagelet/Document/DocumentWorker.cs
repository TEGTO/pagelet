using System.Drawing;
using System.Text;
using Pagelet.Navigation;
using Pagelet.Search;
using Pagelet.Selection;
using Pagelet.Viewer;

namespace Pagelet.Document;

// The one thread that touches a document. The window tells it what it wants and collects what is finished.
internal sealed class DocumentWorker : IDisposable
{
    private const int MeasuredAtOnce = 256;
    // MuPDF recurses into nested objects.
    private const int StackBytes = 4 << 20;
    // Page texts kept while the search box is open, so each further letter typed doesn't read the document again.
    private const int MaxSearchLetters = 16 << 20;

    // Long jobs, most urgent first. They run in small steps, in the gaps between requests.
    private enum Job
    {
        Copy,
        Contents,
        Measure,
        Search,
        FreePictures,
    }

    private readonly string _path;
    private readonly string? _password;
    private readonly object _gate = new();
    private readonly Queue<DocumentEvent> _finished = [];
    private readonly IEnumerator<bool>?[] _jobs = new IEnumerator<bool>?[Enum.GetValues<Job>().Length];
    private readonly Dictionary<int, string> _searchTexts = [];
    private int _searchLetters;
    private List<WorkRequest> _wanted = [];
    private WorkRequest? _current;
    private IEnumerator<bool>? _currentJob;
    private bool _interrupted;
    private PdfDocument? _document;
    private Action? _notify;
    private bool _stopping;

    public DocumentWorker(string path, string? password = null)
    {
        (_path, _password) = (path, password);
        new Thread(Run, StackBytes) { IsBackground = true, Name = "Document" }.Start();
    }

    public bool IsRendering
    {
        get
        {
            lock (_gate)
            {
                return _current is TileRequest;
            }
        }
    }

    // Called on the worker thread whenever something is ready to collect, and at once if something already is.
    public void NotifyWith(Action notify)
    {
        bool ready;
        lock (_gate)
        {
            _notify = notify;
            ready = _finished.Count > 0;
        }

        if (ready)
        {
            notify();
        }
    }

    // Replaces earlier wishes, most important first. Work nobody wants any more is interrupted.
    public void Want(IEnumerable<WorkRequest> requests)
    {
        lock (_gate)
        {
            var tiles = _finished.OfType<TileRendered>().Select(e => e.Image.Key).ToHashSet();
            var pages = _finished.OfType<PageRead>().Select(e => e.Page).ToHashSet();
            _wanted = [.. requests.Where(r => r is TileRequest tile ? !tiles.Contains(tile.Key) : r is PageRequest page && !pages.Contains(page.Page))];
            // Interrupted work that is wanted again after all stays on the list, to be done anew.
            if (!_interrupted && _current != null)
            {
                _interrupted = !_wanted.Remove(_current);
            }
            else if (_currentJob != null && _wanted.Count > 0)
            {
                _interrupted = true;
            }

            if (_interrupted)
            {
                _document?.CancelRender();
            }

            Monitor.Pulse(_gate);
        }
    }

    // Replaces the search in progress.
    public void Search(SearchQuery query) => Start(Job.Search, Find(query));

    public void EndSearch() => Start(Job.Search, ForgetSearch());

    // Answers with TextCopied.
    public void Copy(TextSelection selection) => Start(Job.Copy, CopyText(selection));

    // Answers with ContentsRead.
    public void ReadContents() => Start(Job.Contents, FindContents());

    // For a document nobody looks at for now. Whatever is wanted later is decoded again.
    public void FreePictures() => Start(Job.FreePictures, DropPictures());

    public IReadOnlyList<DocumentEvent> Collect()
    {
        lock (_gate)
        {
            DocumentEvent[] finished = [.. _finished];
            _finished.Clear();
            return finished;
        }
    }

    // Doesn't wait: MuPDF notices a cancel only between drawing steps, and one step of a hostile page can take a minute.
    // The thread closes the document on its way out.
    public void Dispose()
    {
        lock (_gate)
        {
            _stopping = true;
            _notify = null;
            _document?.CancelRender();
            Monitor.Pulse(_gate);
            DropFinished();
        }
    }

    private void DropFinished()
    {
        foreach (var tile in _finished.OfType<TileRendered>())
        {
            tile.Image.Dispose();
        }

        _finished.Clear();
    }

    private void Start(Job job, IEnumerator<bool> steps)
    {
        lock (_gate)
        {
            if (_currentJob != null && _currentJob == _jobs[(int)job])
            {
                _document?.CancelRender();
            }

            _jobs[(int)job] = steps;
            Monitor.Pulse(_gate);
        }
    }

    private void Run()
    {
        try
        {
            // Before opening, or a change made in between would go unnoticed.
            using var watch = new FileWatch(_path, () => Finish(new FileChanged(), isWork: false));
            using var document = PdfDocument.Open(_path, _password);
            var sizes = new SizeF[document.PageCount];
            document.ReadPageSizes(0, sizes.AsSpan(0, 1));
            Array.Fill(sizes, sizes[0]);
            lock (_gate)
            {
                _document = document;
                _jobs[(int)Job.Measure] = Measure(document, sizes);
            }

            Finish(new PagesMeasured([.. sizes]));
            while (Next() is { } work)
            {
                work(document);
            }
        }
        catch (PdfException ex)
        {
            Finish(new OpenFailed(ex.Message, ex.PasswordNeeded));
        }
        finally
        {
            // Under the lock: Want and Dispose must not cancel a render in a closed document.
            lock (_gate)
            {
                _document = null;
            }
        }
    }

    private Action<PdfDocument>? Next()
    {
        lock (_gate)
        {
            (_current, _currentJob, _interrupted) = (null, null, false);
            while (!_stopping && _wanted.Count == 0 && Array.TrueForAll(_jobs, j => j == null))
            {
                Monitor.Wait(_gate);
            }

            if (_stopping)
            {
                return null;
            }

            _document!.AllowRender(); // under the lock, so a cancel can only come after it
            if (_wanted.Count == 0)
            {
                _currentJob = Array.Find(_jobs, j => j != null)!;
                return _ => Step(_currentJob);
            }

            _current = _wanted[0];
            _wanted.RemoveAt(0);
            return _current switch
            {
                TileRequest tile => document => Render(document, tile),
                PageRequest page => document => ReadPage(document, page.Page),
                _ => throw new InvalidOperationException(),
            };
        }
    }

    private void Step(IEnumerator<bool> steps)
    {
        if (steps.MoveNext())
        {
            return;
        }

        lock (_gate)
        {
            // It may have been replaced while it took its last step.
            if (Array.IndexOf(_jobs, steps) is >= 0 and var done)
            {
                _jobs[done] = null;
            }
        }
    }

    private IEnumerator<bool> Measure(PdfDocument document, SizeF[] sizes)
    {
        for (var measured = 1; measured < sizes.Length; measured += MeasuredAtOnce)
        {
            document.ReadPageSizes(measured, sizes.AsSpan(measured, Math.Min(MeasuredAtOnce, sizes.Length - measured)));
            yield return true;
        }

        if (sizes.Length > 1)
        {
            Finish(new PagesMeasured(sizes));
        }

        if (document.HasPageLabels)
        {
            Finish(new LabelsRead([.. Enumerable.Range(0, document.PageCount).Select(document.PageLabel)]));
        }
    }

    private IEnumerator<bool> Find(SearchQuery query)
    {
        var count = _document!.PageCount;
        for (var i = 0; i < count; i++)
        {
            var page = (query.FromPage + i) % count;
            string? letters;
            while ((letters = SearchText(page)) == null)
            {
                yield return true;
            }

            var matches = TextMatcher.Find(letters, query.Text, query.MatchCase);
            if (matches.Count > 0)
            {
                Finish(new PageSearched(query, page, [.. matches]));
            }

            yield return true;
        }

        Finish(new SearchEnded(query));
    }

    private string? SearchText(int page)
    {
        if (!_searchTexts.TryGetValue(page, out var letters))
        {
            letters = ReadText(_document!, page)?.Letters;
            if (letters != null && _searchLetters + letters.Length <= MaxSearchLetters)
            {
                _searchTexts.Add(page, letters);
                _searchLetters += letters.Length;
            }
        }

        return letters;
    }

    private IEnumerator<bool> ForgetSearch()
    {
        _searchTexts.Clear();
        _searchLetters = 0;
        yield break;
    }

    private IEnumerator<bool> FindContents()
    {
        ContentsEntry[] entries = [];
        try
        {
            entries = _document!.ReadContents();
        }
        catch (PdfException)
        {
            // Shown like a document without contents: its pages are still readable.
        }

        Finish(new ContentsRead(entries));
        yield break;
    }

    private IEnumerator<bool> DropPictures()
    {
        _document!.FreePictures();
        yield break;
    }

    private IEnumerator<bool> CopyText(TextSelection selection)
    {
        var copied = new StringBuilder();
        for (var page = selection.Start.Page; page <= selection.End.Page; page++)
        {
            PageText? text;
            while ((text = ReadText(_document!, page)) == null)
            {
                yield return true;
            }

            var part = text.Copy(selection.On(page));
            copied.Append(copied.Length > 0 && part.Length > 0 ? "\r\n" : string.Empty).Append(part);
            yield return true;
        }

        Finish(new TextCopied(copied.ToString()));
    }

    // Null when interrupted. A page that can't be read counts as empty.
    private static PageText? ReadText(PdfDocument document, int page)
    {
        try
        {
            return document.ReadPageText(page);
        }
        catch (PdfException)
        {
            return PageText.Empty;
        }
    }

    private void ReadPage(PdfDocument document, int page)
    {
        if (ReadText(document, page) is not { } text)
        {
            return;
        }

        try
        {
            Finish(new PageRead(page, text, document.ReadPageLinks(page)));
        }
        catch (PdfException)
        {
            Finish(new PageRead(page, text, []));
        }
    }

    private void Render(PdfDocument document, TileRequest request)
    {
        var image = new TileImage(request);
        DocumentEvent? result = null;
        try
        {
            var view = new PageView(request.Key.Page, request.Key.Scale, request.Key.Rotation, request.Key.Dark, request.Bounds);
            if (document.Render(view, image.Pixels()))
            {
                result = new TileRendered(image);
            }
        }
        catch (PdfException ex)
        {
            result = new TileFailed(request.Key, ex.Message);
        }

        if (result is not TileRendered)
        {
            image.Dispose();
        }

        if (result != null)
        {
            Finish(result);
        }
    }

    private void Finish(DocumentEvent result, bool isWork = true)
    {
        Action? notify;
        lock (_gate)
        {
            if (isWork && _current != null)
            {
                _wanted.Remove(_current); // finished in spite of an interruption
                _current = null;
            }

            _finished.Enqueue(result);
            if (_stopping)
            {
                DropFinished();
                return;
            }

            notify = _finished.Count == 1 ? _notify : null;
        }

        notify?.Invoke();
    }
}