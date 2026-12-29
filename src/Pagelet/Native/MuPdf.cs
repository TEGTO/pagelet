using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

// Only beside the exe: a DLL planted in the folder of an opened PDF must never load.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]

namespace Pagelet.Native;

internal enum MuPdfStatus
{
    Ok = 0,
    Error = 1,
    PasswordNeeded = 2,
    Cancelled = 3,
}

[Flags]
internal enum DocumentTraits
{
    None = 0,
    Repaired = 1,
    CanAnnotate = 2,
    CanSaveIncrementally = 4,
    HasLabels = 8,
}

[StructLayout(LayoutKind.Sequential)]
internal readonly record struct MuPdfView(int Page, float Scale, int Rotation, int Dark, int X, int Y, int Width, int Height);

[StructLayout(LayoutKind.Sequential)]
internal readonly record struct MuPdfLetter(int Code, float Left, float Top, float Right, float Bottom);

internal sealed class MuPdfHandle : SafeHandle
{
    public MuPdfHandle()
        : base(0, ownsHandle: true)
    {
    }

    public override bool IsInvalid => handle == 0;

    protected override bool ReleaseHandle()
    {
        MuPdf.Close(handle);
        return true;
    }
}

// Mirrors native/pagelet_mupdf.h.
internal static unsafe partial class MuPdf
{
    private const string Library = "pagelet_mupdf";

    [LibraryImport(Library, EntryPoint = "pgl_open")]
    public static partial MuPdfStatus Open([MarshalAs(UnmanagedType.LPWStr)] string path, [MarshalUsing(typeof(Utf8StringMarshaller))] string? password, out MuPdfHandle document);

    [LibraryImport(Library, EntryPoint = "pgl_close")]
    public static partial void Close(nint document);

    [LibraryImport(Library, EntryPoint = "pgl_last_error")]
    public static partial byte* LastError();

    [LibraryImport(Library, EntryPoint = "pgl_info")]
    public static partial MuPdfStatus Info(MuPdfHandle document, out int pageCount, out DocumentTraits flags);

    [LibraryImport(Library, EntryPoint = "pgl_page_sizes")]
    public static partial MuPdfStatus PageSizes(MuPdfHandle document, int first, int count, float* sizes);

    [LibraryImport(Library, EntryPoint = "pgl_page_label")]
    public static partial MuPdfStatus PageLabel(MuPdfHandle document, int page, byte* buffer, nuint capacity);

    [LibraryImport(Library, EntryPoint = "pgl_render")]
    public static partial MuPdfStatus Render(MuPdfHandle document, in MuPdfView view, uint* pixels);

    [LibraryImport(Library, EntryPoint = "pgl_cancel_render")]
    public static partial void CancelRender(MuPdfHandle document, int cancel);

    [LibraryImport(Library, EntryPoint = "pgl_page_letters")]
    public static partial MuPdfStatus PageLetters(MuPdfHandle document, int page, MuPdfLetter* letters, int capacity, out int count);

    [LibraryImport(Library, EntryPoint = "pgl_page_links")]
    public static partial MuPdfStatus PageLinks(MuPdfHandle document, int page, byte* buffer, nuint capacity, out nuint needed);

    [LibraryImport(Library, EntryPoint = "pgl_add_note", StringMarshalling = StringMarshalling.Utf8)]
    public static partial MuPdfStatus AddNote(MuPdfHandle document, int page, float x, float y, string text);

    [LibraryImport(Library, EntryPoint = "pgl_add_text_box", StringMarshalling = StringMarshalling.Utf8)]
    public static partial MuPdfStatus AddTextBox(MuPdfHandle document, int page, float x0, float y0, float x1, float y1, string text);

    [LibraryImport(Library, EntryPoint = "pgl_add_arrow")]
    public static partial MuPdfStatus AddArrow(MuPdfHandle document, int page, float x0, float y0, float x1, float y1);

    [LibraryImport(Library, EntryPoint = "pgl_add_highlight")]
    public static partial MuPdfStatus AddHighlight(MuPdfHandle document, int page, float x0, float y0, float x1, float y1);

    [LibraryImport(Library, EntryPoint = "pgl_annotation_count")]
    public static partial MuPdfStatus AnnotationCount(MuPdfHandle document, int page, out int count);

    [LibraryImport(Library, EntryPoint = "pgl_add_bookmark", StringMarshalling = StringMarshalling.Utf8)]
    public static partial MuPdfStatus AddBookmark(MuPdfHandle document, string group, string title, int page, float y);

    [LibraryImport(Library, EntryPoint = "pgl_contents")]
    public static partial MuPdfStatus Contents(MuPdfHandle document, byte* buffer, nuint capacity, out nuint needed);

    [LibraryImport(Library, EntryPoint = "pgl_free_pictures")]
    public static partial MuPdfStatus FreePictures(MuPdfHandle document);

    [LibraryImport(Library, EntryPoint = "pgl_append_changes", StringMarshalling = StringMarshalling.Utf8)]
    public static partial MuPdfStatus AppendChanges(MuPdfHandle document, string copyPath);
}