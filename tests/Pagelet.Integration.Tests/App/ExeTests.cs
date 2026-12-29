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
    public async Task Run_NoArguments_ExitsWithUsageError() => Assert.That(await ExitCodeAsync(), Is.EqualTo(2));

    [Test]
    public async Task Run_BrokenPdf_ExitsWithErrorInsteadOfCrashing() =>
        Assert.That(await ExitCodeAsync(_folder.Write("a.pdf", [1, 2, 3])), Is.EqualTo(1));

    [Test]
    public async Task Run_WindowClosed_ExitsCleanly()
    {
        using var app = Start(_folder.Write("a.pdf", TestPdf.WithPages(1)));
        Assert.That(app.WaitForInputIdle(Timeout), Is.True);

        app.CloseMainWindow();

        Assert.That(await ExitCodeAsync(app), Is.Zero);
    }

    private static Process Start(params string[] arguments) =>
        Process.Start(Path.Combine(TestContext.CurrentContext.TestDirectory, "Pagelet.exe"), arguments);

    private static async Task<int> ExitCodeAsync(params string[] arguments)
    {
        using var app = Start(arguments);
        return await ExitCodeAsync(app);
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