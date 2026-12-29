using Pagelet.Document;

namespace Pagelet.Saving;

// The original is only replaced by a copy that was fully written and opened again, so no failure can damage it.
internal static class PdfSaver
{
    public static void Save(PdfDocument document, string? password = null)
    {
        if (!document.CanSaveIncrementally)
        {
            throw new PdfException("The document is damaged and cannot be saved without rewriting it.");
        }

        // Changes are appended at places counted in the original bytes.
        if (FileStamp.Of(document.Path) != document.Stamp)
        {
            throw new PdfException("Another program has changed or removed the file.");
        }

        // Checked first: the copy would inherit the attribute and could not even be deleted again.
        if (File.GetAttributes(document.Path).HasFlag(FileAttributes.ReadOnly))
        {
            throw new UnauthorizedAccessException($"{document.Path} is read-only.");
        }

        // Beside the original: replacing is only atomic within one volume.
        var copy = $"{document.Path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.Copy(document.Path, copy);
            document.AppendChangesTo(copy);
            Verify(copy, document.PageCount, password);
            File.Replace(copy, document.Path, destinationBackupFileName: null);
        }
        finally
        {
            File.Delete(copy);
        }
    }

    private static void Verify(string path, int pageCount, string? password)
    {
        using var saved = PdfDocument.Open(path, password);
        if (saved.PageCount != pageCount)
        {
            throw new PdfException($"The saved copy has {saved.PageCount} pages instead of {pageCount}.");
        }
    }
}