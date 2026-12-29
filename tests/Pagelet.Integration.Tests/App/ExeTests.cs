using Pagelet.Tests.Shared;
using System.Diagnostics;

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

        Assert.That(app.CloseMainWindow(), Is.True);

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

        Assert.That(first.CloseMainWindow(), Is.True);
        var firstExit = await ExitCodeAsync(first);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((firstExit, secondExit), Is.EqualTo((0, 0)));
            Assert.That(title, Is.EqualTo("b.pdf - Pagelet"));
            Assert.That(await File.ReadAllTextAsync(Path.Combine(_folder.Path, "documents.json")), Does.Contain("a.pdf").And.Contain("b.pdf"));
        }
    }

    [Test]
    public async Task Run_AfterTwoTabsWereOpen_OpensThemAgain([Values] bool remember)
    {
        await File.WriteAllTextAsync(Path.Combine(_folder.Path, "settings.json"), remember ? "{}" : """{ "RememberTabs": false }""");
        using (var first = Start(_folder.Write("a.pdf", TestPdf.WithPages(1)), _folder.Write("b.pdf", TestPdf.WithPages(1))))
        {
            _ = first.WaitForInputIdle(Timeout);
            Assert.That(first.CloseMainWindow(), Is.True);
            _ = await ExitCodeAsync(first);
        }

        using var second = Start();
        _ = second.WaitForInputIdle(Timeout);
        second.Refresh();
        var title = second.MainWindowTitle;
        Assert.That(second.CloseMainWindow(), Is.True);
        _ = await ExitCodeAsync(second);

        var session = await File.ReadAllTextAsync(Path.Combine(_folder.Path, "session.json"));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(title, Is.EqualTo(remember ? "b.pdf - Pagelet" : "Pagelet"));
            Assert.That(session.Contains("a.pdf", StringComparison.Ordinal), Is.EqualTo(remember));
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