using System.Drawing;
using Pagelet.Viewer;

namespace Pagelet.Document;

// The one thread that touches a document. The window tells it which tiles it wants and collects what is finished.
internal sealed class DocumentWorker : IDisposable
{
    private const int MeasuredAtOnce = 256;
    // MuPDF recurses into nested objects.
    private const int StackBytes = 4 << 20;

    private readonly string _path;
    private readonly object _gate = new();
    private readonly Queue<DocumentEvent> _finished = [];
    private List<TileRequest> _wanted = [];
    private TileRequest? _rendering;
    private PdfDocument? _document;
    private Action? _notify;
    private bool _stopping;

    public DocumentWorker(string path)
    {
        _path = path;
        new Thread(Run, StackBytes) { IsBackground = true, Name = "Document" }.Start();
    }

    public bool IsRendering
    {
        get
        {
            lock (_gate)
            {
                return _rendering != null;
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

    // Replaces earlier wishes, most important first. A render nobody wants any more is interrupted.
    public void Want(IEnumerable<TileRequest> tiles)
    {
        lock (_gate)
        {
            var ready = _finished.OfType<TileRendered>().Select(e => e.Image.Key).ToHashSet();
            _wanted = [.. tiles.Where(t => !ready.Contains(t.Key))];
            if (_rendering is { } current && _wanted.RemoveAll(t => t.Key == current.Key) == 0)
            {
                _document?.CancelRender();
            }

            Monitor.Pulse(_gate);
        }
    }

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

    private void Run()
    {
        try
        {
            using var document = PdfDocument.Open(_path);
            var sizes = new SizeF[document.PageCount];
            document.ReadPageSizes(0, sizes.AsSpan(0, 1));
            Array.Fill(sizes, sizes[0]);
            lock (_gate)
            {
                _document = document;
            }

            Finish(new PagesMeasured([.. sizes]));
            Serve(document, sizes);
        }
        catch (PdfException ex)
        {
            Finish(new OpenFailed(ex.Message));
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

    // Tiles come first; reading the remaining sizes and labels fills the gaps between them.
    private void Serve(PdfDocument document, SizeF[] sizes)
    {
        var measured = 1;
        var labelled = !document.HasPageLabels;
        while (true)
        {
            var busy = measured < sizes.Length || !labelled;
            if (!Next(wait: !busy, out var request))
            {
                return;
            }

            if (request is { } tile)
            {
                Render(document, tile);
            }
            else if (measured < sizes.Length)
            {
                var count = Math.Min(MeasuredAtOnce, sizes.Length - measured);
                document.ReadPageSizes(measured, sizes.AsSpan(measured, count));
                measured += count;
                if (measured == sizes.Length)
                {
                    Finish(new PagesMeasured(sizes));
                }
            }
            else if (!labelled)
            {
                labelled = true;
                Finish(new LabelsRead([.. Enumerable.Range(0, document.PageCount).Select(document.PageLabel)]));
            }
        }
    }

    private bool Next(bool wait, out TileRequest? request)
    {
        lock (_gate)
        {
            while (wait && !_stopping && _wanted.Count == 0)
            {
                Monitor.Wait(_gate);
            }

            request = null;
            if (!_stopping && _wanted.Count > 0)
            {
                _document!.AllowRender(); // under the lock, so a cancel can only come after it
                request = _rendering = _wanted[0];
                _wanted.RemoveAt(0);
            }

            return !_stopping;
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

        Finish(result);
    }

    private void Finish(DocumentEvent? result)
    {
        Action? notify;
        lock (_gate)
        {
            _rendering = null;
            if (result == null)
            {
                return;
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