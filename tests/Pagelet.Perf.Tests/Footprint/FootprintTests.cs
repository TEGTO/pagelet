using Pagelet.Tests.Shared;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Pagelet.Perf.Tests.Footprint;

[Category("Footprint")]
[NonParallelizable]
public sealed partial class FootprintTests
{
    private const long MaxPrivateBytes = 40 * 1024 * 1024;
    // The page cache (48 MB) and MuPDF's store (32 MB) are allowed to fill up.
    private const long MaxGrowthAfterScroll = 80 * 1024 * 1024;
    // One decoded page of the scan is 25 MB.
    private const long MinPictureBytes = 20 * 1024 * 1024;
    private const long MaxExeBytes = 10 * 1024 * 1024;
    private static readonly TimeSpan MaxIdleCpu = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan MaxLaunch = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan MaxFrame = TimeSpan.FromMilliseconds(16);
    private static readonly TimeSpan IdleWindow = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(2);

    private const uint WmKeyDown = 0x0100;
    private const uint WmMouseWheel = 0x020A;
    private const uint WmMouseMove = 0x0200;
    private const uint WmLeftDown = 0x0201;
    private const uint WmLeftUp = 0x0202;
    private const int Minimize = 6;
    private const uint ClientOnlyFullContent = 3;
    private const uint Magenta = 0xFF00FF; // the band at the top of the benchmark PDF
    private const nint VkPageDown = 0x22;
    private const nint VkHome = 0x24;
    private const nint MkControl = 0x8;
    private const uint InvalidateAndUpdateNow = 0x0101;

    private TempFolder _folder = null!;
    private string _exe = null!;
    private Process _app = null!;

    [OneTimeSetUp]
    public async Task StartPublishedApp()
    {
        _exe = Path.Combine(RepoRoot(), "artifacts", "publish", "Pagelet.exe");
        Assume.That(File.Exists(_exe), Is.True, $"published exe not found at {_exe}; run dotnet publish first");

        _folder = new TempFolder();
        _app = Start(_folder.Write("text.pdf", TestPdf.ForBenchmark(100)));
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

    [Test, Order(0)]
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

    [Test]
    public async Task Launch_UntilTheFirstPageIsVisible_StaysWithinBudget()
    {
        const int Launches = 5;
        using var home = new TempFolder();
        var pdf = home.Write("text.pdf", TestPdf.ForBenchmark(100));
        var times = new List<double>();
        for (var i = 0; i <= Launches; i++)
        {
            var clock = Stopwatch.StartNew();
            using var app = Start(pdf, home);
            try
            {
                while (!ShowsFirstPage(app))
                {
                    Assert.That(clock.Elapsed, Is.LessThan(TimeSpan.FromSeconds(10)));
                    await Task.Delay(1);
                }

                times.Add(clock.Elapsed.TotalMilliseconds);
            }
            finally
            {
                app.Kill();
                await app.WaitForExitAsync();
            }
        }

        var counted = times.Skip(1).Order().ToArray();
        await TestContext.Out.WriteLineAsync($"first page: median {counted[Launches / 2]:F0} ms, worst {counted[^1]:F0} ms");

        Assert.That(counted[Launches / 2], Is.LessThan(MaxLaunch.TotalMilliseconds));
    }

    [Test, Order(1)]
    public async Task Scroll_EveryFrame_StaysWithinBudget() => await AssertFramesAsync("scroll", Wheel(-1, 200), Wheel(1, 200));

    [Test, Order(2)]
    public async Task Zoom_EveryFrame_StaysWithinBudget() => await AssertFramesAsync("zoom", Wheel(1, 8, MkControl), Wheel(-1, 16, MkControl), Wheel(1, 8, MkControl));

    [Test, Order(3)]
    public async Task Scroll_WithTheWholeScreenSelected_StaysWithinBudget()
    {
        var scale = GetDpiForWindow(_app.MainWindowHandle) / 96f;
        _ = SendMessageW(_app.MainWindowHandle, WmKeyDown, VkHome, 0);
        await Task.Delay(SettleTime);
        _ = SendMessageW(_app.MainWindowHandle, WmLeftDown, 1, At(150, 250));
        _ = SendMessageW(_app.MainWindowHandle, WmMouseMove, 1, At(150, 5000));
        try
        {
            await AssertFramesAsync("scroll with a selection", Wheel(-1, 100), Wheel(1, 100));
        }
        finally
        {
            _ = SendMessageW(_app.MainWindowHandle, WmLeftUp, 0, At(150, 400));
        }

        nint At(int x, int y) => ((int)(y * scale) << 16) | (int)(x * scale);
    }

    [Test, Order(4)]
    public async Task ScrollThroughTheDocument_PrivateMemory_StaysWithinTheCaches()
    {
        _ = SendMessageW(_app.MainWindowHandle, WmKeyDown, VkHome, 0);
        _app.Refresh();
        var before = _app.PrivateMemorySize64;
        for (var i = 0; i < 200; i++)
        {
            _ = SendMessageW(_app.MainWindowHandle, WmKeyDown, VkPageDown, 0);
            await Task.Delay(20);
        }

        await Task.Delay(SettleTime);
        _app.Refresh();
        await TestContext.Out.WriteLineAsync($"private after scrolling: {_app.PrivateMemorySize64 / 1024.0 / 1024:F1} MB");

        Assert.That(_app.PrivateMemorySize64 - before, Is.LessThanOrEqualTo(MaxGrowthAfterScroll));
    }

    [Test, Order(5)]
    public async Task Minimized_Scan_ReturnsTheMemoryOfItsPictures()
    {
        using var home = new TempFolder();
        using var app = Start(home.Write("scan.pdf", TestPdf.Scan()), home);
        try
        {
            Assert.That(app.WaitForInputIdle(10_000), Is.True);
            await Task.Delay(SettleTime);
            app.Refresh();
            var before = app.PrivateMemorySize64;
            _ = ShowWindow(app.MainWindowHandle, Minimize);
            await Task.Delay(SettleTime);
            app.Refresh();
            await TestContext.Out.WriteLineAsync($"scan: {before / 1024.0 / 1024:F1} MB, minimized {app.PrivateMemorySize64 / 1024.0 / 1024:F1} MB");

            Assert.That(before - app.PrivateMemorySize64, Is.GreaterThan(MinPictureBytes));
        }
        finally
        {
            app.Kill();
            await app.WaitForExitAsync();
        }
    }

    private Process Start(string pdf, TempFolder? home = null)
    {
        // Smooth scrolling waits for the screen, which would be measured instead of the drawing.
        File.WriteAllText(Path.Combine((home ?? _folder).Path, "settings.json"), """{ "SmoothScrolling": false, "DefaultZoom": "FitWidth" }""");
        var start = new ProcessStartInfo(_exe, [pdf]);
        start.Environment["PAGELET_HOME"] = (home ?? _folder).Path;
        return Process.Start(start)!;
    }

    private static IEnumerable<nint> Wheel(int direction, int count, nint keys = 0) => Enumerable.Repeat(((direction * 120) << 16) | keys, count);

    // Other programs can only make frames slower, so a slow round is repeated and the best one counts. A real slowdown fails them all.
    private async Task AssertFramesAsync(string name, params IEnumerable<nint>[] wheel)
    {
        const int Rounds = 5;
        var best = double.MaxValue;
        for (var round = 0; round < Rounds && best >= MaxFrame.TotalMilliseconds; round++)
        {
            var frames = wheel.SelectMany(w => w).Select(FrameTime).Order().ToArray();
            var slow = frames[frames.Length * 95 / 100];
            await TestContext.Out.WriteLineAsync($"{name}: median {frames[frames.Length / 2]:F1} ms, 95% {slow:F1} ms, worst {frames[^1]:F1} ms");
            best = Math.Min(best, slow);
            await Task.Delay(SettleTime);
        }

        Assert.That(best, Is.LessThan(MaxFrame.TotalMilliseconds));
    }

    private static bool ShowsFirstPage(Process app)
    {
        app.Refresh();
        var window = app.MainWindowHandle;
        if (window == 0 || !GetClientRect(window, out var client))
        {
            return false;
        }

        var screen = GetDC(0);
        var memory = CreateCompatibleDC(screen);
        var bitmap = CreateCompatibleBitmap(screen, client.Right, client.Bottom);
        var previous = SelectObject(memory, bitmap);
        try
        {
            return PrintWindow(window, memory, ClientOnlyFullContent)
                && Enumerable.Range(0, client.Bottom / 4).Count(y => GetPixel(memory, client.Right / 2, y * 4) == Magenta) >= 5;
        }
        finally
        {
            _ = SelectObject(memory, previous);
            _ = DeleteObject(bitmap);
            _ = DeleteDC(memory);
            _ = ReleaseDC(0, screen);
        }
    }

    private double FrameTime(nint wheel)
    {
        var start = Stopwatch.GetTimestamp();
        _ = SendMessageW(_app.MainWindowHandle, WmMouseWheel, wheel, 0);
        _ = RedrawWindow(_app.MainWindowHandle, 0, 0, InvalidateAndUpdateNow);
        return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    private static string RepoRoot()
    {
        var folder = TestContext.CurrentContext.TestDirectory;
        while (!File.Exists(Path.Combine(folder, "Pagelet.slnx")))
        {
            folder = Path.GetDirectoryName(folder)!;
        }

        return folder;
    }

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint window, int command);

    [LibraryImport("user32.dll")]
    private static partial nint SendMessageW(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RedrawWindow(nint window, nint area, nint region, uint flags);

    [LibraryImport("user32.dll")]
    private static partial nint GetDC(nint window);

    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(nint window, nint dc);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetClientRect(nint window, out ClientSize size);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PrintWindow(nint window, nint dc, uint flags);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleDC(nint dc);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleBitmap(nint dc, int width, int height);

    [LibraryImport("gdi32.dll")]
    private static partial nint SelectObject(nint dc, nint item);

    [LibraryImport("gdi32.dll")]
    private static partial uint GetPixel(nint dc, int x, int y);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint item);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(nint dc);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct ClientSize(int Left, int Top, int Right, int Bottom);
}