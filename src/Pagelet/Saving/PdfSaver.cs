using Pagelet.Document;

namespace Pagelet.Saving;

// A file is only replaced by a copy that was fully written and opened again, so no failure can damage it.
internal static class PdfSaver
{
    public static void Save(PdfDocument document, string? password = null)
    {
        // Changes are appended at places counted in the original bytes.
        if (FileStamp.Of(document.Path) != document.Stamp)
        {
            throw new PdfException("Another program has changed or removed the file. Ctrl+Shift+S saves a copy.");
        }

        // Checked first: the copy would inherit the attribute and could not even be deleted again.
        if (File.GetAttributes(document.Path).HasFlag(FileAttributes.ReadOnly))
        {
            throw new UnauthorizedAccessException($"{document.Path} is read-only.");
        }

        Replace(document, document.Path, password, temporary =>
        {
            if (document.CanSaveIncrementally)
            {
                File.Copy(document.Path, temporary);
            }
        }, temporary => File.Replace(temporary, document.Path, destinationBackupFileName: null));
    }

    // Works without the original file, which may be gone.
    public static void SaveCopy(PdfDocument document, string target, string? password = null)
    {
        if (target.Equals(document.Path, StringComparison.OrdinalIgnoreCase) && File.Exists(target))
        {
            throw new PdfException("A copy needs another name. Ctrl+S saves into this file.");
        }

        Replace(document, target, password, temporary =>
        {
            if (document.CanSaveIncrementally)
            {
                document.WriteOriginal(temporary);
            }
        }, temporary => File.Move(temporary, target, overwrite: true));
    }

    private static void Replace(PdfDocument document, string target, string? password, Action<string> writeOriginal, Action<string> replace)
    {
        // Beside the target: replacing is only atomic within one volume.
        var temporary = $"{target}.{Guid.NewGuid():N}.tmp";
        try
        {
            writeOriginal(temporary);
            if (!document.CanSaveIncrementally)
            {
                document.Rewrite(temporary);
            }

            using (var file = new FileStream(temporary, FileMode.Append))
            {
                file.Write(document.CanSaveIncrementally ? document.ReadChanges() : []);
                file.Flush(flushToDisk: true);
            }

            Verify(temporary, document.PageCount, password);
            replace(temporary);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static void Verify(string path, int pageCount, string? password)
    {
        using var saved = PdfDocument.Open(path, password);
        if (saved.PageCount != pageCount || !saved.CanSaveIncrementally)
        {
            throw new PdfException("The new file could not be read back.");
        }
    }
}