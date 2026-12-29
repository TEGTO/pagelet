using System.Drawing;
using System.Text;
using Pagelet.Annotations;
using Pagelet.Navigation;
using Pagelet.Saving;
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
        Annotations,
        Search,
        FreePictures,
    }

    private readonly string _path;
    private readonly string? _password;
    private readonly object _gate = new();
    private readonly Queue<DocumentEvent> _finished = [];
    private readonly IEnumerator<bool>?[] _jobs = new IEnumerator<bool>?[Enum.GetValues<Job>().Length];
    // Changes to the document come before everything else, in order, and none is ever dropped or interrupted.
    private readonly Queue<Action<PdfDocument>> _edits = [];
    private readonly Dictionary<int, string> _searchTexts = [];
    private int _searchLetters;
    private List<WorkRequest> _wanted = [];
    private WorkRequest? _current;
    private IEnumerator<bool>? _currentJob;
    private bool _interrupted;
    private PdfDocument? _document;
    private FileWatch? _watch;
    private Action? _notify;
    private bool _stopping;

    public DocumentWorker(string path, string? password = null)
    {
        (_path, _password) = (path, password);
        new Thread(Run, StackBytes) { IsBackground = true, Name = "Document" }.Start();
    }

    // A worker for what the file holds now.
    public DocumentWorker Reopen() => new(_path, _password);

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

    // Answers with AnnotationsRead for each page and then AnnotationsListed.
    public void ListAnnotations() => Start(Job.Annotations, FindAnnotations());

    // Answers with PagesEdited or EditFailed. The pages are those the change may touch.
    public void Edit(int firstPage, int lastPage, Action<PdfDocument> change) => Enqueue(document => TryEdit(() =>
    {
        document.Edit(firstPage, lastPage, () => change(document));
        FinishEdit(document, (firstPage, lastPage), isUndo: false);
    }));

    // Answers like an edit.
    public void Undo(bool redo) => Enqueue(document => TryEdit(() => FinishEdit(document, document.Undo(redo), isUndo: true)));

    // Marks the selected text. Answers like an edit.
    public void Mark(AnnotationKind kind, TextSelection selection, uint color, string text)
    {
        Edit(selection.Start.Page, selection.End.Page, document =>
        {
            for (var page = selection.Start.Page; page <= selection.End.Page; page++)
            {
                PointF[] corners = [.. ReadText(document, page)!.Boxes(selection.On(page)).SelectMany(b => new[] { b.Location, new PointF(b.Right, b.Bottom) })];
                if (corners.Length > 0)
                {
                    document.Add(new NewAnnotation(kind, page, corners, color, Text: text));
                }
            }
        });
    }

    // Answers with SaveEnded. The document stays open, now with the saved file under it.
    public void Save() => Enqueue(SaveAndReopen);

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

    private void Enqueue(Action<PdfDocument> edit)
    {
        lock (_gate)
        {
            _edits.Enqueue(edit);
            if (_current != null || _currentJob != null)
            {
                _interrupted = true;
                _document?.CancelRender();
            }

            Monitor.Pulse(_gate);
        }
    }

    private void Run()
    {
        try
        {
            // Before opening, or a change made in between would go unnoticed.
            using var watch = new FileWatch(_path, () => Finish(new FileChanged(), isWork: false));
            _watch = watch;
            var document = PdfDocument.Open(_path, _password);
            lock (_gate)
            {
                _document = document;
            }

            var sizes = new SizeF[document.PageCount];
            document.ReadPageSizes(0, sizes.AsSpan(0, 1));
            Array.Fill(sizes, sizes[0]);
            lock (_gate)
            {
                _jobs[(int)Job.Measure] = Measure(sizes);
            }

            Finish(new PagesMeasured([.. sizes]));
            if (Obstacle(document) is { } reason)
            {
                Finish(new EditingForbidden(reason));
            }

            while (Next() is { } work)
            {
                work(_document!);
            }
        }
        catch (PdfException ex)
        {
            Finish(new OpenFailed(ex.Message, ex.PasswordNeeded));
        }
        finally
        {
            Replace(null);
        }
    }

    // Under the lock: Want and Dispose must not cancel a render in a closed document.
    private void Replace(PdfDocument? document)
    {
        lock (_gate)
        {
            _document?.Dispose();
            _document = document;
        }
    }

    private string? Obstacle(PdfDocument document)
    {
        if (!document.CanAnnotate)
        {
            return "The author of this PDF doesn't allow annotations.";
        }

        if (!document.CanSaveIncrementally)
        {
            return "This PDF is damaged, so annotations can't be saved into it.";
        }

        return File.Exists(_path) && File.GetAttributes(_path).HasFlag(FileAttributes.ReadOnly) ? "This file is read-only, so annotations can't be saved into it." : null;
    }

    private Action<PdfDocument>? Next()
    {
        lock (_gate)
        {
            (_current, _currentJob, _interrupted) = (null, null, false);
            while (!_stopping && _edits.Count == 0 && _wanted.Count == 0 && Array.TrueForAll(_jobs, j => j == null))
            {
                Monitor.Wait(_gate);
            }

            if (_stopping)
            {
                return null;
            }

            _document!.AllowRender(); // under the lock, so a cancel can only come after it
            if (_edits.TryDequeue(out var edit))
            {
                return edit;
            }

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

    private IEnumerator<bool> Measure(SizeF[] sizes)
    {
        for (var measured = 1; measured < sizes.Length; measured += MeasuredAtOnce)
        {
            _document!.ReadPageSizes(measured, sizes.AsSpan(measured, Math.Min(MeasuredAtOnce, sizes.Length - measured)));
            yield return true;
        }

        if (sizes.Length > 1)
        {
            Finish(new PagesMeasured(sizes));
        }

        if (_document!.HasPageLabels)
        {
            Finish(new LabelsRead([.. Enumerable.Range(0, sizes.Length).Select(_document.PageLabel)]));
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

    private IEnumerator<bool> FindAnnotations()
    {
        var count = _document!.PageCount;
        for (var page = 0; page < count; page++)
        {
            var annotations = ReadAnnotations(_document, page);
            if (annotations.Length > 0)
            {
                Finish(new AnnotationsRead(page, annotations));
            }

            yield return true;
        }

        Finish(new AnnotationsListed());
    }

    private void TryEdit(Action edit)
    {
        try
        {
            edit();
        }
        catch (PdfException ex)
        {
            Finish(new EditFailed($"That didn't work: {ex.Message}"));
        }
    }

    private void FinishEdit(PdfDocument document, (int First, int Last)? changed, bool isUndo)
    {
        var pages = new List<PageRead>();
        if (changed is var (first, last))
        {
            for (var page = first; page <= last; page++)
            {
                if (_searchTexts.Remove(page, out var letters))
                {
                    _searchLetters -= letters.Length;
                }

                pages.Add(Read(document, page)!);
            }
        }

        var (canUndo, canRedo) = document.EditState;
        Finish(new PagesEdited([.. pages], canUndo, canRedo, isUndo));
    }

    private void SaveAndReopen(PdfDocument document)
    {
        string? error = null;
        try
        {
            PdfSaver.Save(document, _password);
            _watch!.Accept();
            Replace(PdfDocument.Open(_path, _password));
        }
        catch (PdfException ex)
        {
            error = ex.Message;
        }
        catch (IOException)
        {
            error = "The file can't be written. It may be open in another program, or the disk may be full.";
        }
        catch (UnauthorizedAccessException)
        {
            error = "Windows doesn't allow writing to this file or its folder.";
        }

        Finish(new SaveEnded(error == null ? null : $"Not saved. {error}"));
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
        if (Read(document, page) is { } read)
        {
            Finish(read);
        }
    }

    // Null when interrupted.
    private static PageRead? Read(PdfDocument document, int page)
    {
        if (ReadText(document, page) is not { } text)
        {
            return null;
        }

        PageLink[] links = [];
        try
        {
            links = document.ReadPageLinks(page);
        }
        catch (PdfException)
        {
            // The text is still of use.
        }

        return new PageRead(page, text, links, ReadAnnotations(document, page));
    }

    private static Annotation[] ReadAnnotations(PdfDocument document, int page)
    {
        try
        {
            return document.ReadAnnotations(page);
        }
        catch (PdfException)
        {
            return [];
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