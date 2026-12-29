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

[StructLayout(LayoutKind.Sequential)]
internal readonly record struct MuPdfAnnotation(int Kind, int Color, float Width, int PointCount);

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
    public static partial MuPdfStatus Open([MarshalAs(UnmanagedType.LPWStr)] string path, [MarshalUsing(typeof(Utf8StringMarshaller))] string? password, byte* changes, nuint changesSize, out MuPdfHandle document);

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

    [LibraryImport(Library, EntryPoint = "pgl_annotations")]
    public static partial MuPdfStatus Annotations(MuPdfHandle document, int page, byte* buffer, nuint capacity, out nuint needed);

    [LibraryImport(Library, EntryPoint = "pgl_begin_edit")]
    public static partial MuPdfStatus BeginEdit(MuPdfHandle document, int firstPage, int lastPage);

    [LibraryImport(Library, EntryPoint = "pgl_end_edit")]
    public static partial MuPdfStatus EndEdit(MuPdfHandle document, int keep);

    [LibraryImport(Library, EntryPoint = "pgl_add_annotation", StringMarshalling = StringMarshalling.Utf8)]
    public static partial MuPdfStatus AddAnnotation(MuPdfHandle document, int page, in MuPdfAnnotation values, float* points, string text, string author);

    [LibraryImport(Library, EntryPoint = "pgl_change_annotation", StringMarshalling = StringMarshalling.Utf8)]
    public static partial MuPdfStatus ChangeAnnotation(MuPdfHandle document, int page, int id, int color, float width, string? text, float* area);

    [LibraryImport(Library, EntryPoint = "pgl_move_annotation")]
    public static partial MuPdfStatus MoveAnnotation(MuPdfHandle document, int page, int id, float x, float y);

    [LibraryImport(Library, EntryPoint = "pgl_delete_annotation")]
    public static partial MuPdfStatus DeleteAnnotation(MuPdfHandle document, int page, int id);

    [LibraryImport(Library, EntryPoint = "pgl_edit_state")]
    public static partial MuPdfStatus EditState(MuPdfHandle document, out int canUndo, out int canRedo);

    [LibraryImport(Library, EntryPoint = "pgl_undo")]
    public static partial MuPdfStatus Undo(MuPdfHandle document, int redo, out int firstPage, out int lastPage);

    [LibraryImport(Library, EntryPoint = "pgl_add_bookmark", StringMarshalling = StringMarshalling.Utf8)]
    public static partial MuPdfStatus AddBookmark(MuPdfHandle document, string group, string title, int page, float y);

    [LibraryImport(Library, EntryPoint = "pgl_bookmarks", StringMarshalling = StringMarshalling.Utf8)]
    public static partial MuPdfStatus Bookmarks(MuPdfHandle document, string group, byte* buffer, nuint capacity, out nuint needed);

    [LibraryImport(Library, EntryPoint = "pgl_rename_bookmark", StringMarshalling = StringMarshalling.Utf8)]
    public static partial MuPdfStatus RenameBookmark(MuPdfHandle document, string group, int id, string title);

    [LibraryImport(Library, EntryPoint = "pgl_delete_bookmark", StringMarshalling = StringMarshalling.Utf8)]
    public static partial MuPdfStatus DeleteBookmark(MuPdfHandle document, string group, int id);

    [LibraryImport(Library, EntryPoint = "pgl_contents")]
    public static partial MuPdfStatus Contents(MuPdfHandle document, byte* buffer, nuint capacity, out nuint needed);

    [LibraryImport(Library, EntryPoint = "pgl_free_pictures")]
    public static partial MuPdfStatus FreePictures(MuPdfHandle document);

    [LibraryImport(Library, EntryPoint = "pgl_changes")]
    public static partial MuPdfStatus Changes(MuPdfHandle document, out byte* changes, out nuint size);

    [LibraryImport(Library, EntryPoint = "pgl_write_original", StringMarshalling = StringMarshalling.Utf8)]
    public static partial MuPdfStatus WriteOriginal(MuPdfHandle document, string path);

    [LibraryImport(Library, EntryPoint = "pgl_rewrite", StringMarshalling = StringMarshalling.Utf8)]
    public static partial MuPdfStatus Rewrite(MuPdfHandle document, string path);

    [LibraryImport(Library, EntryPoint = "pgl_is_signed")]
    public static partial MuPdfStatus IsSigned(MuPdfHandle document, out int isSigned);
}