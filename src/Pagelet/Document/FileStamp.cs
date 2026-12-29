namespace Pagelet.Document;

// Tells one content of a file from another without reading it.
internal readonly record struct FileStamp(DateTime Written, long Length)
{
    // Null when the file is gone or out of reach.
    public static FileStamp? Of(string path)
    {
        var file = new FileInfo(path);
        try
        {
            return file.Exists ? new FileStamp(file.LastWriteTimeUtc, file.Length) : null;
        }
        catch (IOException)
        {
            return null;
        }
    }
}