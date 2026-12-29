using Pagelet.Annotations;
using Pagelet.Native;
using Pagelet.Navigation;
using Pagelet.Selection;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace Pagelet.Document;

// Area is in pixels from the top left of the scaled and rotated page.
internal readonly record struct PageView(int Page, float Scale, int Rotation, bool Dark, Rectangle Area);

// An open PDF. MuPDF allows one thread at a time per document, so callers must not share an instance across threads.
internal sealed unsafe class PdfDocument : IDisposable
{
    public const string BookmarkGroup = "My bookmarks";

    private const char LineBreak = '\u001F';
    private const char AuthorEnd = '\u001E';

    private delegate MuPdfStatus TextReader(byte* buffer, nuint capacity, out nuint needed);

    private readonly MuPdfHandle _handle;
    private readonly DocumentTraits _traits;
    private MuPdfLetter[] _letters = new MuPdfLetter[4096];

    private PdfDocument(string path, FileStamp? stamp, MuPdfHandle handle)
    {
        (Path, Stamp) = (path, stamp);
        _handle = handle;
        Check(MuPdf.Info(handle, out var pageCount, out _traits));
        PageCount = pageCount;
    }

    public string Path { get; }

    // Of the content this document was opened with.
    public FileStamp? Stamp { get; }

    public int PageCount { get; }

    public bool CanAnnotate => _traits.HasFlag(DocumentTraits.CanAnnotate);

    public bool CanSaveIncrementally => _traits.HasFlag(DocumentTraits.CanSaveIncrementally);

    public bool HasPageLabels => _traits.HasFlag(DocumentTraits.HasLabels);

    // Somebody vouched for the content with a signature.
    public bool IsSigned
    {
        get
        {
            Check(MuPdf.IsSigned(_handle, out var isSigned));
            return isSigned != 0;
        }
    }

    // The changes are those ReadChanges returned for the same content.
    public static PdfDocument Open(string path, string? password = null, ReadOnlySpan<byte> changes = default)
    {
        var stamp = FileStamp.Of(path);
        MuPdfHandle handle;
        fixed (byte* start = changes)
        {
            Check(MuPdf.Open(path, password, start, (nuint)changes.Length, out handle));
        }

        try
        {
            return new PdfDocument(path, stamp, handle);
        }
        catch (PdfException)
        {
            handle.Dispose();
            throw;
        }
    }

    // In points (1/72 inch), unrotated, starting at the given page.
    public void ReadPageSizes(int first, Span<SizeF> sizes)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(first + sizes.Length, PageCount);
        fixed (SizeF* target = sizes)
        {
            Check(MuPdf.PageSizes(_handle, first, sizes.Length, (float*)target));
        }
    }

    public string PageLabel(int page)
    {
        const int Capacity = 64;
        var buffer = stackalloc byte[Capacity];
        Check(MuPdf.PageLabel(_handle, page, buffer, Capacity));
        return Marshal.PtrToStringUTF8((nint)buffer)!;
    }

    // Fills the target with 0xAARRGGBB pixels, rows top down. False when CancelRender interrupted it.
    public bool Render(PageView view, Span<uint> target)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(target.Length, view.Area.Width * view.Area.Height);
        var native = new MuPdfView(view.Page, view.Scale, view.Rotation, view.Dark ? 1 : 0, view.Area.X, view.Area.Y, view.Area.Width, view.Area.Height);
        fixed (uint* pixels = target)
        {
            var status = MuPdf.Render(_handle, in native, pixels);
            if (status != MuPdfStatus.Cancelled)
            {
                Check(status);
            }

            return status == MuPdfStatus.Ok;
        }
    }

    // The two members another thread may call. A cancel stays in force, for later renders too, until they are allowed again.
    public void CancelRender() => MuPdf.CancelRender(_handle, 1);

    public void AllowRender() => MuPdf.CancelRender(_handle, 0);

    // Null when CancelRender interrupted it.
    public PageText? ReadPageText(int page)
    {
        int count;
        while (true)
        {
            fixed (MuPdfLetter* start = _letters)
            {
                var status = MuPdf.PageLetters(_handle, page, start, _letters.Length, out count);
                if (status == MuPdfStatus.Cancelled)
                {
                    return null;
                }

                Check(status);
            }

            if (count <= _letters.Length)
            {
                break;
            }

            _letters = new MuPdfLetter[count];
        }

        var text = new StringBuilder(count);
        var boxes = new List<RectangleF>(count);
        foreach (var letter in _letters.AsSpan(0, count))
        {
            // Broken fonts can map a glyph to anything, including half a surrogate pair.
            var length = text.Length;
            _ = Rune.IsValid(letter.Code) ? text.Append(new Rune(letter.Code)) : text.Append('\uFFFD');
            for (; length < text.Length; length++)
            {
                boxes.Add(RectangleF.FromLTRB(letter.Left, letter.Top, letter.Right, letter.Bottom));
            }
        }

        return new PageText(text.ToString(), [.. boxes]);
    }

    public PageLink[] ReadPageLinks(int page) =>
        [.. ReadText((buffer, capacity, out needed) => MuPdf.PageLinks(_handle, page, buffer, capacity, out needed))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(ParseLink)];

    private static PageLink ParseLink(string line)
    {
        var fields = line.Split(' ', 8);
        var target = int.Parse(fields[4], CultureInfo.InvariantCulture);
        return new PageLink(RectangleF.FromLTRB(Number(0), Number(1), Number(2), Number(3)), target, new PointF(Number(5), Number(6)), target < 0 ? fields[7] : null);

        float Number(int index) => float.Parse(fields[index], CultureInfo.InvariantCulture);
    }

    // Parents before their children.
    public ContentsEntry[] ReadContents() =>
        [.. ReadText((buffer, capacity, out needed) => MuPdf.Contents(_handle, buffer, capacity, out needed))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(ParseEntry)];

    private static ContentsEntry ParseEntry(string line)
    {
        var fields = line.Split(' ', 6);
        return new ContentsEntry(int.Parse(fields[0], CultureInfo.InvariantCulture), fields[5], int.Parse(fields[2], CultureInfo.InvariantCulture),
            new PointF(float.Parse(fields[3], CultureInfo.InvariantCulture), float.Parse(fields[4], CultureInfo.InvariantCulture)), fields[1] == "1");
    }

    // Decoded pictures and parsed pages; both are read again when needed.
    public void FreePictures() => Check(MuPdf.FreePictures(_handle));

    // The topmost last.
    public Annotation[] ReadAnnotations(int page) =>
        [.. ReadText((buffer, capacity, out needed) => MuPdf.Annotations(_handle, page, buffer, capacity, out needed))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => ParseAnnotation(page, line))];

    private static Annotation ParseAnnotation(int page, string line)
    {
        var rest = line.AsSpan();
        int id = (int)Next(ref rest), kind = (int)Next(ref rest), color = (int)Next(ref rest);
        var width = (float)Next(ref rest);
        var area = RectangleF.FromLTRB((float)Next(ref rest), (float)Next(ref rest), (float)Next(ref rest), (float)Next(ref rest));
        var lines = new PointF[(int)Next(ref rest)][];
        for (var i = 0; i < lines.Length; i++)
        {
            lines[i] = new PointF[(int)Next(ref rest)];
            for (var k = 0; k < lines[i].Length; k++)
            {
                lines[i][k] = new PointF((float)Next(ref rest), (float)Next(ref rest));
            }
        }

        var split = rest.IndexOf(AuthorEnd);
        return new Annotation(id, page, (AnnotationKind)kind, area, 0xFF000000 | (uint)color, width, lines, Text(rest[(split + 1)..]), Text(rest[..split]).Trim());

        static string Text(ReadOnlySpan<char> sent) => sent.ToString().Replace(LineBreak, '\n');

        static double Next(ref ReadOnlySpan<char> rest)
        {
            var end = rest.IndexOf(' ');
            var number = double.Parse(rest[..end], CultureInfo.InvariantCulture);
            rest = rest[(end + 1)..];
            return number;
        }
    }

    // Everything the action changes on these pages is undone together. If it fails, nothing is changed.
    public void Edit(int firstPage, int lastPage, Action change)
    {
        Check(MuPdf.BeginEdit(_handle, firstPage, lastPage));
        var done = false;
        try
        {
            change();
            done = true;
        }
        finally
        {
            var status = MuPdf.EndEdit(_handle, done ? 1 : 0);
            if (done)
            {
                Check(status);
            }
        }
    }

    // The members that change annotations belong inside Edit.
    public void Add(NewAnnotation annotation)
    {
        var values = new MuPdfAnnotation((int)annotation.Kind, (int)(annotation.Color & 0xFFFFFF), annotation.Width, annotation.Points.Length);
        fixed (PointF* points = annotation.Points)
        {
            Check(MuPdf.AddAnnotation(_handle, annotation.Page, in values, (float*)points, annotation.Text, annotation.Author.Length > 0 ? annotation.Author : Account.Name));
        }
    }

    // Null leaves a value as it is. The area is what Grip.Box gives.
    public void Change(Annotation annotation, uint? color = null, string? text = null, RectangleF? area = null, float? width = null)
    {
        var box = area ?? default;
        var corners = stackalloc float[] { box.Left, box.Top, box.Right, box.Bottom };
        Check(MuPdf.ChangeAnnotation(_handle, annotation.Page, annotation.Id, color is { } value ? (int)(value & 0xFFFFFF) : -1, width ?? 0, text, area == null ? null : corners));
    }

    public void Move(Annotation annotation, SizeF distance) => Check(MuPdf.MoveAnnotation(_handle, annotation.Page, annotation.Id, distance.Width, distance.Height));

    public void Delete(Annotation annotation) => Check(MuPdf.DeleteAnnotation(_handle, annotation.Page, annotation.Id));

    // Nothing to undo also means nothing to save.
    public (bool CanUndo, bool CanRedo) EditState
    {
        get
        {
            Check(MuPdf.EditState(_handle, out var canUndo, out var canRedo));
            return (canUndo != 0, canRedo != 0);
        }
    }

    // Returns the pages that changed, or null when there was nothing to do.
    public (int First, int Last)? Undo(bool redo)
    {
        Check(MuPdf.Undo(_handle, redo ? 1 : 0, out var first, out var last));
        return first < 0 ? null : (first, last);
    }

    public void AddBookmark(string title, int page, float y) => Check(MuPdf.AddBookmark(_handle, BookmarkGroup, title, page, y));

    // Last added last.
    public Bookmark[] ReadBookmarks() =>
        [.. ReadText((buffer, capacity, out needed) => MuPdf.Bookmarks(_handle, BookmarkGroup, buffer, capacity, out needed))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(ParseBookmark)];

    private static Bookmark ParseBookmark(string line)
    {
        var fields = line.Split(' ', 4);
        return new Bookmark(int.Parse(fields[0], CultureInfo.InvariantCulture), fields[3], int.Parse(fields[1], CultureInfo.InvariantCulture), float.Parse(fields[2], CultureInfo.InvariantCulture));
    }

    public void RenameBookmark(int id, string title) => Check(MuPdf.RenameBookmark(_handle, BookmarkGroup, id, title));

    public void DeleteBookmark(int id) => Check(MuPdf.DeleteBookmark(_handle, BookmarkGroup, id));

    // What belongs after the original bytes to have all changes, including those the document was opened with.
    // Only for a document that can be saved incrementally.
    public byte[] ReadChanges()
    {
        Check(MuPdf.Changes(_handle, out var changes, out var size));
        return new Span<byte>(changes, (int)size).ToArray();
    }

    // The bytes the document was opened from, even if the file is gone.
    public void WriteOriginal(string path) => Check(MuPdf.WriteOriginal(_handle, path));

    public void Rewrite(string path) => Check(MuPdf.Rewrite(_handle, path));

    public void Dispose() => _handle.Dispose();

    private static string ReadText(TextReader read)
    {
        Check(read(null, 0, out var needed));
        var buffer = new byte[(int)needed];
        fixed (byte* start = buffer)
        {
            Check(read(start, needed, out _));
        }

        return Encoding.UTF8.GetString(buffer, 0, buffer.Length - 1);
    }

    private static void Check(MuPdfStatus status)
    {
        switch (status)
        {
            case MuPdfStatus.Ok:
                return;
            case MuPdfStatus.PasswordNeeded:
                throw new PdfException("The document needs a password.", passwordNeeded: true);
            default:
                throw new PdfException(Marshal.PtrToStringUTF8((nint)MuPdf.LastError()) ?? "Unknown error.");
        }
    }
}