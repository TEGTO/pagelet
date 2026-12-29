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

    private static Process Start(params string[] arguments) =>
        Process.Start(Path.Combine(TestContext.CurrentContext.TestDirectory, "Pagelet.exe"), arguments);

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