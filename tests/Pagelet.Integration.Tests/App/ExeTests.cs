using System.Diagnostics;
using Pagelet.Tests.Shared;

namespace Pagelet.Integration.Tests.App;

public sealed class ExeTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private TempFolder _folder = null!;

    [SetUp]
    public void SetUp() => _folder = new TempFolder();

    [TearDown]
    public void TearDown() => _folder.Dispose();

    [Test]
    public async Task Run_AnyFile_OpensAWindowAndExitsCleanlyWhenClosed([Values] bool broken)
    {
        using var app = Start(_folder.Write("a.pdf", broken ? [1, 2, 3] : TestPdf.WithPages(1)));
        Assert.That(app.WaitForInputIdle(Timeout), Is.True);

        app.CloseMainWindow();

        Assert.That(await ExitCodeAsync(app), Is.Zero);
    }

    [Test]
    public async Task Run_InstallerHook_EndsAtOnceWithoutAWindow()
    {
        using var app = Start("--veloapp-obsolete", "1.0.0");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await ExitCodeAsync(app), Is.Zero);
            Assert.That(Directory.EnumerateFileSystemEntries(_folder.Path), Is.Empty);
        }
    }

    [Test]
    public async Task Run_SecondCopy_LeavesItsFileToTheFirstAndEnds()
    {
        using var first = Start(_folder.Write("a.pdf", TestPdf.WithPages(1)));
        Assert.That(first.WaitForInputIdle(Timeout), Is.True);
        using var second = Start(_folder.Write("b.pdf", TestPdf.WithPages(1)));
        var secondExit = await ExitCodeAsync(second);
        first.Refresh();
        var title = first.MainWindowTitle;

        first.CloseMainWindow();
        var firstExit = await ExitCodeAsync(first);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((firstExit, secondExit), Is.EqualTo((0, 0)));
            Assert.That(title, Is.EqualTo("b.pdf - Pagelet"));
            Assert.That(await File.ReadAllTextAsync(Path.Combine(_folder.Path, "documents.json")), Does.Contain("a.pdf").And.Contain("b.pdf"));
        }
    }

    private Process Start(params string[] arguments)
    {
        var start = new ProcessStartInfo(Path.Combine(TestContext.CurrentContext.TestDirectory, "Pagelet.exe"), arguments);
        start.Environment["PAGELET_HOME"] = _folder.Path;
        return Process.Start(start)!;
    }

    private static async Task<int> ExitCodeAsync(Process app)
    {
        using var timeout = new CancellationTokenSource(Timeout);
        try
        {
            await app.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            app.Kill();
            throw;
        }

        return app.ExitCode;
    }
}