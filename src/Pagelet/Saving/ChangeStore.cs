using System.Globalization;
using System.Security.Cryptography;

namespace Pagelet.Saving;

// Changes kept beside the settings instead of in the PDF. A file name is made of the PDF's length and hash, so the changes
// are found again when the PDF was moved or renamed.
internal sealed class ChangeStore(string folder)
{
    private const string Extension = ".changes";

    private volatile bool _isPreferred;

    // The user wants no PDF to be written to.
    public bool IsPreferred
    {
        get => _isPreferred;
        set => _isPreferred = value;
    }

    // Hashing a large PDF takes a while, so only one whose length is known is hashed.
    public (string Path, byte[] Changes)? Find(string pdf)
    {
        try
        {
            var length = new FileInfo(pdf).Length.ToString(CultureInfo.InvariantCulture);
            if (!Directory.Exists(folder) || !Directory.EnumerateFiles(folder, $"{length}-*{Extension}").Any())
            {
                return null;
            }

            var path = PathFor(pdf);
            return File.Exists(path) ? (path, File.ReadAllBytes(path)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null; // opening the PDF tells what is wrong
        }
    }

    public string PathFor(string pdf)
    {
        using var file = new FileStream(pdf, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"{file.Length}-{Convert.ToHexStringLower(SHA256.HashData(file))}{Extension}"));
    }

    // Written next to the target, then swapped in. No changes means no file.
    public static void Write(string path, ReadOnlySpan<byte> changes)
    {
        if (changes.IsEmpty)
        {
            Delete(path);
            return;
        }

        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        using (var file = File.Create(temporary))
        {
            file.Write(changes);
            file.Flush(flushToDisk: true);
        }

        File.Move(temporary, path, overwrite: true);
    }

    public static void Delete(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}