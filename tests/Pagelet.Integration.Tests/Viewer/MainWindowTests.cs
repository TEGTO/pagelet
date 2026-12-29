using System.Drawing;
using System.Runtime.InteropServices;
using Pagelet.Document;
using Pagelet.Native;
using Pagelet.Tests.Shared;
using Pagelet.Viewer;

namespace Pagelet.Integration.Tests.Viewer;

[Apartment(ApartmentState.STA)]
public sealed partial class MainWindowTests
{
    private const uint White = 0xFFFFFF;
    private const uint RgbMask = 0xFFFFFF;
    private const uint WmDestroy = 0x0002;
    private const uint WmQuit = 0x0012;
    private const uint ClientOnlyFullContent = 3;

    private TempFolder _folder = null!;
    private PdfDocument _document = null!;
    private MainWindow _window = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = new TempFolder();
        _document = PdfDocument.Open(_folder.Write("report.pdf", TestPdf.WithPages(1)));
        _window = new MainWindow(_document);
    }

    [TearDown]
    public void TearDown()
    {
        _window.Dispose();
        _document.Dispose();
        _folder.Dispose();
    }

    [Test]
    public void Title_DocumentOpen_StartsWithTheFileName()
    {
        var title = new char[100];
        var length = GetWindowTextW(_window.Handle, title, title.Length);

        Assert.That(new string(title, 0, length), Is.EqualTo("report.pdf - Pagelet"));
    }

    [Test]
    public void Show_DocumentOpen_PaintsThePageOnTheDarkBackground()
    {
        _window.Show();

        var (size, pixels) = Content();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pixels[(size.Width * 5) + 5], Is.EqualTo(PageFrame.Background & RgbMask));
            Assert.That(pixels[(size.Width * 20) + 20], Is.EqualTo(White));
            Assert.That(pixels.Count(p => p == 0), Is.Positive);
        }
    }

    [Test]
    public void Resize_WindowShown_FitsThePageToTheNewWidth()
    {
        _window.Show();
        SetWindowPos(_window.Handle, 0, 0, 0, 500, 700, 0x0016);

        var (size, pixels) = Content();
        var middle = pixels.AsSpan(size.Width * 20, size.Width);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(size.Width, Is.LessThan(500));
            Assert.That(middle.IndexOf(White), Is.EqualTo(PageFit.Margin).Within(1));
            Assert.That(middle.LastIndexOf(White), Is.EqualTo(size.Width - PageFit.Margin - 1).Within(1));
        }
    }

    [Test]
    public void Destroy_WindowClosed_EndsTheMessageLoop()
    {
        SendMessageW(_window.Handle, WmDestroy, 0, 0);
        uint last = 0;
        while (last != WmQuit && PeekMessageW(out var message, 0, 0, 0, 1))
        {
            last = message.Id;
        }

        Assert.That(last, Is.EqualTo(WmQuit));
    }

    private (Size Size, uint[] Pixels) Content()
    {
        UpdateWindow(_window.Handle);
        _ = DwmFlush();
        GetClientRect(_window.Handle, out var client);
        var size = new Size(client.Right, client.Bottom);
        using var surface = new DibSurface(size);
        Assert.That(PrintWindow(_window.Handle, surface.Dc, ClientOnlyFullContent), Is.True);

        var pixels = surface.Pixels().ToArray();
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] &= RgbMask;
        }

        return (size, pixels);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ClientRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public nint Window;
        public uint Id;
        public nint WParam;
        public nint LParam;
        public uint Time;
        public int X;
        public int Y;
    }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetWindowTextW(nint window, [Out] char[] text, int capacity);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UpdateWindow(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetClientRect(nint window, out ClientRect rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PrintWindow(nint window, nint dc, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    private static partial nint SendMessageW(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PeekMessageW(out Message message, nint window, uint first, uint last, uint remove);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmFlush();
}