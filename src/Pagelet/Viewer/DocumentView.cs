using Pagelet.Annotations;
using Pagelet.Document;
using Pagelet.Native;
using Pagelet.Navigation;
using Pagelet.Selection;
using System.Drawing;
using System.Globalization;
using Windows.Win32.Graphics.Gdi;

namespace Pagelet.Viewer;

// One open document: its worker, scroll position and rendered tiles.
internal sealed class DocumentView : IDisposable
{
    private const int MaxTitle = 60;

    private static int _count;

    private readonly int _id = Interlocked.Increment(ref _count);
    private readonly DocumentWorker _worker;
    private readonly TileCache _cache;
    private readonly HashSet<int> _broken = [];
    private readonly History _history = new();
    private readonly Dictionary<int, int> _editions = [];
    private string[] _labels = [];
    private bool _contentsWanted;
    private bool _hasConsent;
    // Where to start, and where that led: page sizes are guesses at first, so it is done again once they are known.
    private DocumentState? _start;
    private Place _startedAt;

    public DocumentView(DocumentWorker worker, string path, TileCache cache)
    {
        (_worker, Path, _cache) = (worker, path, cache);
        Text = new TextLayer(worker, Viewport);
        Annotations = new AnnotationLayer(worker, Viewport);
    }

    public string Path { get; }

    public Viewport Viewport { get; } = new();

    public TextLayer Text { get; }

    public AnnotationLayer Annotations { get; }

    // One line for the reader, until they do something else.
    public string? Notice { get; set; }

    public bool IsSaving { get; private set; }

    // Set while a save waits for the reader to agree.
    public SaveRisk? Risk { get; private set; }

    // By their place in the document.
    public IReadOnlyList<Bookmark> Bookmarks { get; private set; } = [];

    public RowList BookmarkRows { get; } = new();

    public void DropNotice() => Notice = null;

    // Receives text that was copied and is ready for the clipboard.
    public Action<string>? Copied { get; init; }

    public string? Error { get; private set; }

    // Opened with a password, so asking for one again means it was wrong.
    public bool TriedPassword { get; init; }

    public bool NeedsPassword { get; private set; }

    // The file has new content that this view doesn't show.
    public bool IsOutdated { get; set; }

    // Null until it has been read.
    public ContentsTree? Contents { get; private set; }

    public RowList ContentsRows { get; } = new();

    public RowList ThumbnailRows { get; } = new();

    public RowList NoteRows { get; } = new();

    public NoteList NoteList { get; } = new();

    // The row in the contents the top of the screen belongs to.
    public int? CurrentSection
    {
        get
        {
            if (Contents == null || Viewport.IsEmpty)
            {
                return null;
            }

            // Where a jump to a section puts it. Turned pages have no top in the sense of the contents, so their last section counts.
            var (page, at) = Viewport.ToPage(new Point(0, Viewport.Layout.Margin));
            return Contents.RowAt(page, Viewport.Rotation == 0 ? at.Y : float.MaxValue);
        }
    }

    // Everything on screen is sharp.
    public bool IsSettled { get; private set; }

    public string PageText
    {
        get
        {
            if (Viewport.IsEmpty)
            {
                return string.Empty;
            }

            var number = string.Create(CultureInfo.InvariantCulture, $"{Viewport.CurrentPage + 1} / {Viewport.Layout.PageCount}");
            var label = _labels.ElementAtOrDefault(Viewport.CurrentPage);
            return string.IsNullOrEmpty(label) || label == (Viewport.CurrentPage + 1).ToString(CultureInfo.InvariantCulture) ? number : $"{label}  ({number})";
        }
    }

    public string LabelOf(int page) => _labels.ElementAtOrDefault(page) is { Length: > 0 } label ? label : (page + 1).ToString(CultureInfo.InvariantCulture);

    // Shows the place at once, or as soon as the document is open.
    public void Restore(DocumentState state)
    {
        _start = state;
        Viewport.Restore(state);
        _startedAt = Viewport.Place;
    }

    public void WantContents()
    {
        if (!_contentsWanted)
        {
            _contentsWanted = true;
            _worker.ReadContents();
        }
    }

    // A worker for what the file holds now, with the same password.
    public DocumentWorker Reopen() => _worker.Reopen();

    public void Save()
    {
        if (Annotations.CanSave && !IsSaving)
        {
            IsSaving = true;
            _worker.Save(_hasConsent);
        }
        else if (!IsSaving && Annotations.CanUndo)
        {
            Notice = "Your changes are kept on this computer, outside the PDF. Ctrl+Shift+S saves a copy with them.";
        }
    }

    // The window keeps working behind the question, and must not ask it again.
    public SaveRisk? TakeRisk()
    {
        var risk = Risk;
        Risk = null;
        return risk;
    }

    // The answer to that. Asked only once for each document.
    public void AnswerRisk(bool isAccepted)
    {
        IsSaving = false;
        if (isAccepted)
        {
            _hasConsent = true;
            Save();
        }
    }

    // After the reader chose the other place for changes.
    public void MoveChanges() => _worker.MoveChanges();

    public void SaveCopy(string path) => _worker.SaveCopy(path);

    // Marks what is selected, or else the top of the page on screen.
    public void ToggleBookmark()
    {
        if (Text.Selection is { IsEmpty: false } selection && Text.IsRead(selection.Start.Page))
        {
            var (page, text, span) = (selection.Start.Page, Text.TextOf(selection.Start.Page), selection.On(selection.Start.Page));
            var title = string.Join(' ', text.Copy(span).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            var top = text.Boxes(span).FirstOrDefault().Top;
            Annotations.ToggleBookmark(page, top, title.Length > MaxTitle ? title[..MaxTitle].TrimEnd() + "\u2026" : title);
            return;
        }

        var (first, at) = Viewport.ToPage(new Point(0, Viewport.Layout.Margin));
        var current = Viewport.CurrentPage;
        Annotations.ToggleBookmark(current, current == first && Viewport.Rotation == 0 ? Math.Max(0, at.Y) : 0, null);
    }

    // The first time it is looked at.
    public void Load() => _worker.Load();

    // Nobody looks at the document for now: only its tiles stay, as long as the cache has room.
    public void Rest()
    {
        _worker.Want([]);
        FreePictures();
    }

    public void FreePictures() => _worker.FreePictures();

    // All but those on screen and next to it.
    public void DropUnusedTiles() => _cache.DropUnused(k => k.Document == _id);

    // A page number, else one of the document's own page labels.
    public int? FindPage(string text)
    {
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
        {
            return Math.Clamp(number, 1, Math.Max(1, Viewport.Layout.PageCount)) - 1;
        }

        var index = Array.FindIndex(_labels, l => l.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase));
        return index < 0 ? null : index;
    }

    // Alt+Left returns from a jump, unlike from scrolling.
    public void Jump(Action<Viewport> move)
    {
        _history.Leave(Viewport.Place);
        move(Viewport);
    }

    public void Follow(PageLink link)
    {
        if (link.Page < Viewport.Layout.PageCount)
        {
            Jump(v => v.GoTo(link.Page, link.Target));
        }
    }

    public void Back() => Return(_history.Back(Viewport.Place));

    public void Forward() => Return(_history.Forward(Viewport.Place));

    public void Collect()
    {
        foreach (var finished in _worker.Collect())
        {
            switch (finished)
            {
                case PagesMeasured measured:
                    SetPages(measured.Sizes);
                    break;
                case ContentsRead read:
                    Contents = new ContentsTree(read.Entries);
                    break;
                case FileChanged:
                    IsOutdated = true;
                    if (Annotations.HasChanges)
                    {
                        Notice = "Another program has changed this file, so your annotations can't be saved into it.";
                    }

                    break;
                case LabelsRead read:
                    _labels = read.Labels;
                    break;
                case TileRendered rendered:
                    _cache.Add(rendered.Image);
                    break;
                case PageRead read:
                    Text.Add(read);
                    Annotations.Set(read.Page, read.Annotations);
                    break;
                case EditingForbidden forbidden:
                    Annotations.Obstacle = forbidden.Reason;
                    break;
                case PagesEdited edited:
                    ShowEdited(edited);
                    break;
                case EditFailed failed:
                    Annotations.ApplyFailure();
                    Notice = failed.Reason;
                    break;
                case SaveEnded ended:
                    IsSaving = false;
                    Notice = ended.Error;
                    if (ended.Error == null)
                    {
                        Annotations.ApplySave(ended.IsKept);
                    }

                    break;
                case SaveNeedsConsent needed:
                    Risk = needed.Risk;
                    break;
                case KeptChangesFound:
                    Annotations.ApplyKept();
                    break;
                case Noticed noticed:
                    Notice = noticed.Text;
                    break;
                case BookmarksRead read:
                    SetBookmarks(read.Bookmarks);
                    break;
                case AnnotationsRead read:
                    Annotations.Set(read.Page, read.Annotations);
                    break;
                case AnnotationsListed:
                    Annotations.CompleteList();
                    break;
                case PageSearched found:
                    Text.AddMatches(found);
                    break;
                case SearchEnded ended:
                    Text.Complete(ended.Query);
                    break;
                case TextCopied copied:
                    Copied?.Invoke(copied.Text);
                    break;
                case TileFailed failed:
                    _ = _broken.Add(failed.Key.Page);
                    break;
                case OpenFailed failed:
                    (Error, NeedsPassword) = (failed.Reason, failed.PasswordNeeded);
                    break;
                default:
                    break;
            }
        }
    }

    // Thumbnails are the missing ones among those beside the pages.
    public void Draw(DibSurface frame, Rectangle area, Palette palette, bool darkPages, TextPainter text, IReadOnlyList<TileRequest> thumbnails)
    {
        frame.Fill(area, palette.Canvas);
        var missing = new List<TileRequest>();
        var (first, last) = Viewport.VisiblePages;
        for (var page = first; page <= last; page++)
        {
            DrawPage(frame, area, page, darkPages, palette, text, missing);
        }

        Text.Draw(frame, area, darkPages);
        Text.DropFar(first, last);
        IsSettled = !Viewport.IsEmpty && missing.Count == 0 && thumbnails.Count == 0;
        var nearby = Nearby(area.Size, darkPages, missing);
        _cache.Trim();
        _worker.Want([.. missing, .. Text.Missing(first, last), .. thumbnails, .. nearby]);
    }

    // The largest size with the page's proportions that fits.
    public Size ThumbnailSize(int page, Size room)
    {
        var (size, scale) = (Viewport.PageSize(page), ThumbnailScale(page, room));
        return new Size(Math.Clamp((int)MathF.Round(size.Width * scale), 1, room.Width), Math.Clamp((int)MathF.Round(size.Height * scale), 1, room.Height));
    }

    public void DrawThumbnail(DibSurface frame, Rectangle clip, int page, Rectangle target, bool darkPages, List<TileRequest> missing)
    {
        frame.Fill(Rectangle.Intersect(target, clip), darkPages ? Palette.DarkPaper : Palette.LightPaper);
        var key = new TileKey(page, ThumbnailScale(page, target.Size), Viewport.Rotation, darkPages, 0, 0) { Document = _id, IsThumbnail = true, Edition = EditionOf(page) };
        var image = _cache.Find(key);
        if (image != null)
        {
            _cache.DropStandIns(key);
        }
        else if (!_broken.Contains(page))
        {
            missing.Add(new TileRequest(key, new Rectangle(Point.Empty, target.Size)));
            image = _cache.StandIns(key, new RectangleF(PointF.Empty, Viewport.PageSize(page))) is [var before, ..] ? before : null;
        }

        if (image != null)
        {
            frame.DrawImage(image.Pixels(), image.Bounds.Size, target, clip);
        }
    }

    public void Dispose()
    {
        _worker.Dispose();
        _cache.Forget(_id);
    }

    private int EditionOf(int page) => _editions.GetValueOrDefault(page);

    private void SetBookmarks(Bookmark[] bookmarks) => Bookmarks = [.. bookmarks.Where(b => b.Page >= 0 && !Viewport.IsEmpty && b.Page < Viewport.Layout.PageCount).OrderBy(b => b.Page).ThenBy(b => b.Y)];

    private void ShowEdited(PagesEdited edited)
    {
        Annotations.Apply(edited);
        SetBookmarks(edited.Bookmarks);
        foreach (var page in edited.Pages)
        {
            _editions[page.Page] = EditionOf(page.Page) + 1;
            if (Text.IsRead(page.Page))
            {
                Text.Add(page);
            }
        }

        // What is taken back should be seen to go.
        var (first, last) = Viewport.VisiblePages;
        if (edited is { IsUndo: true, Pages.Length: > 0 } && (edited.Pages[^1].Page < first || edited.Pages[0].Page > last))
        {
            Jump(v => v.GoTo(edited.Pages[0].Page));
        }
    }

    private float ThumbnailScale(int page, Size room)
    {
        var size = Viewport.PageSize(page);
        return Math.Min(room.Width / size.Width, room.Height / size.Height);
    }

    private void SetPages(SizeF[] sizes)
    {
        var isFirst = Viewport.IsEmpty;
        var hasMoved = !isFirst && Viewport.Place != _startedAt;
        Viewport.SetPages(sizes);
        if (_start != null && !hasMoved)
        {
            Restore(_start);
        }

        if (!isFirst)
        {
            _start = null;
        }
    }

    private void DrawPage(DibSurface frame, Rectangle area, int page, bool darkPages, Palette palette, TextPainter text, List<TileRequest> missing)
    {
        var bounds = Viewport.Bounds(page);
        var target = bounds with { X = bounds.X + area.X, Y = bounds.Y + area.Y };
        frame.Fill(Rectangle.Intersect(target, area), darkPages ? Palette.DarkPaper : Palette.LightPaper);
        if (_broken.Contains(page))
        {
            text.Draw(frame.Dc, "This page can't be shown", Rectangle.Intersect(target, area), palette.Muted, DRAW_TEXT_FORMAT.DT_CENTER);
            return;
        }

        var key = Key(page, darkPages);
        var visible = Rectangle.Intersect(new Rectangle(new Point(-bounds.X, -bounds.Y), area.Size), new Rectangle(Point.Empty, bounds.Size));
        var tiles = TileGrid.Covering(key, bounds.Size, visible).ToList();
        var ready = tiles.ConvertAll(t => _cache.Find(t.Key));
        if (ready.Contains(null))
        {
            missing.AddRange(tiles.Where((_, i) => ready[i] == null));
            foreach (var image in _cache.StandIns(key, new RectangleF(visible.X / key.Scale, visible.Y / key.Scale, visible.Width / key.Scale, visible.Height / key.Scale)))
            {
                var ratio = key.Scale / image.Key.Scale;
                var from = image.Bounds;
                frame.DrawImage(image.Pixels(), from.Size, Rectangle.FromLTRB(
                    target.X + (int)MathF.Round(from.Left * ratio), target.Y + (int)MathF.Round(from.Top * ratio),
                    target.X + (int)MathF.Round(from.Right * ratio), target.Y + (int)MathF.Round(from.Bottom * ratio)), Rectangle.Intersect(area, target));
            }
        }
        else
        {
            _cache.DropStandIns(key);
            Annotations.ShowDone(page);
        }

        foreach (var image in ready.OfType<TileImage>())
        {
            var place = image.Bounds;
            place.Offset(target.Location);
            frame.DrawImage(image.Pixels(), image.Bounds.Size, place, area);
        }

        if (Bookmarks.Any(b => b.Page == page))
        {
            DrawRibbon(frame, area, target, palette.Accent, text.LineHeight);
        }
    }

    // Hangs from the top edge near the right corner, with a notch at its end.
    private static void DrawRibbon(DibSurface frame, Rectangle area, Rectangle page, uint color, int width)
    {
        width = Math.Min(width, page.Width / 4) & ~1;
        var (left, notch) = (page.Right - (2 * width), width / 2);
        frame.Fill(Rectangle.Intersect(new Rectangle(left, page.Top, width, width), area), color);
        for (var i = 0; i < notch; i++)
        {
            frame.Fill(Rectangle.Intersect(new Rectangle(left, page.Top + width + i, notch - i, 1), area), color);
            frame.Fill(Rectangle.Intersect(new Rectangle(left + notch + i, page.Top + width + i, notch - i, 1), area), color);
        }
    }

    // Half a screen further down (or the whole next page), then up, so ordinary scrolling never meets a blank page.
    private List<TileRequest> Nearby(Size view, bool darkPages, List<TileRequest> missing)
    {
        var nearby = new List<TileRequest>();
        if (Viewport.IsEmpty)
        {
            return nearby;
        }

        var room = _cache.Limit - _cache.BytesInUse - missing.Sum(t => t.Bytes);
        var ahead = Viewport.IsContinuous ? view.Height / 2 : view.Height;
        foreach (var strip in (ReadOnlySpan<Rectangle>)[new(0, view.Height, view.Width, ahead), new(0, -ahead, view.Width, ahead)])
        {
            var top = Viewport.Y + strip.Top;
            var last = Viewport.Layout.LastPageAt(top + ahead - 1);
            for (var page = Viewport.Layout.PageAt(top); page <= last && !_broken.Contains(page); page++)
            {
                var bounds = Viewport.Bounds(page);
                foreach (var tile in TileGrid.Covering(Key(page, darkPages), bounds.Size, strip with { X = -bounds.X, Y = strip.Y - bounds.Y }))
                {
                    if (tile.Bytes <= room && _cache.Find(tile.Key) == null && !missing.Contains(tile) && !nearby.Contains(tile))
                    {
                        nearby.Add(tile);
                        room -= tile.Bytes;
                    }
                }
            }
        }

        return nearby;
    }

    private void Return(Place? place)
    {
        if (place != null)
        {
            Viewport.GoTo(place.Value);
        }
    }

    private TileKey Key(int page, bool darkPages) => new(page, Viewport.Layout[page].Scale, Viewport.Rotation, darkPages, 0, 0) { Document = _id, Edition = EditionOf(page) };
}