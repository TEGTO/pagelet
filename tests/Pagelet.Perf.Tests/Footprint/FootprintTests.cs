using System.Diagnostics;
using Pagelet.Tests.Shared;

namespace Pagelet.Perf.Tests.Footprint;
[Category("Footprint")]
[NonParallelizable]
public sealed class FootprintTests
{
    private const long MaxPrivateBytes = 40 * 1024 * 1024;
    private const long MaxExeBytes = 10 * 1024 * 1024;
    private static readonly TimeSpan MaxIdleCpu = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan IdleWindow = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(2);

    private TempFolder _folder = null!;
    private string _exe = null!;
    private Process _app = null!;

    [OneTimeSetUp]
    public async Task StartPublishedApp()
    {
        _exe = Path.Combine(RepoRoot(), "artifacts", "publish", "Pagelet.exe");
        Assume.That(File.Exists(_exe), Is.True, $"published exe not found at {_exe}; run dotnet publish first");

        _folder = new TempFolder();
        _app = Process.Start(_exe, [_folder.Write("text.pdf", TestPdf.ForBenchmark(100))]);
        Assert.That(_app.WaitForInputIdle(10_000), Is.True);
        await Task.Delay(SettleTime);
    }

    [OneTimeTearDown]
    public void StopApp()
    {
        _app?.Kill();
        _app?.WaitForExit();
        _app?.Dispose();
        _folder?.Dispose();
    }

    [Test]
    public void DocumentOpen_PrivateMemory_StaysWithinBudget()
    {
        _app.Refresh();
        TestContext.Out.WriteLine($"private: {_app.PrivateMemorySize64 / 1024.0 / 1024:F1} MB");

        Assert.That(_app.PrivateMemorySize64, Is.LessThanOrEqualTo(MaxPrivateBytes));
    }

    [Test]
    public async Task DocumentOpen_NoInput_UsesNoCpu()
    {
        var before = _app.TotalProcessorTime;
        await Task.Delay(IdleWindow);
        _app.Refresh();
        var used = _app.TotalProcessorTime - before;
        await TestContext.Out.WriteLineAsync($"idle CPU: {used.TotalMilliseconds:F0} ms in {IdleWindow.TotalSeconds:F0} s");

        Assert.That(used, Is.LessThanOrEqualTo(MaxIdleCpu));
    }

    [Test]
    public void PublishedExe_Size_StaysWithinBudget() => Assert.That(new FileInfo(_exe).Length, Is.LessThanOrEqualTo(MaxExeBytes));

    private static string RepoRoot()
    {
        var folder = TestContext.CurrentContext.TestDirectory;
        while (!File.Exists(Path.Combine(folder, "Pagelet.slnx")))
        {
            folder = Path.GetDirectoryName(folder)!;
        }

        return folder;
    }
}