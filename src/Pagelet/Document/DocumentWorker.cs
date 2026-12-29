using Pagelet.Annotations;
using Pagelet.Navigation;
using Pagelet.Saving;
using Pagelet.Search;
using Pagelet.Selection;
using Pagelet.Viewer;
using System.Drawing;
using System.Globalization;
using System.Text;

namespace Pagelet.Document;

// The one thread that touches a document. The window tells it what it wants and collects what is finished.
internal sealed class DocumentWorker : IDisposable
{
    private const int MeasuredAtOnce = 256;
    // MuPDF recurses into nested objects.
    private const int StackBytes = 4 << 20;
    // Page texts kept while the search box is open, so each further letter typed doesn't read the document again.
    private const int MaxSearchLetters = 16 << 20;
    private const string Forbidden = "The author of this PDF doesn't allow annotations.";

    // Long jobs, most urgent first. They run in small steps, in the gaps between requests.
    private enum Job
    {
        Copy,
        Contents,
        Measure,
        Bookmarks,
        Annotations,
        Search,
        FreePictures,
    }

    private readonly string _path;
    private readonly string? _password;
    private readonly ChangeStore _store;
    // Where this document's changes are kept outside the PDF, if any are.
    private string? _keptIn;
    private bool _toldWhereKept;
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
    private bool _isLoaded;

    // With isDeferred the file is not touched before Load.
    public DocumentWorker(string path, ChangeStore store, string? password = null, bool isDeferred = false)
    {
        (_path, _store, _password) = (path, store, password);
        if (!isDeferred)
        {
            Load();
        }
    }

    // Only the window's thread calls this.
    public void Load()
    {
        if (!_isLoaded)
        {
            _isLoaded = true;
            new Thread(Run, StackBytes) { IsBackground = true, Name = "Document" }.Start();
        }
    }

    // A worker for what the file holds now.
    public DocumentWorker Reopen() => new(_path, _store, _password);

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

    // Takes back everything since the last save. Answers like an undo.
    public void Discard() => Enqueue(document => TryEdit(() =>
    {
        var changed = new SortedSet<int>();
        while (document.EditState.CanUndo)
        {
            if (document.Undo(redo: false) is var (first, last))
            {
                changed.UnionWith(Enumerable.Range(first, last - first + 1));
            }
        }

        FinishEdit(document, changed, isUndo: true);
    }));

    // Marks the selected text. Answers like an edit.
    public void Mark(AnnotationKind kind, TextSelection selection, uint color, string text, string author)
    {
        Edit(selection.Start.Page, selection.End.Page, document =>
        {
            for (var page = selection.Start.Page; page <= selection.End.Page; page++)
            {
                PageText? read;
                while ((read = ReadText(document, page)) == null)
                {
                    document.AllowRender(); // a new request interrupted the reading, but an edit is never left half done
                }

                PointF[] corners = [.. read.Boxes(selection.On(page)).SelectMany(b => new[] { b.Location, new PointF(b.Right, b.Bottom) })];
                if (corners.Length > 0)
                {
                    document.Add(new NewAnnotation(kind, page, corners, color, Text: text, Author: author));
                }
            }
        });
    }

    // Removes the bookmarks on the page or else adds one, named after the section when no title is given. Answers like an edit.
    public void ToggleBookmark(int page, float y, string? title) => Edit(page, page, document =>
    {
        var here = Array.FindAll(document.ReadBookmarks(), b => b.Page == page);
        foreach (var bookmark in here)
        {
            document.DeleteBookmark(bookmark.Id);
        }

        if (here.Length == 0)
        {
            document.AddBookmark(title ?? ContentsTree.SectionAt(ReadOwnContents(document), page, y)?.Title ?? $"Page {LabelOf(document, page)}", page, y);
        }
    });

    // Answers with SaveEnded, or with SaveNeedsConsent. The document stays open, now with the saved file under it.
    public void Save(bool hasConsent) => Enqueue(document => SaveAndReopen(document, hasConsent));

    // For when the store's IsPreferred changed. Answers like a save if changes are now kept outside the PDF, or with
    // KeptChangesFound if they may now go into it.
    public void MoveChanges() => Enqueue(document =>
    {
        if (!KeepsOutside(document))
        {
            if (File.Exists(_keptIn))
            {
                Finish(new KeptChangesFound());
            }
        }
        else if (_keptIn != null || document.ReadChanges().Length > 0)
        {
            Finish(new SaveEnded(Keep(document), IsKept: true));
        }
    });

    // Answers with Noticed. The document stays as it is.
    public void SaveCopy(string path) => Enqueue(document =>
        Finish(new Noticed(document.CanAnnotate ? Try(() => PdfSaver.SaveCopy(document, path, _password)) ?? $"Saved a copy as {Path.GetFileName(path)}." : Forbidden)));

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
            var document = OpenWithChanges();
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
                _jobs[(int)Job.Bookmarks] = FindBookmarks();
            }

            Finish(new PagesMeasured([.. sizes]));
            if (!document.CanAnnotate && !document.CanSaveIncrementally)
            {
                Finish(new EditingForbidden(Forbidden));
            }

            while (Next() is { } work)
            {
                work(_document);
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

    private PdfDocument OpenWithChanges()
    {
        if (_store.Find(_path) is not var (kept, changes))
        {
            return PdfDocument.Open(_path, _password);
        }

        try
        {
            var document = PdfDocument.Open(_path, _password, changes);
            // MuPDF would skip a broken end in silence.
            if (document.CanSaveIncrementally && changes.AsSpan().EndsWith("%%EOF\n"u8))
            {
                _keptIn = kept;
                if (!KeepsOutside(document))
                {
                    Finish(new KeptChangesFound());
                }

                return document;
            }

            document.Dispose();
        }
        catch (PdfException ex) when (!ex.PasswordNeeded)
        {
            // The PDF itself may still be fine.
        }

        // Moved away, or the next change would overwrite what might still be rescued.
        _ = Try(() => File.Move(kept, kept + ".unreadable", overwrite: true));
        Finish(new Noticed("The annotations Pagelet kept for this PDF can't be read."));
        return PdfDocument.Open(_path, _password);
    }

    private bool IsReadOnly => File.Exists(_path) && File.GetAttributes(_path).HasFlag(FileAttributes.ReadOnly);

    // Changes to a damaged PDF only make sense together with the repair.
    private bool KeepsOutside(PdfDocument document) => document.CanSaveIncrementally && (_store.IsPreferred || !document.CanAnnotate || IsReadOnly);

    // Returns what went wrong, or null.
    private string? Keep(PdfDocument document)
    {
        var error = Try(() =>
        {
            if (_keptIn == null)
            {
                var path = _store.PathFor(_path);
                if (FileStamp.Of(_path) != document.Stamp)
                {
                    throw new PdfException("Another program has changed or removed the file.");
                }

                _keptIn = path;
            }

            ChangeStore.Write(_keptIn, document.ReadChanges());
        });
        if (error == null && !_toldWhereKept && !_store.IsPreferred)
        {
            _toldWhereKept = true;
            Finish(new Noticed($"{(document.CanAnnotate ? "This file is read-only" : "This PDF doesn't allow annotations")}, so yours are kept on this computer, outside the PDF."));
        }

        return error;
    }

    private static string? Try(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (PdfException ex)
        {
            return $"Not saved. {ex.Message}";
        }
        catch (FileNotFoundException)
        {
            return "Not saved. The file is gone. Ctrl+Shift+S saves a copy.";
        }
        catch (IOException)
        {
            return "Not saved. The file can't be written. It may be open in another program, or the disk may be full.";
        }
        catch (UnauthorizedAccessException)
        {
            return "Not saved. Windows doesn't allow writing to this file or its folder. Ctrl+Shift+S saves a copy elsewhere.";
        }
    }

    private Action<PdfDocument>? Next()
    {
        lock (_gate)
        {
            (_current, _currentJob, _interrupted) = (null, null, false);
            while (!_stopping && _edits.Count == 0 && _wanted.Count == 0 && Array.TrueForAll(_jobs, j => j == null))
            {
                _ = Monitor.Wait(_gate);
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
            entries = ReadOwnContents(_document!);
        }
        catch (PdfException)
        {
            // Shown like a document without contents: its pages are still readable.
        }

        Finish(new ContentsRead(entries));
        yield break;
    }

    // Without the reader's bookmarks, which are stored among them.
    private static ContentsEntry[] ReadOwnContents(PdfDocument document)
    {
        var entries = document.ReadContents();
        var first = Array.FindIndex(entries, e => e.Level == 0 && e.Title == PdfDocument.BookmarkGroup);
        if (first < 0)
        {
            return entries;
        }

        var next = Array.FindIndex(entries, first + 1, e => e.Level == 0);
        return [.. entries[..first], .. next < 0 ? [] : entries[next..]];
    }

    private static string LabelOf(PdfDocument document, int page) =>
        document.HasPageLabels && document.PageLabel(page) is { Length: > 0 } label ? label : (page + 1).ToString(CultureInfo.InvariantCulture);

    private IEnumerator<bool> FindBookmarks()
    {
        Finish(new BookmarksRead(ReadBookmarks(_document!)));
        yield break;
    }

    private static Bookmark[] ReadBookmarks(PdfDocument document)
    {
        try
        {
            return document.ReadBookmarks();
        }
        catch (PdfException)
        {
            return []; // like contents that can't be read
        }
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

    private void FinishEdit(PdfDocument document, (int First, int Last)? changed, bool isUndo) =>
        FinishEdit(document, changed is var (first, last) ? Enumerable.Range(first, last - first + 1) : [], isUndo);

    private void FinishEdit(PdfDocument document, IEnumerable<int> changed, bool isUndo)
    {
        var pages = new List<PageRead>();
        foreach (var page in changed)
        {
            if (_searchTexts.Remove(page, out var letters))
            {
                _searchLetters -= letters.Length;
            }

            pages.Add(Read(document, page)!);
        }

        var (canUndo, canRedo) = document.EditState;
        var isKept = false;
        if (KeepsOutside(document))
        {
            var error = Keep(document);
            isKept = error == null;
            if (error != null)
            {
                Finish(new Noticed(error));
            }
        }

        Finish(new PagesEdited([.. pages], ReadBookmarks(document), canUndo, canRedo, isUndo, isKept));
    }

    private void SaveAndReopen(PdfDocument document, bool hasConsent)
    {
        if (KeepsOutside(document))
        {
            Finish(new SaveEnded(Keep(document), IsKept: true));
            return;
        }

        if (!hasConsent && FindRisk(document) is { } risk)
        {
            Finish(new SaveNeedsConsent(risk));
            return;
        }

        Finish(new SaveEnded(Try(() =>
        {
            PdfSaver.Save(document, _password);
            _watch!.Accept();
            if (_keptIn != null)
            {
                _ = Try(() => ChangeStore.Delete(_keptIn)); // a leftover only fits the PDF as it was
                _keptIn = null;
            }

            Replace(PdfDocument.Open(_path, _password));
        }), IsKept: false));
    }

    private static SaveRisk? FindRisk(PdfDocument document)
    {
        if (!document.CanSaveIncrementally)
        {
            return SaveRisk.Damaged;
        }

        return document.IsSigned ? SaveRisk.Signed : null;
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
            _ = copied.Append(copied.Length > 0 && part.Length > 0 ? "\r\n" : string.Empty).Append(part);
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
                _ = _wanted.Remove(_current); // finished in spite of an interruption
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