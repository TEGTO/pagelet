namespace Pagelet.Document;

// Tells when a file has new content. Windows reports changes, so nothing runs while the file is left alone.
internal sealed class FileWatch : IDisposable
{
    // Programs write a file in several steps.
    private static readonly TimeSpan QuietTime = TimeSpan.FromMilliseconds(300);
    // After this many quiet times a file still locked by its writer is left until Windows reports the next change.
    private const int MaxAttempts = 20;

    private readonly string _path;
    private readonly Action _changed;
    private readonly Timer _quiet;
    private readonly FileSystemWatcher? _watcher;
    private (DateTime Written, long Length)? _known;
    private int _attempts;

    // The content the caller knows is the one from before this call.
    public FileWatch(string path, Action changed)
    {
        (_path, _changed) = (path, changed);
        _known = Stamp();
        _quiet = new Timer(_ => Check());
        try
        {
            _watcher = new FileSystemWatcher(Path.GetDirectoryName(path)!, Path.GetFileName(path));
            _watcher.Changed += (_, _) => Wait();
            _watcher.Created += (_, _) => Wait();
            _watcher.Renamed += (_, _) => Wait();
            _watcher.Error += (_, _) => Wait();
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            // Some network drives report no changes; the document is still readable.
        }
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _quiet.Dispose();
    }

    private void Wait()
    {
        _attempts = 0;
        Restart();
    }

    private void Restart()
    {
        try
        {
            _quiet.Change(QuietTime, Timeout.InfiniteTimeSpan);
        }
        catch (ObjectDisposedException)
        {
            // An event that was already on its way when the document was closed.
        }
    }

    private void Check()
    {
        if (Stamp() is not { } now || now == _known)
        {
            return; // deleted, or only touched
        }

        if (IsLocked())
        {
            if (++_attempts < MaxAttempts)
            {
                Restart();
            }

            return;
        }

        _known = now;
        _changed();
    }

    private (DateTime Written, long Length)? Stamp()
    {
        var file = new FileInfo(_path);
        try
        {
            return file.Exists ? (file.LastWriteTimeUtc, file.Length) : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private bool IsLocked()
    {
        try
        {
            using var file = File.Open(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }
}