using Pagelet.Document;
using Pagelet.Tests.Shared;

namespace Pagelet.Integration.Tests.Document;

public sealed class FileWatchTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan LongerThanQuiet = TimeSpan.FromSeconds(1);

    private TempFolder _folder = null!;
    private SemaphoreSlim _changed = null!;
    private string _path = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = new TempFolder();
        _changed = new SemaphoreSlim(0);
        _path = _folder.Write("a.pdf", [1]);
    }

    [TearDown]
    public void TearDown()
    {
        _changed.Dispose();
        _folder.Dispose();
    }

    [Test]
    public void Write_InSeveralSteps_IsReportedOnceWhenTheWriterIsDone()
    {
        using var watch = new FileWatch(_path, () => _changed.Release());
        bool whileLocked;

        using (var writer = new FileStream(_path, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            writer.Write([1, 2]);
            writer.Flush(flushToDisk: true);
            whileLocked = _changed.Wait(LongerThanQuiet);
            writer.Write([3]);
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(whileLocked, Is.False);
            Assert.That(_changed.Wait(Timeout), Is.True);
            Assert.That(_changed.Wait(LongerThanQuiet), Is.False);
        }
    }

    [Test]
    public void DeleteOrOtherFile_IsNotReported()
    {
        using var watch = new FileWatch(_path, () => _changed.Release());

        _ = _folder.Write("b.pdf", [1, 2]);
        File.Delete(_path);

        Assert.That(_changed.Wait(LongerThanQuiet), Is.False);
    }

    [Test]
    public void FolderThatDoesNotExist_IsIgnored() =>
        Assert.That(() => new FileWatch(Path.Combine(_folder.Path, "none", "a.pdf"), () => { }).Dispose(), Throws.Nothing);
}