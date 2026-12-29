using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using Pagelet.Native;
using Pagelet.Settings;
using Pagelet.Tests.Shared;
using Pagelet.Viewer;

namespace Pagelet.Integration.Tests.Viewer;

[Apartment(ApartmentState.STA)]
public sealed partial class MainWindowTests
{
    private const uint RgbMask = 0xFFFFFF;
    private const uint WmDestroy = 0x0002;
    private const uint WmQuit = 0x0012;
    private const uint WmKeyDown = 0x0100;
    private const uint WmChar = 0x0102;
    private const uint WmMouseMove = 0x0200;
    private const uint WmLeftDown = 0x0201;
    private const uint WmLeftUp = 0x0202;
    private const uint WmMouseWheel = 0x020A;
    private const uint WmSettingChange = 0x001A;
    private const uint WmDpiChanged = 0x02E0;
    private const nint VkReturn = 0x0D;
    private const nint VkEscape = 0x1B;
    private const int VkControl = 0x11;
    private const int MkControl = 0x8;
    private const uint FirstChild = 5;
    private const uint ClientOnlyFullContent = 3;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private TempFolder _folder = null!;
    private MainWindow _window = null!;
    private AppSettings? _saved;

    private Viewport Viewport => _window.View!.Viewport;

    private float DpiScale => GetDpiForWindow(_window.Handle) / 96f;

    [SetUp]
    public void SetUp()
    {
        _folder = new TempFolder();
        _saved = null;
        _window = new MainWindow(new AppSettings { Theme = Theme.Dark }, s => _saved = s);
        SetWindowPos(_window.Handle, 0, 0, 0, 800, 700, 0x0016);
    }

    [TearDown]
    public void TearDown()
    {
        _window.Dispose();
        _folder.Dispose();
    }

    [Test]
    public void Open_Pdf_ShowsItsNameAndFirstPage()
    {
        Open(TestPdf.WithPages(3));
        var title = new char[100];
        var length = GetWindowTextW(_window.Handle, title, title.Length);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(new string(title, 0, length), Is.EqualTo("a.pdf - Pagelet"));
            Assert.That(_window.View!.PageText, Is.EqualTo("1 / 3"));
            Assert.That(PagePixels().Count(p => p == 0xFFFFFF), Is.GreaterThan(100_000));
            Assert.That(PagePixels(), Has.Some.EqualTo(0u));
        }
    }

    [Test]
    public void Open_BrokenFile_ShowsTheReasonInTheWindow()
    {
        _window.Open(_folder.Write("a.pdf", [1, 2, 3]));
        _window.Show();
        PumpUntil(() => _window.View!.Error != null);

        Assert.That(PagePixels().Distinct().Count(), Is.GreaterThan(1));
    }

    [Test]
    public void Show_NothingOpen_ShowsAHint()
    {
        _window.Show();
        Pump();

        Assert.That(PagePixels().Distinct().Count(), Is.GreaterThan(1));
    }

    [Test]
    public void Wheel_Down_ScrollsAndLoadsTheNextPages()
    {
        Open(TestPdf.WithPages(5));

        for (var i = 0; i < 30; i++)
        {
            SendMessageW(_window.Handle, WmMouseWheel, -120 << 16, 0);
        }

        PumpUntil(() => _window.View!.IsSettled);
        Assert.That(Viewport.CurrentPage, Is.GreaterThan(1));
    }

    [Test]
    public void Wheel_WithCtrl_Zooms()
    {
        Open(TestPdf.WithPages(1));
        var before = Viewport.CurrentFactor;

        SendMessageW(_window.Handle, WmMouseWheel, (120 << 16) | MkControl, 0);

        PumpUntil(() => _window.View!.IsSettled);
        Assert.That(Viewport.CurrentFactor, Is.EqualTo(before * 1.2f).Within(0.01));
    }

    [Test]
    public void Zoom_BeforeTheSharpTilesArrive_ShowsTheOldOnesStretched()
    {
        Open(TestPdf.ForBenchmark(1));

        Viewport.ZoomBy(2, Point.Empty);
        using var frame = new DibSurface(Viewport.Size);
        using var text = new TextPainter(1);
        _window.View!.Draw(frame, new Rectangle(Point.Empty, frame.Size), Palette.Dark, darkPages: false, text);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_window.View!.IsSettled, Is.False);
            Assert.That(frame.Pixels().ToArray().Select(p => p & RgbMask), Has.Some.EqualTo(0xFF00FFu));
        }
    }

    [Test]
    public void Keys_EveryNavigationKey_MovesAsNamed()
    {
        Open(TestPdf.WithPages(9));

        Key(0x23);
        var end = Viewport.Y;
        Key(0x21);
        var pageUp = Viewport.Y;
        Key(0x24);
        var start = Viewport.Y;
        Key(0x28);
        var line = Viewport.Y;
        Key(0x26);
        Key(0x20);
        var space = Viewport.Y;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(end, Is.EqualTo(Viewport.Layout.Height - Viewport.Size.Height));
            Assert.That(pageUp, Is.EqualTo(end - (Viewport.Size.Height * 0.9)).Within(0.01));
            Assert.That(start, Is.Zero);
            Assert.That(line, Is.EqualTo(48 * DpiScale));
            Assert.That(space, Is.EqualTo(Viewport.Size.Height * 0.9).Within(0.01));
        }
    }

    [Test]
    public void Keys_ZoomedIn_ScrollSideways()
    {
        Open(TestPdf.WithPages(1));
        Click(ViewCommand.ZoomIn);
        Click(ViewCommand.ZoomIn);
        Key(0x27);
        var right = Viewport.X;
        Key(0x25);

        Assert.That(right, Is.GreaterThan(Viewport.X));
    }

    [Test]
    public void Buttons_EachOne_DoesWhatItSays()
    {
        Open(TestPdf.WithPages(3));
        var fitted = Viewport.CurrentFactor;

        Click(ViewCommand.ZoomIn);
        var bigger = Viewport.CurrentFactor;
        Click(ViewCommand.ZoomOut);
        Click(ViewCommand.ZoomOut);
        var smaller = Viewport.CurrentFactor;
        Click(ViewCommand.FitPage);
        Key(0x22);
        var nextPage = Viewport.CurrentPage;
        Click(ViewCommand.FitWidth);
        Click(ViewCommand.RotateLeft);
        var left = Viewport.Rotation;
        Click(ViewCommand.RotateRight);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(bigger, Is.GreaterThan(fitted));
            Assert.That(smaller, Is.LessThan(fitted));
            Assert.That(nextPage, Is.EqualTo(1));
            Assert.That(left, Is.EqualTo(270));
            Assert.That(Viewport.Rotation, Is.Zero);
            Assert.That(Viewport.Zoom.Mode, Is.EqualTo(ZoomMode.FitWidth));
        }
    }

    [Test]
    public void ActualSize_CtrlOne_IsOneHundredPercent()
    {
        Open(TestPdf.WithPages(1));

        WithCtrl(() => Key('1'));

        Assert.That(Viewport.CurrentFactor, Is.EqualTo(1));
    }

    [Test]
    public void DarkPages_Toggled_DarkensPagesAndIsSaved()
    {
        Open(TestPdf.WithPages(1));

        Key('D');
        PumpUntil(() => _window.View!.IsSettled);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_saved!.DarkPages, Is.True);
            Assert.That(PagePixels(), Has.None.EqualTo(0xFFFFFFu));
        }
    }

    [Test]
    public void PageBox_NumberAndEnter_JumpsThere()
    {
        Open(TestPdf.WithPages(9));

        Click(ViewCommand.EditPage);
        Type("7");
        SendMessageW(Editor, WmKeyDown, VkReturn, 0);

        Assert.That(Viewport.CurrentPage, Is.EqualTo(6));
    }

    [Test]
    public void PageBox_LabelAndEnter_JumpsToThatPage()
    {
        Open(TestPdf.Mixed());
        PumpUntil(() => _window.View!.PageText == "i  (1 / 3)");

        Click(ViewCommand.EditPage);
        Type("ii");
        SendMessageW(Editor, WmKeyDown, VkReturn, 0);

        Assert.That(Viewport.CurrentPage, Is.EqualTo(1));
    }

    [Test]
    public void PageBox_Escape_ChangesNothing()
    {
        Open(TestPdf.WithPages(9));

        Click(ViewCommand.EditPage);
        Type("7");
        SendMessageW(Editor, WmKeyDown, VkEscape, 0);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Viewport.CurrentPage, Is.Zero);
            Assert.That(IsWindowVisible(Editor), Is.False);
        }
    }

    [Test]
    public void ZoomBox_PercentAndEnter_Zooms()
    {
        Open(TestPdf.WithPages(1));

        Click(ViewCommand.EditZoom);
        Type("250%");
        SendMessageW(Editor, WmKeyDown, VkReturn, 0);

        Assert.That(Viewport.CurrentFactor, Is.EqualTo(2.5f).Within(0.001));
    }

    [Test]
    public void Drag_OnThePage_MovesItWithTheCursor()
    {
        Open(TestPdf.WithPages(5));

        Drag(new Point(300, 500), new Point(300, 200));

        Assert.That(Viewport.Y, Is.EqualTo(300));
    }

    [Test]
    public void Drag_ScrollThumbToTheBottom_ReachesTheEnd()
    {
        Open(TestPdf.WithPages(50));
        var x = Viewport.Size.Width - 3;
        var top = TopBar.Height(DpiScale) + 2;

        Drag(new Point(x, top), new Point(x, top + 2000));

        Assert.That(Viewport.CurrentPage, Is.EqualTo(49));
    }

    [Test]
    public void Drag_BottomThumb_ScrollsSideways()
    {
        Open(TestPdf.WithPages(1));
        Viewport.SetZoom(Zoom.Custom(4));
        var y = TopBar.Height(DpiScale) + Viewport.Size.Height - 3;

        Drag(new Point(1, y), new Point(3000, y));

        Assert.That(Viewport.X, Is.EqualTo(Viewport.Layout.Width - Viewport.Size.Width));
    }

    [Test]
    public void DpiChanged_ToADoubledScreen_ScalesThePages()
    {
        Open(TestPdf.WithPages(1));
        Viewport.SetZoom(Zoom.Custom(1));
        var bounds = new ClientRect { Right = 1600, Bottom = 1400 };
        var suggested = Marshal.AllocHGlobal(Marshal.SizeOf<ClientRect>());
        Marshal.StructureToPtr(bounds, suggested, false);

        SendMessageW(_window.Handle, WmDpiChanged, (192 << 16) | 192, suggested);
        Marshal.FreeHGlobal(suggested);

        Assert.That(Viewport.Layout[0].Size.Width, Is.EqualTo(612 * 2 * 96 / 72));
    }

    [Test]
    public void ThemeChange_InWindows_RedrawsWithoutTouchingTheDocument()
    {
        Open(TestPdf.WithPages(1));

        SendMessageW(_window.Handle, WmSettingChange, 0, 0);
        PumpUntil(() => _window.View!.IsSettled);

        Assert.That(Viewport.CurrentPage, Is.Zero);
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

    private nint Editor => GetWindow(_window.Handle, FirstChild);

    private void Open(byte[] pdf)
    {
        _window.Open(_folder.Write("a.pdf", pdf));
        _window.Show();
        PumpUntil(() => _window.View!.IsSettled);
    }

    private void Click(ViewCommand command)
    {
        var bounds = TopBar.Items(DpiScale).First(i => i.Command == command).Bounds;
        var center = new Point(bounds.X + (bounds.Width / 2), bounds.Y + (bounds.Height / 2));
        Drag(center, center);
    }

    private void Drag(Point from, Point to)
    {
        SendMessageW(_window.Handle, WmMouseMove, 0, At(from));
        SendMessageW(_window.Handle, WmLeftDown, 1, At(from));
        if (from != to)
        {
            SendMessageW(_window.Handle, WmMouseMove, 1, At(to));
        }

        SendMessageW(_window.Handle, WmLeftUp, 0, At(to));
        Pump();
    }

    private void Key(int key) => SendMessageW(_window.Handle, WmKeyDown, key, 0);

    private void Type(string text)
    {
        foreach (var c in text)
        {
            SendMessageW(Editor, WmChar, c, 0);
        }
    }

    private static void WithCtrl(Action action)
    {
        var keys = new byte[256];
        keys[VkControl] = 0x80;
        SetKeyboardState(keys);
        action();
        SetKeyboardState(new byte[256]);
    }

    private static nint At(Point point) => (point.Y << 16) | (point.X & 0xFFFF);

    private static void Pump()
    {
        while (PeekMessageW(out var message, 0, 0, 0, 1))
        {
            DispatchMessageW(in message);
        }
    }

    private static void PumpUntil(Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            Assert.That(clock.Elapsed, Is.LessThan(Timeout));
            Pump();
            Thread.Sleep(1);
        }
    }

    private IEnumerable<uint> PagePixels()
    {
        Pump();
        _ = DwmFlush();
        GetClientRect(_window.Handle, out var client);
        using var surface = new DibSurface(new Size(client.Right, client.Bottom));
        PrintWindow(_window.Handle, surface.Dc, ClientOnlyFullContent);
        return [.. surface.Pixels()[(client.Right * TopBar.Height(DpiScale))..].ToArray().Select(p => p & RgbMask)];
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

    [LibraryImport("user32.dll")]
    private static partial nint DispatchMessageW(in Message message);

    [LibraryImport("user32.dll")]
    private static partial nint GetWindow(nint window, uint relation);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetKeyboardState(byte[] keys);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmFlush();
}