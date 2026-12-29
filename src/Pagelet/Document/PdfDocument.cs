using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Pagelet.Native;
using Pagelet.Navigation;
using Pagelet.Selection;

namespace Pagelet.Document;

// Area is in pixels from the top left of the scaled and rotated page.
internal readonly record struct PageView(int Page, float Scale, int Rotation, bool Dark, Rectangle Area);

// An open PDF. MuPDF allows one thread at a time per document, so callers must not share an instance across threads.
internal sealed unsafe class PdfDocument : IDisposable
{
    public const string BookmarkGroup = "My bookmarks";

    private delegate MuPdfStatus TextReader(byte* buffer, nuint capacity, out nuint needed);

    private readonly MuPdfHandle _handle;
    private readonly DocumentTraits _traits;
    private MuPdfLetter[] _letters = new MuPdfLetter[4096];

    private PdfDocument(string path, MuPdfHandle handle)
    {
        Path = path;
        _handle = handle;
        Check(MuPdf.Info(handle, out var pageCount, out _traits));
        PageCount = pageCount;
    }

    public string Path { get; }

    public int PageCount { get; }

    public bool CanAnnotate => _traits.HasFlag(DocumentTraits.CanAnnotate);

    public bool CanSaveIncrementally => _traits.HasFlag(DocumentTraits.CanSaveIncrementally);

    public bool HasPageLabels => _traits.HasFlag(DocumentTraits.HasLabels);

    public static PdfDocument Open(string path, string? password = null)
    {
        Check(MuPdf.Open(path, password, out var handle));
        try
        {
            return new PdfDocument(path, handle);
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

    public void AddNote(int page, PointF position, string text) => Check(MuPdf.AddNote(_handle, page, position.X, position.Y, text));

    public void AddTextBox(int page, RectangleF box, string text) =>
        Check(MuPdf.AddTextBox(_handle, page, box.Left, box.Top, box.Right, box.Bottom, text));

    public void AddArrow(int page, PointF from, PointF to) => Check(MuPdf.AddArrow(_handle, page, from.X, from.Y, to.X, to.Y));

    public void AddHighlight(int page, RectangleF box) => Check(MuPdf.AddHighlight(_handle, page, box.Left, box.Top, box.Right, box.Bottom));

    public int AnnotationCount(int page)
    {
        Check(MuPdf.AnnotationCount(_handle, page, out var count));
        return count;
    }

    public void AddBookmark(string title, int page, float y) => Check(MuPdf.AddBookmark(_handle, BookmarkGroup, title, page, y));

    // The file must be a byte-for-byte copy of the one this document was opened from.
    public void AppendChangesTo(string copyPath) => Check(MuPdf.AppendChanges(_handle, copyPath));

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