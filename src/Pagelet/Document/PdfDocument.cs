using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using Pagelet.Native;

namespace Pagelet.Document;

// An open PDF. MuPDF allows one thread at a time per document, so callers must not share an instance across threads.
internal sealed unsafe class PdfDocument : IDisposable
{
    public const string BookmarkGroup = "My bookmarks";

    private delegate MuPdfStatus TextReader(byte* buffer, nuint capacity, out nuint needed);

    private readonly MuPdfHandle _handle;
    private readonly DocumentTraits _traits;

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

    // In points (1/72 inch), unrotated.
    public SizeF PageSize(int page)
    {
        Check(MuPdf.PageSize(_handle, page, out var width, out var height));
        return new SizeF(width, height);
    }

    // Fills the target with the page's top-left corner; pixels are 0xAARRGGBB, rows top down.
    public void Render(int page, float scale, int rotation, Span<uint> target, Size size)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(target.Length, size.Width * size.Height);
        fixed (uint* pixels = target)
        {
            Check(MuPdf.Render(_handle, page, scale, rotation, pixels, size.Width, size.Height));
        }
    }

    public string PageText(int page) =>
        ReadText((buffer, capacity, out needed) => MuPdf.PageText(_handle, page, buffer, capacity, out needed));

    // One line per entry, indented by a tab per level.
    public string Contents() =>
        ReadText((buffer, capacity, out needed) => MuPdf.Contents(_handle, buffer, capacity, out needed));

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